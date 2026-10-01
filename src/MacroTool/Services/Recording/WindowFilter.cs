using MacroTool.Services.Interop;

namespace MacroTool.Services.Recording;

public enum WindowFilterVerdict
{
    Self,       // 自ツールウィンドウに対する操作 -> 除外 (Reject)
    External,   // 外部アプリケーションに対する操作 -> 記録 (Pass)
    Error       // ウィンドウ/プロセス情報取得失敗 -> 安全のため記録 (Pass)
}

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
        // 1. フィルターバイパスモード時は無条件に通過
        if (BypassFilter)
        {
            DiagnosticCounters.IncrementMouseFilterPassed();
            DiagnosticCounters.RecordFilterDecision(true, screenX, screenY, IntPtr.Zero, 0, IntPtr.Zero, 0, _currentProcessId, false, "BYPASS", "EXTERNAL");
            return false;
        }

        var pt = new NativeStructs.POINT(screenX, screenY);
        IntPtr hwnd = NativeMethods.WindowFromPoint(pt);
        IntPtr fgHwnd = NativeMethods.GetForegroundWindow();
        uint fgPid = 0;
        if (fgHwnd != IntPtr.Zero)
        {
            NativeMethods.GetWindowThreadProcessId(fgHwnd, out fgPid);
        }

        // 2. HWND取得失敗 (画面外・DirectX全画面・デスクトップなど)
        if (hwnd == IntPtr.Zero)
        {
            // 自アプリウィンドウとは確定できないため、安全に外部操作としてPass
            DiagnosticCounters.IncrementMouseFilterPassed();
            DiagnosticCounters.RecordFilterDecision(true, screenX, screenY, IntPtr.Zero, 0, fgHwnd, fgPid, _currentProcessId, false, "ERROR_HWND_ZERO", "ERROR");
            return false;
        }

        // 3. PID取得
        NativeMethods.GetWindowThreadProcessId(hwnd, out uint targetPid);
        if (targetPid == 0)
        {
            // PID取得不能時も自アプリと決めつけず安全にPass
            DiagnosticCounters.IncrementMouseFilterPassed();
            DiagnosticCounters.RecordFilterDecision(true, screenX, screenY, hwnd, 0, fgHwnd, fgPid, _currentProcessId, false, "ERROR_PID_ZERO", "ERROR");
            return false;
        }

        // 4. プロセスID照合 (MacroTool PID と 対象ウィンドウPID の比較)
        bool isSelf = (targetPid == _currentProcessId);
        string verdict = isSelf ? "SELF" : "EXTERNAL";
        string reason = isSelf ? "SELF_PID_MATCH" : "EXTERNAL_PID";

        if (isSelf)
        {
            DiagnosticCounters.IncrementMouseFilterRejected();
        }
        else
        {
            DiagnosticCounters.IncrementMouseFilterPassed();
        }

        DiagnosticCounters.RecordFilterDecision(true, screenX, screenY, hwnd, targetPid, fgHwnd, fgPid, _currentProcessId, isSelf, reason, verdict);
        return isSelf;
    }

    /// <summary>
    /// 現在のフォアグラウンドウィンドウが自アプリ（マクロツール）のものかどうかを判定
    /// </summary>
    public bool IsSelfForeground()
    {
        // 1. フィルターバイパスモード時
        if (BypassFilter)
        {
            DiagnosticCounters.IncrementKeyboardFilterPassed();
            DiagnosticCounters.RecordFilterDecision(false, 0, 0, IntPtr.Zero, 0, IntPtr.Zero, 0, _currentProcessId, false, "BYPASS", "EXTERNAL");
            return false;
        }

        // 2. フォアグラウンドウィンドウ取得
        IntPtr fgHwnd = NativeMethods.GetForegroundWindow();
        if (fgHwnd == IntPtr.Zero)
        {
            // フォーカス遷移中等のため自アプリ確定ではない -> Pass
            DiagnosticCounters.IncrementKeyboardFilterPassed();
            DiagnosticCounters.RecordFilterDecision(false, 0, 0, IntPtr.Zero, 0, IntPtr.Zero, 0, _currentProcessId, false, "ERROR_FOREGROUND_ZERO", "ERROR");
            return false;
        }

        // 3. フォアグラウンドPID取得
        NativeMethods.GetWindowThreadProcessId(fgHwnd, out uint fgPid);
        if (fgPid == 0)
        {
            // PID取得失敗時 -> Pass
            DiagnosticCounters.IncrementKeyboardFilterPassed();
            DiagnosticCounters.RecordFilterDecision(false, 0, 0, IntPtr.Zero, 0, fgHwnd, 0, _currentProcessId, false, "ERROR_FOREGROUND_PID_ZERO", "ERROR");
            return false;
        }

        // 4. プロセスID照合
        bool isSelf = (fgPid == _currentProcessId);
        string verdict = isSelf ? "SELF" : "EXTERNAL";
        string reason = isSelf ? "SELF_FOREGROUND_MATCH" : "EXTERNAL_FOREGROUND";

        if (isSelf)
        {
            DiagnosticCounters.IncrementKeyboardFilterRejected();
        }
        else
        {
            DiagnosticCounters.IncrementKeyboardFilterPassed();
        }

        DiagnosticCounters.RecordFilterDecision(false, 0, 0, IntPtr.Zero, 0, fgHwnd, fgPid, _currentProcessId, isSelf, reason, verdict);
        return isSelf;
    }
}
