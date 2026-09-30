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
            _readyEvent.Wait(TimeSpan.FromSeconds(3));
            _isRunning = true;
        }
    }

    public void StopHooks()
    {
        lock (_syncLock)
        {
            if (!_isRunning) return;

            if (_hookThreadId != 0)
            {
                // 専用スレッドへ停止メッセージを送信
                NativeMethods.PostThreadMessage(_hookThreadId, NativeConstants.WM_STOP_HOOK, UIntPtr.Zero, IntPtr.Zero);
            }

            if (_hookThread != null && _hookThread.IsAlive)
            {
                _hookThread.Join(TimeSpan.FromSeconds(2));
            }

            _hookThread = null;
            _hookThreadId = 0;
            _isRunning = false;
        }
    }

    private void HookThreadStart()
    {
        _hookThreadId = NativeMethods.GetCurrentThreadId();
        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule;
        IntPtr hModule = NativeMethods.GetModuleHandle(curModule?.ModuleName);

        if (_captureMouse)
        {
            _mouseProc = MouseHookCallback;
            _mouseHook = NativeMethods.SetWindowsHookEx(NativeConstants.WH_MOUSE_LL, _mouseProc, hModule, 0);
        }

        if (_captureKeyboard || _monitorEmergencyKey)
        {
            _keyboardProc = KeyboardHookCallback;
            _keyboardHook = NativeMethods.SetWindowsHookEx(NativeConstants.WH_KEYBOARD_LL, _keyboardProc, hModule, 0);
        }

        _readyEvent.Set();

        // メッセージループを開始
        while (NativeMethods.GetMessage(out var msg, IntPtr.Zero, 0, 0))
        {
            if (msg.message == NativeConstants.WM_STOP_HOOK || msg.message == NativeConstants.WM_QUIT)
            {
                break;
            }
            NativeMethods.TranslateMessage(ref msg);
            NativeMethods.DispatchMessage(ref msg);
        }

        // クリーンアップ
        if (_mouseHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_mouseHook);
            _mouseHook = IntPtr.Zero;
        }
        if (_keyboardHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = IntPtr.Zero;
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
