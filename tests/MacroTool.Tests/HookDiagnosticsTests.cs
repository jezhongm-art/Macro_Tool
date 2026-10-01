using System.Diagnostics;
using System.Runtime.InteropServices;
using MacroTool.Models;
using MacroTool.Services.Interop;
using MacroTool.Services.Recording;
using Xunit;

namespace MacroTool.Tests;

public class HookDiagnosticsTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper _output;

    public HookDiagnosticsTests(Xunit.Abstractions.ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void TestWindowFromPointAndForeground()
    {
        IntPtr hDesktop = NativeMethods.OpenInputDesktop(0, false, 0x01FF);
        bool setDesk = false;
        int lastDeskErr = 0;
        if (hDesktop != IntPtr.Zero)
        {
            setDesk = NativeMethods.SetThreadDesktop(hDesktop);
            lastDeskErr = Marshal.GetLastWin32Error();
        }

        var filter = new WindowFilter();
        var curPid = (uint)Environment.ProcessId;

        // Cursor pos
        bool hasCursor = NativeMethods.GetCursorPos(out var curPos);

        // Foreground
        IntPtr fgHwnd = NativeMethods.GetForegroundWindow();
        NativeMethods.GetWindowThreadProcessId(fgHwnd, out uint fgPid);

        // WindowFromPoint at cursor
        IntPtr curHwnd = NativeMethods.WindowFromPoint(curPos);
        NativeMethods.GetWindowThreadProcessId(curHwnd, out uint curPointPid);

        // WindowFromPoint at (500, 500)
        IntPtr ptHwnd500 = NativeMethods.WindowFromPoint(new NativeStructs.POINT(500, 500));
        NativeMethods.GetWindowThreadProcessId(ptHwnd500, out uint ptPid500);

        bool isSelfFg = filter.IsSelfForeground();
        bool isSelfCur = filter.IsSelfWindow(curPos.x, curPos.y);

        _output.WriteLine($"curPid={curPid}, hDesktop=0x{hDesktop:X}, setDesk={setDesk}(err={lastDeskErr}), hasCursor={hasCursor} at ({curPos.x},{curPos.y})");
        _output.WriteLine($"Foreground: HWND=0x{fgHwnd:X}, PID={fgPid}, isSelfFg={isSelfFg}");
        _output.WriteLine($"AtCursor: HWND=0x{curHwnd:X}, PID={curPointPid}, isSelfCur={isSelfCur}");
        _output.WriteLine($"At500x500: HWND=0x{ptHwnd500:X}, PID={ptPid500}");

        if (hDesktop != IntPtr.Zero) NativeMethods.CloseDesktop(hDesktop);
    }

    [Fact]
    public void TestHookRegistrationDirectly()
    {
        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule;
        string? moduleName = curModule?.ModuleName;
        IntPtr hModule = NativeMethods.GetModuleHandle(moduleName);
        int lastErrorMod = Marshal.GetLastWin32Error();

        // テスト用のProc
        NativeMethods.HookProc mouseProc = (nCode, wParam, lParam) => NativeMethods.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        NativeMethods.HookProc keyboardProc = (nCode, wParam, lParam) => NativeMethods.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);

        IntPtr mouseHook = NativeMethods.SetWindowsHookEx(NativeConstants.WH_MOUSE_LL, mouseProc, hModule, 0);
        int lastErrorMouse = Marshal.GetLastWin32Error();

        IntPtr keyboardHook = NativeMethods.SetWindowsHookEx(NativeConstants.WH_KEYBOARD_LL, keyboardProc, hModule, 0);
        int lastErrorKeyboard = Marshal.GetLastWin32Error();

        // IntPtr.Zero でのテスト
        IntPtr mouseHookZero = NativeMethods.SetWindowsHookEx(NativeConstants.WH_MOUSE_LL, mouseProc, IntPtr.Zero, 0);
        int lastErrorMouseZero = Marshal.GetLastWin32Error();

        // アンフック
        if (mouseHook != IntPtr.Zero) NativeMethods.UnhookWindowsHookEx(mouseHook);
        if (keyboardHook != IntPtr.Zero) NativeMethods.UnhookWindowsHookEx(keyboardHook);
        if (mouseHookZero != IntPtr.Zero) NativeMethods.UnhookWindowsHookEx(mouseHookZero);

        // 結果を出力 (テスト失敗させてメッセージを確認、あるいはAssert)
        Assert.True(mouseHook != IntPtr.Zero, $"Mouse hook failed with module={moduleName}, hModule={hModule}, err={lastErrorMouse}");
        Assert.True(keyboardHook != IntPtr.Zero, $"Keyboard hook failed with module={moduleName}, hModule={hModule}, err={lastErrorKeyboard}");
    }

    [Fact]
    public void HookManager_StartAndStop_SucceedsWithoutException()
    {
        using var hookManager = new HookManager();
        Assert.False(hookManager.IsRunning);

        hookManager.StartHooks(captureMouse: true, captureKeyboard: true, monitorEmergencyKey: false);
        Assert.True(hookManager.IsRunning);

        Thread.Sleep(100);

        hookManager.StopHooks();
        Assert.False(hookManager.IsRunning);
    }

    [Fact]
    public void WindowFilter_BypassFilter_AlwaysPasses()
    {
        var filter = new WindowFilter();
        filter.BypassFilter = true;

        // BypassFilter = true ならば IsSelfWindow は常に false (Pass)
        Assert.False(filter.IsSelfWindow(0, 0));
        var mouseDecision = MacroTool.Services.DiagnosticCounters.LatestMouseDecision;
        Assert.True(mouseDecision.HasValue);
        Assert.Equal("EXTERNAL", mouseDecision.Value.Verdict);
        Assert.False(mouseDecision.Value.IsSelf);

        // BypassFilter = true ならば IsSelfForeground は常に false (Pass)
        Assert.False(filter.IsSelfForeground());
        var kbdDecision = MacroTool.Services.DiagnosticCounters.LatestKeyboardDecision;
        Assert.True(kbdDecision.HasValue);
        Assert.Equal("EXTERNAL", kbdDecision.Value.Verdict);
        Assert.False(kbdDecision.Value.IsSelf);
    }

    [Fact]
    public void WindowFilter_WhenPointNotInSelf_VerdictIsExternal()
    {
        var filter = new WindowFilter();
        filter.BypassFilter = false;

        // (0, 0) 通常はデスクトップまたはタスクバー等、テストランナープロセスのウィンドウではない
        bool isSelf = filter.IsSelfWindow(0, 0);
        var decision = MacroTool.Services.DiagnosticCounters.LatestMouseDecision;
        Assert.True(decision.HasValue);

        // 自プロセスのPIDと異なるため、isSelf は false (EXTERNAL または ERROR)
        Assert.False(isSelf);
        Assert.NotEqual("SELF", decision.Value.Verdict);
    }
}
