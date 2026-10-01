using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace HookProbe;

public static class Program
{
    // Win32 Constants
    private const int WH_MOUSE_LL = 14;
    private const int WH_KEYBOARD_LL = 13;

    private const int WM_MOUSEMOVE = 0x0200;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_RBUTTONDOWN = 0x0204;
    private const int WM_RBUTTONUP = 0x0205;
    private const int WM_MBUTTONDOWN = 0x0207;
    private const int WM_MBUTTONUP = 0x0208;
    private const int WM_MOUSEWHEEL = 0x020A;

    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_SYSKEYUP = 0x0105;

    private const uint WM_QUIT = 0x0012;
    private const uint WM_STOP = 0x0464;

    private const uint LLMHF_INJECTED = 0x00000001;
    private const uint LLMHF_LOWER_IL_INJECTED = 0x00000002;

    private const uint LLKHF_INJECTED = 0x00000010;
    private const uint LLKHF_LOWER_IL_INJECTED = 0x00000002;

    private const int UOI_NAME = 2;

    // Win32 Structs
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int x;
        public int y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MSLLHOOKSTRUCT
    {
        public POINT pt;
        public uint mouseData;
        public uint flags;
        public uint time;
        public UIntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct KBDLLHOOKSTRUCT
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public UIntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public UIntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public POINT pt;
    }

    // Win32 P/Invoke
    public delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr OpenInputDesktop(uint dwFlags, [MarshalAs(UnmanagedType.Bool)] bool fInherit, uint dwDesiredAccess);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetThreadDesktop(IntPtr hDesktop);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr GetThreadDesktop(uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CloseDesktop(IntPtr hDesktop);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetUserObjectInformation(IntPtr hObj, int nIndex, [Out] byte[] pvInfo, uint nLength, out uint lpnLengthNeeded);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool TranslateMessage([In] ref MSG lpMsg);

    [DllImport("user32.dll")]
    public static extern IntPtr DispatchMessage([In] ref MSG lpMsg);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool PostThreadMessage(uint idThread, uint msg, UIntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    public static extern uint GetCurrentThreadId();

    // Counters
    public static long MouseCallbacks = 0;
    public static long MousePhysical = 0;
    public static long MouseInjected = 0;

    public static long KeyboardCallbacks = 0;
    public static long KeyboardPhysical = 0;
    public static long KeyboardInjected = 0;

    public static string CurrentDesktopName = "(unknown)";
    public static string InputDesktopName = "(unknown)";
    public static string HookThreadDesktopName = "(unknown)";

    public static bool HookThreadRunning = false;
    public static bool MouseHookInstalled = false;
    public static bool KeyboardHookInstalled = false;
    public static bool MouseHookInstalledEver = false;
    public static bool KeyboardHookInstalledEver = false;
    public static bool MessageLoopRan = false;
    public static bool InputDesktopOk = false;
    public static bool SetThreadDesktopSuccess = false;
    public static int SetThreadDesktopError = 0;
    public static string? HookThreadError = null;

    public static string LastCallbackTime = "None";
    public static string LastCallbackDetail = "None";

    private static readonly ConcurrentQueue<string> EventLog = new();
    private static readonly object FileLock = new();
    private static string LogPath = "hookprobe.log";

    private static IntPtr _mouseHook = IntPtr.Zero;
    private static IntPtr _keyboardHook = IntPtr.Zero;
    private static HookProc? _mouseProc;
    private static HookProc? _keyboardProc;
    private static uint _hookThreadId;
    private static Thread? _hookThread;
    private static readonly ManualResetEventSlim _readyEvent = new(false);

    public static void Main(string[] args)
    {
        try
        {
            Console.OutputEncoding = Encoding.UTF8;
            if (!Console.IsOutputRedirected)
            {
                Console.CursorVisible = false;
            }
        }
        catch { }

        LogPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "hookprobe.log");
        try
        {
            File.WriteAllText(LogPath, $"=== HookProbe Log Started {DateTime.Now} ===\n");
        }
        catch { }

        Log("HookProbe starting...");

        // 診断: メインスレッドのデスクトップ取得
        uint mainTid = GetCurrentThreadId();
        IntPtr hMainDesktop = GetThreadDesktop(mainTid);
        CurrentDesktopName = GetDesktopName(hMainDesktop);
        Log($"Main Thread Desktop: handle=0x{hMainDesktop:X}, name='{CurrentDesktopName}'");

        // 診断: OpenInputDesktop
        IntPtr hProbeInput = OpenInputDesktop(0, false, 0x01FF);
        int inputErr = Marshal.GetLastWin32Error();
        InputDesktopName = hProbeInput != IntPtr.Zero ? GetDesktopName(hProbeInput) : $"(failed err={inputErr})";
        Log($"Input Desktop: handle=0x{hProbeInput:X}, name='{InputDesktopName}', err={inputErr}");
        if (hProbeInput != IntPtr.Zero)
        {
            CloseDesktop(hProbeInput);
        }

        // 専用フックスレッド起動
        _readyEvent.Reset();
        _hookThread = new Thread(HookThreadEntryPoint)
        {
            IsBackground = true,
            Name = "HookProbeDedicatedThread"
        };
        _hookThread.SetApartmentState(ApartmentState.STA);
        _hookThread.Start();

        bool ready = _readyEvent.Wait(TimeSpan.FromSeconds(3));
        Log($"HookThread ready={ready}, MouseHookInstalled={MouseHookInstalled}, KeyboardHookInstalled={KeyboardHookInstalled}");

        // 画面更新タイマースレッド
        using var cancelSource = new CancellationTokenSource();
        var displayTask = Task.Run(() => DisplayLoop(cancelSource.Token));

        // 終了待機 (Q キー または Enter または Ctrl+C または 外部キャンセル)
        Console.CancelKeyPress += (s, e) =>
        {
            e.Cancel = true;
            cancelSource.Cancel();
        };

        while (!cancelSource.IsCancellationRequested)
        {
            try
            {
                if (!Console.IsInputRedirected && Console.KeyAvailable)
                {
                    var key = Console.ReadKey(true);
                    if (key.Key == ConsoleKey.Q || key.Key == ConsoleKey.Escape)
                    {
                        cancelSource.Cancel();
                        break;
                    }
                    if (key.Key == ConsoleKey.R)
                    {
                        // カウンタリセット
                        Interlocked.Exchange(ref MouseCallbacks, 0);
                        Interlocked.Exchange(ref MousePhysical, 0);
                        Interlocked.Exchange(ref MouseInjected, 0);
                        Interlocked.Exchange(ref KeyboardCallbacks, 0);
                        Interlocked.Exchange(ref KeyboardPhysical, 0);
                        Interlocked.Exchange(ref KeyboardInjected, 0);
                        EventLog.Clear();
                        Log("Counters reset by user.");
                    }
                }
            }
            catch { }
            Thread.Sleep(100);
        }

        // 停止処理
        Log("Stopping HookThread...");
        if (_hookThreadId != 0)
        {
            PostThreadMessage(_hookThreadId, WM_STOP, UIntPtr.Zero, IntPtr.Zero);
        }

        if (_hookThread != null && _hookThread.IsAlive)
        {
            _hookThread.Join(TimeSpan.FromSeconds(2));
        }

        try { displayTask.Wait(1000); } catch { }
        try
        {
            if (!Console.IsOutputRedirected)
            {
                Console.CursorVisible = true;
                Console.Clear();
            }
        }
        catch { }

        PrintFinalSummary();
    }

    private static void HookThreadEntryPoint()
    {
        IntPtr hInputDesk = IntPtr.Zero;
        try
        {
            _hookThreadId = GetCurrentThreadId();
            HookThreadRunning = true;

            // 初期状態の Thread Desktop
            IntPtr initialDesk = GetThreadDesktop(_hookThreadId);
            string initialDeskName = GetDesktopName(initialDesk);
            Log($"[HookThread] Initial TID={_hookThreadId}, Desktop=0x{initialDesk:X} ('{initialDeskName}')");

            // OpenInputDesktop
            hInputDesk = OpenInputDesktop(0, false, 0x01FF);
            int openErr = Marshal.GetLastWin32Error();
            InputDesktopOk = (hInputDesk != IntPtr.Zero);
            string inputDeskName = hInputDesk != IntPtr.Zero ? GetDesktopName(hInputDesk) : $"(failed err={openErr})";
            InputDesktopName = inputDeskName;
            Log($"[HookThread] OpenInputDesktop: handle=0x{hInputDesk:X} ('{inputDeskName}'), err={openErr}");

            if (hInputDesk != IntPtr.Zero)
            {
                SetThreadDesktopSuccess = SetThreadDesktop(hInputDesk);
                SetThreadDesktopError = Marshal.GetLastWin32Error();
                IntPtr afterDesk = GetThreadDesktop(_hookThreadId);
                HookThreadDesktopName = GetDesktopName(afterDesk);
                Log($"[HookThread] SetThreadDesktop: ok={SetThreadDesktopSuccess}, err={SetThreadDesktopError}, CurrentDesk='{HookThreadDesktopName}'");
            }
            else
            {
                HookThreadDesktopName = initialDeskName;
            }

            using var curProcess = Process.GetCurrentProcess();
            using var curModule = curProcess.MainModule;
            string? modName = curModule?.ModuleName;
            IntPtr hModule = GetModuleHandle(modName);
            Log($"[HookThread] Module={modName}, hModule=0x{hModule:X}");

            // WH_MOUSE_LL 登録
            _mouseProc = MouseHookCallback;
            _mouseHook = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, hModule, 0);
            int mouseErr = Marshal.GetLastWin32Error();
            MouseHookInstalled = (_mouseHook != IntPtr.Zero);
            MouseHookInstalledEver = (_mouseHook != IntPtr.Zero);
            Log($"[HookThread] WH_MOUSE_LL: hook=0x{_mouseHook:X}, err={mouseErr}");

            // WH_KEYBOARD_LL 登録
            _keyboardProc = KeyboardHookCallback;
            _keyboardHook = SetWindowsHookEx(WH_KEYBOARD_LL, _keyboardProc, hModule, 0);
            int kbdErr = Marshal.GetLastWin32Error();
            KeyboardHookInstalled = (_keyboardHook != IntPtr.Zero);
            KeyboardHookInstalledEver = (_keyboardHook != IntPtr.Zero);
            Log($"[HookThread] WH_KEYBOARD_LL: hook=0x{_keyboardHook:X}, err={kbdErr}");
        }
        catch (Exception ex)
        {
            HookThreadError = ex.Message;
            Log($"[HookThread] Exception during setup: {ex}");
        }
        finally
        {
            _readyEvent.Set();
        }

        Log("[HookThread] Entering message loop...");
        MessageLoopRan = true;
        while (GetMessage(out var msg, IntPtr.Zero, 0, 0))
        {
            if (msg.message == WM_STOP || msg.message == WM_QUIT)
            {
                Log($"[HookThread] Message loop break received: 0x{msg.message:X4}");
                break;
            }
            TranslateMessage(ref msg);
            DispatchMessage(ref msg);
        }
        Log("[HookThread] Exited message loop");

        // アンフック
        if (_mouseHook != IntPtr.Zero)
        {
            bool unhookMouse = UnhookWindowsHookEx(_mouseHook);
            Log($"[HookThread] Unhook Mouse: result={unhookMouse}");
            _mouseHook = IntPtr.Zero;
            MouseHookInstalled = false;
        }

        if (_keyboardHook != IntPtr.Zero)
        {
            bool unhookKbd = UnhookWindowsHookEx(_keyboardHook);
            Log($"[HookThread] Unhook Keyboard: result={unhookKbd}");
            _keyboardHook = IntPtr.Zero;
            KeyboardHookInstalled = false;
        }

        if (hInputDesk != IntPtr.Zero)
        {
            CloseDesktop(hInputDesk);
            hInputDesk = IntPtr.Zero;
        }

        HookThreadRunning = false;
    }

    private static IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && lParam != IntPtr.Zero)
        {
            Interlocked.Increment(ref MouseCallbacks);
            var s = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);

            bool isInjected = (s.flags & LLMHF_INJECTED) != 0 || (s.flags & LLMHF_LOWER_IL_INJECTED) != 0;
            if (isInjected)
            {
                Interlocked.Increment(ref MouseInjected);
            }
            else
            {
                Interlocked.Increment(ref MousePhysical);
            }

            int msg = (int)wParam;
            string msgName = msg switch
            {
                WM_MOUSEMOVE => "MouseMove",
                WM_LBUTTONDOWN => "LeftDown",
                WM_LBUTTONUP => "LeftUp",
                WM_RBUTTONDOWN => "RightDown",
                WM_RBUTTONUP => "RightUp",
                WM_MBUTTONDOWN => "MiddleDown",
                WM_MBUTTONUP => "MiddleUp",
                WM_MOUSEWHEEL => "MouseWheel",
                _ => $"0x{msg:X4}"
            };

            string origin = isInjected ? "INJECTED" : "PHYSICAL";
            string timeStr = DateTime.Now.ToString("HH:mm:ss.fff");
            LastCallbackTime = timeStr;
            LastCallbackDetail = $"[Mouse] {msgName} at ({s.pt.x}, {s.pt.y}) [{origin}] flags=0x{s.flags:X}";

            // ログ蓄積 (直近20件)
            AddEventLog($"{timeStr} [Mouse] {msgName} ({s.pt.x},{s.pt.y}) [{origin}]");
        }
        return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    private static IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && lParam != IntPtr.Zero)
        {
            Interlocked.Increment(ref KeyboardCallbacks);
            var s = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);

            bool isInjected = (s.flags & LLKHF_INJECTED) != 0 || (s.flags & LLKHF_LOWER_IL_INJECTED) != 0;
            if (isInjected)
            {
                Interlocked.Increment(ref KeyboardInjected);
            }
            else
            {
                Interlocked.Increment(ref KeyboardPhysical);
            }

            int msg = (int)wParam;
            string msgName = msg switch
            {
                WM_KEYDOWN => "KeyDown",
                WM_KEYUP => "KeyUp",
                WM_SYSKEYDOWN => "SysKeyDown",
                WM_SYSKEYUP => "SysKeyUp",
                _ => $"0x{msg:X4}"
            };

            string origin = isInjected ? "INJECTED" : "PHYSICAL";
            string timeStr = DateTime.Now.ToString("HH:mm:ss.fff");
            LastCallbackTime = timeStr;
            LastCallbackDetail = $"[Keyboard] {msgName} vk=0x{s.vkCode:X2} scan=0x{s.scanCode:X2} [{origin}] flags=0x{s.flags:X}";

            AddEventLog($"{timeStr} [Keyboard] {msgName} vk=0x{s.vkCode:X2} [{origin}]");
        }
        return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private static void AddEventLog(string item)
    {
        EventLog.Enqueue(item);
        while (EventLog.Count > 15)
        {
            EventLog.TryDequeue(out _);
        }
    }

    private static DateTime _lastRedirectedPrint = DateTime.MinValue;

    private static void DisplayLoop(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                if (Console.IsOutputRedirected)
                {
                    // リダイレクト環境: 1秒ごとに1行サマリーを出力
                    if ((DateTime.UtcNow - _lastRedirectedPrint).TotalSeconds >= 1.0)
                    {
                        _lastRedirectedPrint = DateTime.UtcNow;
                        Console.WriteLine($"[STATUS] Mouse(Phy={Interlocked.Read(ref MousePhysical)},Inj={Interlocked.Read(ref MouseInjected)},Total={Interlocked.Read(ref MouseCallbacks)}) | Kbd(Phy={Interlocked.Read(ref KeyboardPhysical)},Inj={Interlocked.Read(ref KeyboardInjected)},Total={Interlocked.Read(ref KeyboardCallbacks)}) | Last: {LastCallbackDetail}");
                    }
                }
                else
                {
                    RenderScreen();
                }
            }
            catch
            {
                // コンソールリサイズ等の例外を無視
            }
            Thread.Sleep(100);
        }
    }

    private static void RenderScreen()
    {
        var sb = new StringBuilder();
        sb.AppendLine("================================================================================");
        sb.AppendLine("                       HOOKPROBE - INDEPENDENT HOOK TEST                        ");
        sb.AppendLine("================================================================================");
        sb.AppendLine($"  Hook Thread Running      : {(HookThreadRunning ? "YES" : "NO")}");
        sb.AppendLine($"  Mouse Hook Installed     : {(MouseHookInstalled ? "YES" : "NO")}");
        sb.AppendLine($"  Keyboard Hook Installed  : {(KeyboardHookInstalled ? "YES" : "NO")}");
        sb.AppendLine("--------------------------------------------------------------------------------");
        sb.AppendLine($"  Current Desktop          : {CurrentDesktopName}");
        sb.AppendLine($"  Input Desktop            : {InputDesktopName}");
        sb.AppendLine($"  Hook Thread Desktop      : {HookThreadDesktopName}");
        sb.AppendLine("--------------------------------------------------------------------------------");
        sb.AppendLine($"  Mouse Callbacks          : {Interlocked.Read(ref MouseCallbacks),8} | Physical: {Interlocked.Read(ref MousePhysical),8} | Injected: {Interlocked.Read(ref MouseInjected),8}");
        sb.AppendLine($"  Keyboard Callbacks       : {Interlocked.Read(ref KeyboardCallbacks),8} | Physical: {Interlocked.Read(ref KeyboardPhysical),8} | Injected: {Interlocked.Read(ref KeyboardInjected),8}");
        sb.AppendLine("--------------------------------------------------------------------------------");
        sb.AppendLine($"  Last Callback Time       : {LastCallbackTime}");
        sb.AppendLine($"  Last Callback Detail     : {LastCallbackDetail}");
        sb.AppendLine("================================================================================");
        sb.AppendLine("  [USER PHYSICAL TEST GUIDE]");
        sb.AppendLine("   Test A : Move physical mouse for ~10 seconds. (Expect: Mouse physical > 0)");
        sb.AppendLine("   Test B : Left-click 5 times physically.      (Expect: Mouse physical increments)");
        sb.AppendLine("   Test C : Press A, B, C, Enter, Space.         (Expect: Keyboard physical increments)");
        sb.AppendLine("   Test D : Drag mouse physically.              (Expect: Mouse physical increments)");
        sb.AppendLine("--------------------------------------------------------------------------------");
        sb.AppendLine("  Controls: [Q] or [ESC] = Quit & Summary | [R] = Reset Counters");
        sb.AppendLine("================================================================================");
        sb.AppendLine("  Recent Event Stream (Last 12 events):");

        var snapshot = EventLog.ToArray();
        int count = 0;
        for (int i = Math.Max(0, snapshot.Length - 12); i < snapshot.Length; i++)
        {
            sb.AppendLine($"    {snapshot[i]}");
            count++;
        }
        for (int i = count; i < 12; i++)
        {
            sb.AppendLine("    -");
        }
        sb.AppendLine("================================================================================");

        try
        {
            Console.SetCursorPosition(0, 0);
            Console.Write(sb.ToString());
        }
        catch
        {
            try
            {
                Console.Clear();
                Console.Write(sb.ToString());
            }
            catch { }
        }
    }

    private static void PrintFinalSummary()
    {
        string summary = $@"
================================================================================
                         HOOKPROBE FINAL TEST SUMMARY                           
================================================================================
【HookProbe】

Mouse Hook:
{(MouseHookInstalledEver ? "成功" : "失敗")}

Keyboard Hook:
{(KeyboardHookInstalledEver ? "成功" : "失敗")}

Physical Mouse:
{Interlocked.Read(ref MousePhysical)}

Injected Mouse:
{Interlocked.Read(ref MouseInjected)}

Physical Keyboard:
{Interlocked.Read(ref KeyboardPhysical)}

Injected Keyboard:
{Interlocked.Read(ref KeyboardInjected)}

Hook Thread:
{(HookThreadError == null ? "正常" : $"問題あり ({HookThreadError})")}

Message Loop:
{(MessageLoopRan ? "正常" : "問題あり")}

Input Desktop:
{(InputDesktopOk ? "正常" : $"問題あり ({InputDesktopName})")}

================================================================================
Desktop Diagnostics:
  Main Thread Desktop       : {CurrentDesktopName}
  OpenInputDesktop Name     : {InputDesktopName}
  Hook Thread Desktop       : {HookThreadDesktopName}
  SetThreadDesktop Success  : {SetThreadDesktopSuccess} (Error={SetThreadDesktopError})
================================================================================
Log File: {LogPath}
";
        Console.WriteLine(summary);
        Log(summary);
    }

    private static string GetDesktopName(IntPtr hDesktop)
    {
        if (hDesktop == IntPtr.Zero) return "(null)";
        byte[] buffer = new byte[512];
        if (GetUserObjectInformation(hDesktop, UOI_NAME, buffer, (uint)buffer.Length, out uint lengthNeeded))
        {
            return Encoding.Unicode.GetString(buffer, 0, (int)lengthNeeded).TrimEnd('\0');
        }
        return $"(err:{Marshal.GetLastWin32Error()})";
    }

    private static void Log(string message)
    {
        try
        {
            lock (FileLock)
            {
                File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}\n");
            }
        }
        catch
        {
        }
    }
}
