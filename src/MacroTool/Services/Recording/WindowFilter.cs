using MacroTool.Services.Interop;

namespace MacroTool.Services.Recording;

public interface IWindowFilter
{
    bool BypassFilter { get; set; }
    bool IsSelfWindow(int screenX, int screenY);
    bool IsSelfForeground();
    void SetMainWindowHandle(IntPtr hwnd);
}

public class WindowFilter : IWindowFilter
{
    private readonly uint _currentProcessId = (uint)Environment.ProcessId;
    private IntPtr _mainWindowHandle = IntPtr.Zero;

    public bool BypassFilter { get; set; }

    public void SetMainWindowHandle(IntPtr hwnd)
    {
        _mainWindowHandle = hwnd;
    }

    /// <summary>
    /// 指定されたスクリーン座標にあるウィンドウが自アプリ（マクロツール）のものかどうかを判定
    /// </summary>
    public bool IsSelfWindow(int screenX, int screenY)
    {
        if (BypassFilter)
        {
            DiagnosticCounters.IncrementMouseFilterPassed();
            return false;
        }

        var pt = new NativeStructs.POINT(screenX, screenY);
        IntPtr hwnd = NativeMethods.WindowFromPoint(pt);
        if (hwnd == IntPtr.Zero)
        {
            DiagnosticCounters.IncrementMouseFilterPassed();
            return false;
        }

        NativeMethods.GetWindowThreadProcessId(hwnd, out uint processId);
        bool isSelf = processId == _currentProcessId;
        if (isSelf)
        {
            DiagnosticCounters.IncrementMouseFilterRejected();
        }
        else
        {
            DiagnosticCounters.IncrementMouseFilterPassed();
        }
        return isSelf;
    }

    /// <summary>
    /// 現在のフォアグラウンドウィンドウが自アプリ（マクロツール）のものかどうかを判定
    /// </summary>
    public bool IsSelfForeground()
    {
        if (BypassFilter)
        {
            DiagnosticCounters.IncrementKeyboardFilterPassed();
            return false;
        }

        IntPtr hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            DiagnosticCounters.IncrementKeyboardFilterPassed();
            return false;
        }

        NativeMethods.GetWindowThreadProcessId(hwnd, out uint processId);
        bool isSelf = processId == _currentProcessId;
        if (isSelf)
        {
            DiagnosticCounters.IncrementKeyboardFilterRejected();
        }
        else
        {
            DiagnosticCounters.IncrementKeyboardFilterPassed();
        }
        return isSelf;
    }
}
