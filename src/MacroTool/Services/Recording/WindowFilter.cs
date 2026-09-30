using MacroTool.Services.Interop;

namespace MacroTool.Services.Recording;

public interface IWindowFilter
{
    bool IsSelfWindow(int screenX, int screenY);
    bool IsSelfForeground();
    void SetMainWindowHandle(IntPtr hwnd);
}

public class WindowFilter : IWindowFilter
{
    private readonly uint _currentProcessId = (uint)Environment.ProcessId;
    private IntPtr _mainWindowHandle = IntPtr.Zero;

    public void SetMainWindowHandle(IntPtr hwnd)
    {
        _mainWindowHandle = hwnd;
    }

    /// <summary>
    /// 指定されたスクリーン座標にあるウィンドウが自アプリ（マクロツール）のものかどうかを判定
    /// </summary>
    public bool IsSelfWindow(int screenX, int screenY)
    {
        var pt = new NativeStructs.POINT(screenX, screenY);
        IntPtr hwnd = NativeMethods.WindowFromPoint(pt);
        if (hwnd == IntPtr.Zero) return false;

        NativeMethods.GetWindowThreadProcessId(hwnd, out uint processId);
        return processId == _currentProcessId;
    }

    /// <summary>
    /// 現在のフォアグラウンドウィンドウが自アプリ（マクロツール）のものかどうかを判定
    /// </summary>
    public bool IsSelfForeground()
    {
        IntPtr hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return false;

        NativeMethods.GetWindowThreadProcessId(hwnd, out uint processId);
        return processId == _currentProcessId;
    }
}
