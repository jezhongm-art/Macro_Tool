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
            DiagnosticCounters.RecordFilterDecision(true, screenX, screenY, IntPtr.Zero, 0, IntPtr.Zero, 0, _currentProcessId, false, "BYPASS");
            return false;
        }

        var pt = new NativeStructs.POINT(screenX, screenY);
        IntPtr hwnd = NativeMethods.WindowFromPoint(pt);
        IntPtr fgHwnd = NativeMethods.GetForegroundWindow();
        NativeMethods.GetWindowThreadProcessId(fgHwnd, out uint fgPid);

        if (hwnd == IntPtr.Zero)
        {
            DiagnosticCounters.IncrementMouseFilterPassed();
            DiagnosticCounters.RecordFilterDecision(true, screenX, screenY, IntPtr.Zero, 0, fgHwnd, fgPid, _currentProcessId, false, "WINDOW_FROM_POINT_ZERO");
            return false;
        }

        NativeMethods.GetWindowThreadProcessId(hwnd, out uint processId);
        bool isSelf = (processId == _currentProcessId);
        string reason = isSelf ? "SELF_PID_MATCH" : "PASSED_EXTERNAL_PID";

        if (isSelf)
        {
            DiagnosticCounters.IncrementMouseFilterRejected();
        }
        else
        {
            DiagnosticCounters.IncrementMouseFilterPassed();
        }

        DiagnosticCounters.RecordFilterDecision(true, screenX, screenY, hwnd, processId, fgHwnd, fgPid, _currentProcessId, isSelf, reason);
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
            DiagnosticCounters.RecordFilterDecision(false, 0, 0, IntPtr.Zero, 0, IntPtr.Zero, 0, _currentProcessId, false, "BYPASS");
            return false;
        }

        IntPtr hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            DiagnosticCounters.IncrementKeyboardFilterPassed();
            DiagnosticCounters.RecordFilterDecision(false, 0, 0, IntPtr.Zero, 0, IntPtr.Zero, 0, _currentProcessId, false, "FOREGROUND_ZERO");
            return false;
        }

        NativeMethods.GetWindowThreadProcessId(hwnd, out uint processId);
        bool isSelf = (processId == _currentProcessId);
        string reason = isSelf ? "FOREGROUND_MATCH" : "PASSED_EXTERNAL_FOREGROUND";

        if (isSelf)
        {
            DiagnosticCounters.IncrementKeyboardFilterRejected();
        }
        else
        {
            DiagnosticCounters.IncrementKeyboardFilterPassed();
        }

        DiagnosticCounters.RecordFilterDecision(false, 0, 0, IntPtr.Zero, 0, hwnd, processId, _currentProcessId, isSelf, reason);
        return isSelf;
    }
}
