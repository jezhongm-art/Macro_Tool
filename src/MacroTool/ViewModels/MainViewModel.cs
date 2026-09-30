using System.Windows;
using Microsoft.Win32;
using MacroTool.Common;
using MacroTool.Models;
using MacroTool.Services;
using MacroTool.Services.Playback;

namespace MacroTool.ViewModels;

public class MainViewModel : ObservableObject, IDisposable
{
    private readonly MacroEngine _engine;

    private string _statusMessage = "準備完了";
    private int _recordedEventCount;
    private int _playbackCurrentEvent;
    private int _playbackTotalEvents;
    private int _repeatCount = 1;
    private int _loopIntervalMs = 500;
    private double _speedMultiplier = 1.0;
    private bool _isInfiniteLoop;
    private string _currentMacroTitle = "未記録 / 未読込";
    private long _totalDurationMs;
    private bool _disposed;

    public MacroEngine Engine => _engine;

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public int RecordedEventCount
    {
        get => _recordedEventCount;
        set => SetProperty(ref _recordedEventCount, value);
    }

    public int PlaybackCurrentEvent
    {
        get => _playbackCurrentEvent;
        set => SetProperty(ref _playbackCurrentEvent, value);
    }

    public int PlaybackTotalEvents
    {
        get => _playbackTotalEvents;
        set => SetProperty(ref _playbackTotalEvents, value);
    }

    public int RepeatCount
    {
        get => _repeatCount;
        set => SetProperty(ref _repeatCount, value);
    }

    public int LoopIntervalMs
    {
        get => _loopIntervalMs;
        set => SetProperty(ref _loopIntervalMs, value);
    }

    public double SpeedMultiplier
    {
        get => _speedMultiplier;
        set => SetProperty(ref _speedMultiplier, value);
    }

    public bool IsInfiniteLoop
    {
        get => _isInfiniteLoop;
        set
        {
            if (SetProperty(ref _isInfiniteLoop, value))
            {
                OnPropertyChanged(nameof(CanEditRepeatCount));
            }
        }
    }

    public bool CanEditRepeatCount => !_isInfiniteLoop;

    public string CurrentMacroTitle
    {
        get => _currentMacroTitle;
        set => SetProperty(ref _currentMacroTitle, value);
    }

    public long TotalDurationMs
    {
        get => _totalDurationMs;
        set => SetProperty(ref _totalDurationMs, value);
    }

    public bool IsIdle => _engine.State == MacroEngineState.Idle;
    public bool IsRecording => _engine.State == MacroEngineState.Recording;
    public bool IsPlaying => _engine.State == MacroEngineState.Playing;
    public bool HasMacro => _engine.Session.HasScript;

    public RelayCommand StartRecordingCommand { get; }
    public RelayCommand StopRecordingCommand { get; }
    public AsyncRelayCommand StartPlaybackCommand { get; }
    public RelayCommand StopPlaybackCommand { get; }
    public AsyncRelayCommand SaveMacroCommand { get; }
    public AsyncRelayCommand LoadMacroCommand { get; }
    public RelayCommand ClearMacroCommand { get; }

    public MainViewModel(MacroEngine engine)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));

        _engine.StateChanged += OnEngineStateChanged;
        _engine.StatusMessageUpdated += msg => StatusMessage = msg;
        _engine.EventCountUpdated += count => RecordedEventCount = count;
        _engine.PlaybackProgressChanged += (curr, total) =>
        {
            PlaybackCurrentEvent = curr;
            PlaybackTotalEvents = total;
        };

        _engine.Session.CurrentScriptChanged += OnCurrentScriptChanged;

        StartRecordingCommand = new RelayCommand(
            () => _engine.StartRecording(),
            () => IsIdle
        );

        StopRecordingCommand = new RelayCommand(
            () => _engine.StopRecording(),
            () => IsRecording
        );

        StartPlaybackCommand = new AsyncRelayCommand(
            async () =>
            {
                var settings = new PlaybackSettings
                {
                    RepeatCount = IsInfiniteLoop ? 0 : Math.Max(1, RepeatCount),
                    LoopIntervalMs = Math.Max(0, LoopIntervalMs),
                    SpeedMultiplier = Math.Max(0.1, SpeedMultiplier)
                };
                await _engine.StartPlaybackAsync(settings);
            },
            () => IsIdle && HasMacro
        );

        StopPlaybackCommand = new RelayCommand(
            () => _engine.StopPlayback(),
            () => IsPlaying
        );

        SaveMacroCommand = new AsyncRelayCommand(
            SaveMacroAsync,
            () => IsIdle && HasMacro
        );

        LoadMacroCommand = new AsyncRelayCommand(
            LoadMacroAsync,
            () => IsIdle
        );

        ClearMacroCommand = new RelayCommand(
            () =>
            {
                _engine.Session.Clear();
                StatusMessage = "マクロをクリアしました";
            },
            () => IsIdle && HasMacro
        );
    }

    private void OnEngineStateChanged(MacroEngineState state)
    {
        OnPropertyChanged(nameof(IsIdle));
        OnPropertyChanged(nameof(IsRecording));
        OnPropertyChanged(nameof(IsPlaying));

        StartRecordingCommand.RaiseCanExecuteChanged();
        StopRecordingCommand.RaiseCanExecuteChanged();
        StartPlaybackCommand.RaiseCanExecuteChanged();
        StopPlaybackCommand.RaiseCanExecuteChanged();
        SaveMacroCommand.RaiseCanExecuteChanged();
        LoadMacroCommand.RaiseCanExecuteChanged();
        ClearMacroCommand.RaiseCanExecuteChanged();
    }

    private void OnCurrentScriptChanged(MacroScript? script)
    {
        if (script != null)
        {
            CurrentMacroTitle = script.Metadata.Title;
            RecordedEventCount = script.Events.Count;
            TotalDurationMs = script.Metadata.TotalDurationMs;
            PlaybackTotalEvents = script.Events.Count;
            PlaybackCurrentEvent = 0;
        }
        else
        {
            CurrentMacroTitle = "未記録 / 未読込";
            RecordedEventCount = 0;
            TotalDurationMs = 0;
            PlaybackTotalEvents = 0;
            PlaybackCurrentEvent = 0;
        }

        OnPropertyChanged(nameof(HasMacro));
        StartPlaybackCommand.RaiseCanExecuteChanged();
        SaveMacroCommand.RaiseCanExecuteChanged();
        ClearMacroCommand.RaiseCanExecuteChanged();
    }

    private async Task SaveMacroAsync()
    {
        var sfd = new SaveFileDialog
        {
            Filter = "Macro Files (*.macro.json)|*.macro.json|JSON Files (*.json)|*.json|All Files (*.*)|*.*",
            DefaultExt = ".macro.json",
            FileName = $"macro_{DateTime.Now:yyyyMMdd_HHmmss}.macro.json"
        };

        if (sfd.ShowDialog() == true)
        {
            try
            {
                await _engine.SaveAsync(sfd.FileName);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"保存に失敗しました: {ex.Message}", "エラー", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private async Task LoadMacroAsync()
    {
        var ofd = new OpenFileDialog
        {
            Filter = "Macro Files (*.macro.json)|*.macro.json|JSON Files (*.json)|*.json|All Files (*.*)|*.*",
            DefaultExt = ".macro.json"
        };

        if (ofd.ShowDialog() == true)
        {
            try
            {
                await _engine.LoadAsync(ofd.FileName);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"読み込みに失敗しました: {ex.Message}", "エラー", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _engine.Dispose();
            _disposed = true;
        }
    }
}
