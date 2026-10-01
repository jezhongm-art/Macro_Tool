using MacroTool.Models;
using MacroTool.Services.Interop;
using MacroTool.Services.Playback;
using MacroTool.Services.Recording;
using MacroTool.Services.Storage;

namespace MacroTool.Services;

public class MacroEngine : IDisposable
{
    private readonly IMacroRecorder _recorder;
    private readonly IMacroPlayer _player;
    private readonly IMacroStorage _storage;
    private readonly MacroSession _session;
    private readonly IEmergencyStopMonitor _emergencyStopMonitor;
    private readonly IWindowFilter _windowFilter;

    private MacroEngineState _state = MacroEngineState.Idle;
    private CancellationTokenSource? _playCts;
    private bool _disposed;

    public event Action<MacroEngineState>? StateChanged;
    public event Action<string>? StatusMessageUpdated;
    public event Action<int, int>? PlaybackProgressChanged;
    public event Action<int>? PlaybackLoopIterationChanged;
    public event Action<int>? EventCountUpdated;

    public MacroEngineState State => _state;
    public MacroSession Session => _session;
    public IWindowFilter WindowFilter => _windowFilter;

    public MacroEngine(
        IMacroRecorder recorder,
        IMacroPlayer player,
        IMacroStorage storage,
        MacroSession session,
        IEmergencyStopMonitor emergencyStopMonitor,
        IWindowFilter windowFilter)
    {
        _recorder = recorder ?? throw new ArgumentNullException(nameof(recorder));
        _player = player ?? throw new ArgumentNullException(nameof(player));
        _storage = storage ?? throw new ArgumentNullException(nameof(storage));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _emergencyStopMonitor = emergencyStopMonitor ?? throw new ArgumentNullException(nameof(emergencyStopMonitor));
        _windowFilter = windowFilter ?? throw new ArgumentNullException(nameof(windowFilter));

        _recorder.EventCountUpdated += count => EventCountUpdated?.Invoke(count);
        _recorder.RecordingCompleted += OnRecordingCompleted;

        _player.PlaybackProgressChanged += (current, total) => PlaybackProgressChanged?.Invoke(current, total);
        _player.LoopIterationChanged += loop => PlaybackLoopIterationChanged?.Invoke(loop);
        _player.PlaybackCompleted += OnPlaybackCompleted;
        _player.PlaybackCancelled += OnPlaybackCancelled;

        _emergencyStopMonitor.EmergencyStopTriggered += OnEmergencyStop;
    }

    public void SetWindowHandle(IntPtr hwnd)
    {
        _windowFilter.SetMainWindowHandle(hwnd);
        _emergencyStopMonitor.AttachWindow(hwnd);
    }

    private void SetState(MacroEngineState newState)
    {
        if (_state != newState)
        {
            _state = newState;
            StateChanged?.Invoke(_state);
        }
    }

    public void StartRecording()
    {
        DiagnosticLogger.Log($"[MacroEngine] StartRecording requested. Current State={_state}");
        if (_state != MacroEngineState.Idle) return;

        SetState(MacroEngineState.Recording);
        StatusMessageUpdated?.Invoke("記録中... (操作を記録しています)");
        _recorder.StartRecording();
        DiagnosticLogger.Log("[MacroEngine] StartRecording finished");
    }

    public void StopRecording()
    {
        DiagnosticLogger.Log($"[MacroEngine] StopRecording requested. Current State={_state}");
        if (_state != MacroEngineState.Recording) return;

        var script = _recorder.StopRecording();
        _session.CurrentScript = script;
        SetState(MacroEngineState.Idle);
        StatusMessageUpdated?.Invoke($"記録停止: {script.Events.Count} 件のイベントを記録しました ({script.Metadata.TotalDurationMs} ms)");
        DiagnosticLogger.Log($"[MacroEngine] StopRecording finished. Events={script.Events.Count}. Summary:\n{DiagnosticCounters.GetSummary()}");
    }

    public async Task StartPlaybackAsync(PlaybackSettings settings)
    {
        if (_state != MacroEngineState.Idle) return;

        var script = _session.CurrentScript;
        if (script == null || script.Events.Count == 0)
        {
            StatusMessageUpdated?.Invoke("再生するマクロデータがありません。");
            return;
        }

        SetState(MacroEngineState.Playing);
        StatusMessageUpdated?.Invoke("再生中... (緊急停止: F12)");

        _emergencyStopMonitor.StartMonitoring();

        _playCts = new CancellationTokenSource();
        try
        {
            await Task.Run(async () =>
            {
                await _player.PlayAsync(script, settings, _playCts.Token).ConfigureAwait(false);
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            StatusMessageUpdated?.Invoke($"再生中にエラーが発生しました: {ex.Message}");
            SetState(MacroEngineState.Idle);
        }
        finally
        {
            _emergencyStopMonitor.StopMonitoring();
            _playCts?.Dispose();
            _playCts = null;
        }
    }

    public void PausePlayback()
    {
        if (_state != MacroEngineState.Playing) return;

        _player.Pause();
        SetState(MacroEngineState.Paused);
        StatusMessageUpdated?.Invoke("一時停止中 (Paused)");
    }

    public void ResumePlayback()
    {
        if (_state != MacroEngineState.Paused) return;

        SetState(MacroEngineState.Playing);
        StatusMessageUpdated?.Invoke("再生中... (緊急停止: F12)");
        _player.Resume();
    }

    public void StopPlayback()
    {
        if (_state != MacroEngineState.Playing && _state != MacroEngineState.Paused) return;

        _player.Stop();
        _playCts?.Cancel();
    }

    private void OnEmergencyStop()
    {
        if (_state == MacroEngineState.Playing || _state == MacroEngineState.Paused)
        {
            StatusMessageUpdated?.Invoke("緊急停止が実行されました (F12)。全入力を強制解放しました。");
            StopPlayback();
        }
    }

    private void OnPlaybackCompleted()
    {
        SetState(MacroEngineState.Idle);
        StatusMessageUpdated?.Invoke("再生が完了しました。");
    }

    private void OnPlaybackCancelled()
    {
        SetState(MacroEngineState.Idle);
        StatusMessageUpdated?.Invoke("再生が中断されました。");
    }

    private void OnRecordingCompleted(MacroScript script)
    {
        _session.CurrentScript = script;
    }

    public async Task SaveAsync(string filePath)
    {
        if (_session.CurrentScript == null) return;
        await _storage.SaveToFileAsync(_session.CurrentScript, filePath).ConfigureAwait(false);
        _session.CurrentFilePath = filePath;
        StatusMessageUpdated?.Invoke($"保存完了: {filePath}");
    }

    public async Task LoadAsync(string filePath)
    {
        var script = await _storage.LoadFromFileAsync(filePath).ConfigureAwait(false);
        _session.CurrentScript = script;
        _session.CurrentFilePath = filePath;
        StatusMessageUpdated?.Invoke($"読込完了: {script.Events.Count} 件のイベント ({filePath})");
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            StopRecording();
            StopPlayback();
            _recorder.Dispose();
            _player.Dispose();
            _emergencyStopMonitor.Dispose();
            _playCts?.Dispose();
            _disposed = true;
        }
    }
}
