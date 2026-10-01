using System.Diagnostics;
using System.Runtime.InteropServices;
using MacroTool.Models;

namespace MacroTool.Services.Interop;

public interface IHookManager : IDisposable
{
    event Action<MacroEvent>? EventCaptured;
    event Action? EmergencyStopRequested;

    void StartHooks(bool captureMouse, bool captureKeyboard, bool monitorEmergencyKey);
    void StopHooks();
    bool IsRunning { get; }
}

public class HookManager : IHookManager
{
    private Thread? _hookThread;
    private uint _hookThreadId;
    private readonly ManualResetEventSlim _readyEvent = new(false);
    private readonly object _syncLock = new();

    private IntPtr _mouseHook = IntPtr.Zero;
    private IntPtr _keyboardHook = IntPtr.Zero;

    // ガベージコレクション防止のためのデリゲート参照保持
    private NativeMethods.HookProc? _mouseProc;
    private NativeMethods.HookProc? _keyboardProc;

    private bool _captureMouse;
    private bool _captureKeyboard;
    private bool _monitorEmergencyKey;
    private bool _isRunning;
    private bool _disposed;

    public event Action<MacroEvent>? EventCaptured;
    public event Action? EmergencyStopRequested;

    public bool IsRunning => _isRunning;

    public void StartHooks(bool captureMouse, bool captureKeyboard, bool monitorEmergencyKey)
    {
        lock (_syncLock)
        {
            if (_isRunning) return;

            DiagnosticLogger.Log($"[HookManager] StartHooks requested: captureMouse={captureMouse}, captureKeyboard={captureKeyboard}, monitorEmergency={monitorEmergencyKey}");
            _captureMouse = captureMouse;
            _captureKeyboard = captureKeyboard;
            _monitorEmergencyKey = monitorEmergencyKey;

            _readyEvent.Reset();
            _hookThread = new Thread(HookThreadStart)
            {
                IsBackground = true,
                Name = "MacroHookThread"
            };
            _hookThread.SetApartmentState(ApartmentState.STA);
            _hookThread.Start();

            // フックの登録完了を待機 (タイムアウト付き)
            bool ready = _readyEvent.Wait(TimeSpan.FromSeconds(3));
            _isRunning = true;
            DiagnosticLogger.Log($"[HookManager] StartHooks completed: ready={ready}, isRunning={_isRunning}");
        }
    }

    public void StopHooks()
    {
        lock (_syncLock)
        {
            if (!_isRunning) return;

            DiagnosticLogger.Log("[HookManager] StopHooks requested");
            if (_hookThreadId != 0)
            {
                // 専用スレッドへ停止メッセージを送信
                NativeMethods.PostThreadMessage(_hookThreadId, NativeConstants.WM_STOP_HOOK, UIntPtr.Zero, IntPtr.Zero);
            }

            if (_hookThread != null && _hookThread.IsAlive)
            {
                bool joined = _hookThread.Join(TimeSpan.FromSeconds(2));
                DiagnosticLogger.Log($"[HookManager] HookThread joined: {joined}");
            }

            _hookThread = null;
            _hookThreadId = 0;
            _isRunning = false;
            DiagnosticLogger.Log("[HookManager] StopHooks completed");
        }
    }

    private void HookThreadStart()
    {
        IntPtr hInputDesk = IntPtr.Zero;
        try
        {
            _hookThreadId = NativeMethods.GetCurrentThreadId();
            bool curPosOkInitial = NativeMethods.GetCursorPos(out var ptInitial);
            int curPosErrInitial = Marshal.GetLastWin32Error();
            DiagnosticLogger.Log($"[HookThread] Initial GetCursorPos: ok={curPosOkInitial}, pt=({ptInitial.x},{ptInitial.y}), err={curPosErrInitial}");

            // Input Desktop への明示的アタッチ試行
            hInputDesk = NativeMethods.OpenInputDesktop(0, false, 0x01FF);
            int openErr = Marshal.GetLastWin32Error();
            DiagnosticLogger.Log($"[HookThread] OpenInputDesktop: handle=0x{hInputDesk:X}, err={openErr}");

            if (hInputDesk != IntPtr.Zero)
            {
                bool setDeskOk = NativeMethods.SetThreadDesktop(hInputDesk);
                int setDeskErr = Marshal.GetLastWin32Error();
                DiagnosticLogger.Log($"[HookThread] SetThreadDesktop: ok={setDeskOk}, err={setDeskErr}");

                bool curPosOkAfter = NativeMethods.GetCursorPos(out var ptAfter);
                int curPosErrAfter = Marshal.GetLastWin32Error();
                DiagnosticLogger.Log($"[HookThread] After SetThreadDesktop GetCursorPos: ok={curPosOkAfter}, pt=({ptAfter.x},{ptAfter.y}), err={curPosErrAfter}");
            }

            using var curProcess = Process.GetCurrentProcess();
            using var curModule = curProcess.MainModule;
            string? modName = curModule?.ModuleName;
            IntPtr hModule = NativeMethods.GetModuleHandle(modName);
            DiagnosticLogger.Log($"[HookThread] Thread started. TID={_hookThreadId}, Module={modName}, hModule={hModule}");

            if (_captureMouse)
            {
                _mouseProc = MouseHookCallback;
                _mouseHook = NativeMethods.SetWindowsHookEx(NativeConstants.WH_MOUSE_LL, _mouseProc, hModule, 0);
                int err = Marshal.GetLastWin32Error();
                DiagnosticLogger.Log($"[HookThread] WH_MOUSE_LL installed: hook={_mouseHook}, lastError={err}");
            }

            if (_captureKeyboard || _monitorEmergencyKey)
            {
                _keyboardProc = KeyboardHookCallback;
                _keyboardHook = NativeMethods.SetWindowsHookEx(NativeConstants.WH_KEYBOARD_LL, _keyboardProc, hModule, 0);
                int err = Marshal.GetLastWin32Error();
                DiagnosticLogger.Log($"[HookThread] WH_KEYBOARD_LL installed: hook={_keyboardHook}, lastError={err}");
            }
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Log($"[HookThread] Exception during hook setup: {ex}");
        }
        finally
        {
            _readyEvent.Set();
        }

        DiagnosticLogger.Log("[HookThread] Entering message loop");
        // メッセージループを開始
        while (NativeMethods.GetMessage(out var msg, IntPtr.Zero, 0, 0))
        {
            if (msg.message == NativeConstants.WM_STOP_HOOK || msg.message == NativeConstants.WM_QUIT)
            {
                DiagnosticLogger.Log($"[HookThread] Break message received: 0x{msg.message:X4}");
                break;
            }
            NativeMethods.TranslateMessage(ref msg);
            NativeMethods.DispatchMessage(ref msg);
        }
        DiagnosticLogger.Log("[HookThread] Exited message loop");

        // クリーンアップ
        if (_mouseHook != IntPtr.Zero)
        {
            bool res = NativeMethods.UnhookWindowsHookEx(_mouseHook);
            DiagnosticLogger.Log($"[HookThread] Unhook Mouse: result={res}");
            _mouseHook = IntPtr.Zero;
        }
        if (_keyboardHook != IntPtr.Zero)
        {
            bool res = NativeMethods.UnhookWindowsHookEx(_keyboardHook);
            DiagnosticLogger.Log($"[HookThread] Unhook Keyboard: result={res}");
            _keyboardHook = IntPtr.Zero;
        }
        if (hInputDesk != IntPtr.Zero)
        {
            NativeMethods.CloseDesktop(hInputDesk);
            hInputDesk = IntPtr.Zero;
        }
        _mouseProc = null;
        _keyboardProc = null;
    }

    private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && lParam != IntPtr.Zero)
        {
            var hookStruct = Marshal.PtrToStructure<NativeStructs.MSLLHOOKSTRUCT>(lParam);

            // 自ツールが注入した合成入力は除外
            if (hookStruct.dwExtraInfo != NativeConstants.SYNTHETIC_INPUT_MARKER)
            {
                DiagnosticCounters.IncrementMouseHookCallback();
                ProcessMouseEvent((int)wParam, hookStruct);
            }
        }
        return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    private void ProcessMouseEvent(int message, NativeStructs.MSLLHOOKSTRUCT hookStruct)
    {
        int x = hookStruct.pt.x;
        int y = hookStruct.pt.y;

        MacroEvent? macroEvent = null;

        switch (message)
        {
            case NativeConstants.WM_MOUSEMOVE:
                macroEvent = MacroEvent.CreateMouseMove(0, x, y);
                break;
            case NativeConstants.WM_LBUTTONDOWN:
                macroEvent = MacroEvent.CreateMouseButton(MacroEventType.MouseDown, 0, x, y, MouseButton.Left);
                break;
            case NativeConstants.WM_LBUTTONUP:
                macroEvent = MacroEvent.CreateMouseButton(MacroEventType.MouseUp, 0, x, y, MouseButton.Left);
                break;
            case NativeConstants.WM_RBUTTONDOWN:
                macroEvent = MacroEvent.CreateMouseButton(MacroEventType.MouseDown, 0, x, y, MouseButton.Right);
                break;
            case NativeConstants.WM_RBUTTONUP:
                macroEvent = MacroEvent.CreateMouseButton(MacroEventType.MouseUp, 0, x, y, MouseButton.Right);
                break;
            case NativeConstants.WM_MBUTTONDOWN:
                macroEvent = MacroEvent.CreateMouseButton(MacroEventType.MouseDown, 0, x, y, MouseButton.Middle);
                break;
            case NativeConstants.WM_MBUTTONUP:
                macroEvent = MacroEvent.CreateMouseButton(MacroEventType.MouseUp, 0, x, y, MouseButton.Middle);
                break;
            case NativeConstants.WM_MOUSEWHEEL:
                short wheelDelta = (short)((hookStruct.mouseData >> 16) & 0xFFFF);
                macroEvent = MacroEvent.CreateMouseWheel(0, x, y, wheelDelta);
                break;
            case NativeConstants.WM_XBUTTONDOWN:
                uint xBtnDown = (hookStruct.mouseData >> 16) & 0xFFFF;
                var btnDown = xBtnDown == NativeConstants.XBUTTON1 ? MouseButton.XButton1 : MouseButton.XButton2;
                macroEvent = MacroEvent.CreateMouseButton(MacroEventType.MouseDown, 0, x, y, btnDown);
                break;
            case NativeConstants.WM_XBUTTONUP:
                uint xBtnUp = (hookStruct.mouseData >> 16) & 0xFFFF;
                var btnUp = xBtnUp == NativeConstants.XBUTTON1 ? MouseButton.XButton1 : MouseButton.XButton2;
                macroEvent = MacroEvent.CreateMouseButton(MacroEventType.MouseUp, 0, x, y, btnUp);
                break;
        }

        if (macroEvent != null)
        {
            DiagnosticCounters.IncrementMouseEventsCreated();
            EventCaptured?.Invoke(macroEvent);
        }
    }

    private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && lParam != IntPtr.Zero)
        {
            var hookStruct = Marshal.PtrToStructure<NativeStructs.KBDLLHOOKSTRUCT>(lParam);

            // 自ツールが注入した合成入力は除外
            if (hookStruct.dwExtraInfo != NativeConstants.SYNTHETIC_INPUT_MARKER)
            {
                DiagnosticCounters.IncrementKeyboardHookCallback();
                int message = (int)wParam;
                int vk = (int)hookStruct.vkCode;

                // 緊急停止キー (F12) の検知
                if (vk == NativeConstants.VK_F12 && (message == NativeConstants.WM_KEYDOWN || message == NativeConstants.WM_SYSKEYDOWN))
                {
                    EmergencyStopRequested?.Invoke();
                }

                if (_captureKeyboard)
                {
                    ProcessKeyboardEvent(message, hookStruct);
                }
            }
        }
        return NativeMethods.CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private void ProcessKeyboardEvent(int message, NativeStructs.KBDLLHOOKSTRUCT hookStruct)
    {
        MacroEventType type;
        if (message == NativeConstants.WM_KEYDOWN || message == NativeConstants.WM_SYSKEYDOWN)
        {
            type = MacroEventType.KeyDown;
        }
        else if (message == NativeConstants.WM_KEYUP || message == NativeConstants.WM_SYSKEYUP)
        {
            type = MacroEventType.KeyUp;
        }
        else
        {
            return;
        }

        int vk = (int)hookStruct.vkCode;
        int scan = (int)hookStruct.scanCode;
        bool isExtended = (hookStruct.flags & NativeConstants.KEYEVENTF_EXTENDEDKEY) != 0;
        string keyName = ((System.Windows.Input.Key)System.Windows.Input.KeyInterop.KeyFromVirtualKey(vk)).ToString();

        DiagnosticCounters.IncrementKeyboardEventsCreated();
        var macroEvent = MacroEvent.CreateKeyEvent(type, 0, vk, scan, isExtended, keyName);
        EventCaptured?.Invoke(macroEvent);
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            StopHooks();
            _readyEvent.Dispose();
            _disposed = true;
        }
    }
}
