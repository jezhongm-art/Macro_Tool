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
    private bool _disposed;

    public event Action<int, int>? PlaybackProgressChanged;
    public event Action<int>? LoopIterationChanged;
    public event Action? PlaybackCompleted;
    public event Action? PlaybackCancelled;

    public bool IsPlaying => _isPlaying;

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
            _internalCts = CancellationTokenSource.CreateLinkedTokenSource(externalCt);
        }

        var ct = _internalCts.Token;

        try
        {
            _timer.BeginPeriod();
            _safetyManager.Reset();

            int currentLoop = 0;
            while (!ct.IsCancellationRequested)
            {
                currentLoop++;
                LoopIterationChanged?.Invoke(currentLoop);

                await PlaySingleSequenceAsync(script.Events, settings.SpeedMultiplier, ct).ConfigureAwait(false);

                // 設定回数に達したかチェック
                if (!settings.IsInfiniteLoop && currentLoop >= settings.RepeatCount)
                {
                    break;
                }

                // ループ間インターバル待機
                if (settings.LoopIntervalMs > 0)
                {
                    await HighPrecisionTimer.PreciseDelayAsync(settings.LoopIntervalMs, ct).ConfigureAwait(false);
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

            lock (_lock)
            {
                _isPlaying = false;
                _internalCts?.Dispose();
                _internalCts = null;
            }
        }
    }

    private async Task PlaySingleSequenceAsync(IReadOnlyList<MacroEvent> events, double speedMultiplier, CancellationToken ct)
    {
        if (speedMultiplier <= 0) speedMultiplier = 1.0;

        var stopwatch = Stopwatch.StartNew();
        long previousRecordedTime = 0;

        for (int i = 0; i < events.Count; i++)
        {
            ct.ThrowIfCancellationRequested();

            var currentEvent = events[i];
            long currentRecordedTime = currentEvent.TimeOffsetMs;

            // 前回イベントとの間隔を計算し、速度倍率を適用
            long deltaRecorded = currentRecordedTime - previousRecordedTime;
            if (deltaRecorded > 0)
            {
                double targetWaitMs = deltaRecorded / speedMultiplier;
                await HighPrecisionTimer.PreciseDelayAsync(targetWaitMs, ct).ConfigureAwait(false);
            }
            previousRecordedTime = currentRecordedTime;

            // イベントを再現
            ExecuteEvent(currentEvent);
            PlaybackProgressChanged?.Invoke(i + 1, events.Count);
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
