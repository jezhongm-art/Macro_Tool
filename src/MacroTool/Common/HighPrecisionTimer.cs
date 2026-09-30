using System.Diagnostics;
using MacroTool.Services.Interop;

namespace MacroTool.Common;

/// <summary>
/// 高精度タイマー管理および高精度待機を提供するクラス
/// </summary>
public sealed class HighPrecisionTimer : IDisposable
{
    private bool _isPeriodActive;
    private bool _disposed;

    public void BeginPeriod()
    {
        if (!_isPeriodActive)
        {
            NativeMethods.TimeBeginPeriod(1);
            _isPeriodActive = true;
        }
    }

    public void EndPeriod()
    {
        if (_isPeriodActive)
        {
            NativeMethods.TimeEndPeriod(1);
            _isPeriodActive = false;
        }
    }

    /// <summary>
    /// ハイブリッド待機: 指定ミリ秒待機する。
    /// 2ms以上残っている間は Task.Delay でCPU負荷を抑え、残りの微小時間は SpinWait で高精度に合わせる。
    /// </summary>
    public static async Task PreciseDelayAsync(double targetDelayMs, CancellationToken ct)
    {
        if (targetDelayMs <= 0) return;

        var sw = Stopwatch.StartNew();

        // 2ms 以上ある場合はスリープしてスレッドを譲渡
        if (targetDelayMs > 2.0)
        {
            int sleepMs = (int)(targetDelayMs - 2.0);
            await Task.Delay(sleepMs, ct).ConfigureAwait(false);
        }

        // 残り時間は SpinWait で極小のジッターで待機
        var spinWait = new SpinWait();
        while (sw.Elapsed.TotalMilliseconds < targetDelayMs)
        {
            ct.ThrowIfCancellationRequested();
            spinWait.SpinOnce();
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            EndPeriod();
            _disposed = true;
        }
    }
}
