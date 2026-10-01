using System.Diagnostics;
using System.Runtime.InteropServices;
using MacroTool.Models;
using MacroTool.Services.Interop;
using MacroTool.Services.Recording;
using Xunit;

namespace MacroTool.Tests;

public class HookDiagnosticsTests
{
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
}
