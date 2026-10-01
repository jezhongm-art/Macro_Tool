using System.Diagnostics;
using MacroTool.Common;
using MacroTool.Models;
using MacroTool.Services.Interop;

namespace MacroTool.Services.Playback;

public class MacroPlayer : IMacroPlayer
{
    private readonly IInputSimulator _inputSimulator;
    private readonly ISafetyManager _safetyManager;
    private readonly HighPrecisionTimer _timer = new();
    private readonly object _lock = new();

    private CancellationTokenSource? _internalCts;
    private bool _isPlaying;
    private volatile bool _isPaused;
    private volatile TaskCompletionSource<bool>? _pauseTcs;
    private int _currentLoop;
    private bool _disposed;

    public event Action<int, int>? PlaybackProgressChanged;
    public event Action<int>? LoopIterationChanged;
    public event Action? PlaybackCompleted;
    public event Action? PlaybackCancelled;

    public bool IsPlaying => _isPlaying;
    public bool IsPaused => _isPaused;
    public int CurrentLoop => _currentLoop;

    public MacroPlayer(IInputSimulator inputSimulator, ISafetyManager safetyManager)
    {
        _inputSimulator = inputSimulator ?? throw new ArgumentNullException(nameof(inputSimulator));
        _safetyManager = safetyManager ?? throw new ArgumentNullException(nameof(safetyManager));
    }

    public async Task PlayAsync(MacroScript script, PlaybackSettings settings, CancellationToken externalCt)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(settings);

        if (script.Events.Count == 0)
        {
            return;
        }

        lock (_lock)
        {
            if (_isPlaying) return;
            _isPlaying = true;
            _isPaused = false;
            _currentLoop = 0;
            _internalCts = CancellationTokenSource.CreateLinkedTokenSource(externalCt);
        }

        var ct = _internalCts.Token;

        try
        {
            _timer.BeginPeriod();
            _safetyManager.Reset();
            DiagnosticCounters.ResetPlaybackCounters();
            DiagnosticLogger.Log($"[MacroPlayer] PlayAsync started. TotalEvents={script.Events.Count}, Repeat={settings.RepeatCount}, Speed={settings.SpeedMultiplier}");

            while (!ct.IsCancellationRequested)
            {
                lock (_lock)
                {
                    _currentLoop++;
                }
                LoopIterationChanged?.Invoke(_currentLoop);

                await PlaySingleSequenceAsync(script.Events, settings.SpeedMultiplier, ct).ConfigureAwait(false);

                // 設定回数に達したかチェック
                if (!settings.IsInfiniteLoop && _currentLoop >= settings.RepeatCount)
                {
                    break;
                }

                // ループ間インターバル待機 (一時停止対応)
                if (settings.LoopIntervalMs > 0)
                {
                    await DelayWithPauseAsync(settings.LoopIntervalMs, ct).ConfigureAwait(false);
                }
            }

            PlaybackCompleted?.Invoke();
        }
        catch (OperationCanceledException)
        {
            PlaybackCancelled?.Invoke();
        }
        finally
        {
            // いかなる終了・例外時にも、必ず全押下キー・ボタンを安全に解放しタイマーを解除
            _safetyManager.ReleaseAllHeldInputs();
            _timer.EndPeriod();
            DiagnosticLogger.Log($"[MacroPlayer] Playback finished/terminated. Summary:\n{DiagnosticCounters.GetSummary()}");

            lock (_lock)
            {
                _isPlaying = false;
                _isPaused = false;
                _pauseTcs?.TrySetResult(true);
                _pauseTcs = null;
                _internalCts?.Dispose();
                _internalCts = null;
            }
        }
    }

    private async Task PlaySingleSequenceAsync(IReadOnlyList<MacroEvent> events, double speedMultiplier, CancellationToken ct)
    {
        if (speedMultiplier <= 0) speedMultiplier = 1.0;

        long previousRecordedTime = 0;

        for (int i = 0; i < events.Count; i++)
        {
            ct.ThrowIfCancellationRequested();

            var currentEvent = events[i];
            long currentRecordedTime = currentEvent.TimeOffsetMs;

            // 前回イベントとの間隔を計算し、速度倍率を適用 (一時停止対応待機)
            long deltaRecorded = currentRecordedTime - previousRecordedTime;
            if (deltaRecorded > 0)
            {
                double targetWaitMs = deltaRecorded / speedMultiplier;
                await DelayWithPauseAsync(targetWaitMs, ct).ConfigureAwait(false);
            }
            previousRecordedTime = currentRecordedTime;

            // イベント実行直前にも一時停止チェック
            await WaitIfPausedAsync(ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();

            // イベントを再現
            ExecuteEvent(currentEvent);
            PlaybackProgressChanged?.Invoke(i + 1, events.Count);
        }
    }

    private async Task DelayWithPauseAsync(double targetWaitMs, CancellationToken ct)
    {
        double remainingMs = targetWaitMs;
        while (remainingMs > 0)
        {
            ct.ThrowIfCancellationRequested();
            await WaitIfPausedAsync(ct).ConfigureAwait(false);

            double step = Math.Min(remainingMs, 50.0);
            await HighPrecisionTimer.PreciseDelayAsync(step, ct).ConfigureAwait(false);
            remainingMs -= step;
        }
    }

    private async Task WaitIfPausedAsync(CancellationToken ct)
    {
        while (_isPaused)
        {
            ct.ThrowIfCancellationRequested();
            TaskCompletionSource<bool>? tcs;
            lock (_lock)
            {
                if (!_isPaused) return;
                tcs = _pauseTcs;
            }

            if (tcs != null)
            {
                using var reg = ct.Register(() => tcs.TrySetCanceled());
                try
                {
                    await tcs.Task.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    ct.ThrowIfCancellationRequested();
                }
            }
            else
            {
                await Task.Delay(10, ct).ConfigureAwait(false);
            }
        }
    }

    public void Pause()
    {
        lock (_lock)
        {
            if (!_isPlaying || _isPaused) return;
            _isPaused = true;
            _pauseTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _safetyManager.ReleaseAllHeldInputs();
        }
    }

    public void Resume()
    {
        lock (_lock)
        {
            if (!_isPlaying || !_isPaused) return;
            _isPaused = false;
            _pauseTcs?.TrySetResult(true);
        }
    }

    private void ExecuteEvent(MacroEvent macroEvent)
    {
        _safetyManager.TrackEvent(macroEvent);

        switch (macroEvent.Type)
        {
            case MacroEventType.MouseMove:
                if (macroEvent.Mouse != null)
                {
                    _inputSimulator.SendMouseMove(macroEvent.Mouse.X, macroEvent.Mouse.Y);
                }
                break;

            case MacroEventType.MouseDown:
                if (macroEvent.Mouse != null)
                {
                    _inputSimulator.SendMouseButton(macroEvent.Mouse.Button, isDown: true, macroEvent.Mouse.X, macroEvent.Mouse.Y);
                }
                break;

            case MacroEventType.MouseUp:
                if (macroEvent.Mouse != null)
                {
                    _inputSimulator.SendMouseButton(macroEvent.Mouse.Button, isDown: false, macroEvent.Mouse.X, macroEvent.Mouse.Y);
                }
                break;

            case MacroEventType.MouseWheel:
                if (macroEvent.Mouse != null)
                {
                    _inputSimulator.SendMouseWheel(macroEvent.Mouse.X, macroEvent.Mouse.Y, macroEvent.Mouse.WheelDelta);
                }
                break;

            case MacroEventType.KeyDown:
                if (macroEvent.Keyboard != null)
                {
                    _inputSimulator.SendKeyboard(
                        macroEvent.Keyboard.VirtualKey,
                        macroEvent.Keyboard.ScanCode,
                        macroEvent.Keyboard.IsExtendedKey,
                        isDown: true
                    );
                }
                break;

            case MacroEventType.KeyUp:
                if (macroEvent.Keyboard != null)
                {
                    _inputSimulator.SendKeyboard(
                        macroEvent.Keyboard.VirtualKey,
                        macroEvent.Keyboard.ScanCode,
                        macroEvent.Keyboard.IsExtendedKey,
                        isDown: false
                    );
                }
                break;
        }
    }

    public void Stop()
    {
        lock (_lock)
        {
            _isPaused = false;
            _pauseTcs?.TrySetResult(true);
            if (_isPlaying && _internalCts != null && !_internalCts.IsCancellationRequested)
            {
                _internalCts.Cancel();
            }
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            Stop();
            _safetyManager.ReleaseAllHeldInputs();
            _timer.Dispose();
            _disposed = true;
        }
    }
}
