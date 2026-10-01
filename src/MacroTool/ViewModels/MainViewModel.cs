using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;
using MacroTool.Common;
using MacroTool.Models;
using MacroTool.Services;
using MacroTool.Services.Editing;
using MacroTool.Services.Optimization;
using MacroTool.Services.Playback;

namespace MacroTool.ViewModels;

public class MainViewModel : ObservableObject, IDisposable
{
    private readonly MacroEngine _engine;
    private readonly MacroEditService _editService;
    private readonly MouseThinningService _thinningService;

    private string _statusMessage = "準備完了";
    private int _recordedEventCount;
    private int _playbackCurrentEvent;
    private int _playbackTotalEvents;
    private int _currentLoopIteration;
    private int _repeatCount = 1;
    private int _loopIntervalMs = 500;
    private double _speedMultiplier = 1.0;
    private bool _isInfiniteLoop;
    private string _currentMacroTitle = "未記録 / 未読込";
    private long _totalDurationMs;
    private bool _disposed;

    // イベント一覧 & 選択項目
    private MacroEventItemViewModel? _selectedEvent;
    private long _selectedEventWaitMs;

    // マウス間引き設定
    private int _thinningDistance = 3;
    private bool _protectDrag = true;

    public MacroEngine Engine => _engine;
    public ObservableCollection<MacroEventItemViewModel> MacroEvents { get; } = new();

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
        set
        {
            if (SetProperty(ref _playbackCurrentEvent, value))
            {
                OnPropertyChanged(nameof(EventProgressText));
            }
        }
    }

    public int PlaybackTotalEvents
    {
        get => _playbackTotalEvents;
        set
        {
            if (SetProperty(ref _playbackTotalEvents, value))
            {
                OnPropertyChanged(nameof(EventProgressText));
            }
        }
    }

    public int CurrentLoopIteration
    {
        get => _currentLoopIteration;
        set
        {
            if (SetProperty(ref _currentLoopIteration, value))
            {
                OnPropertyChanged(nameof(LoopProgressText));
            }
        }
    }

    public string LoopProgressText
    {
        get
        {
            if (IsPlaying || IsPaused)
            {
                string target = IsInfiniteLoop ? "∞" : RepeatCount.ToString();
                return $"{CurrentLoopIteration} / {target} 回目";
            }
            return "-";
        }
    }

    public string EventProgressText
    {
        get
        {
            if (PlaybackTotalEvents > 0 && (IsPlaying || IsPaused))
            {
                double pct = (double)PlaybackCurrentEvent / PlaybackTotalEvents * 100.0;
                return $"{PlaybackCurrentEvent} / {PlaybackTotalEvents} ({pct:F0}%)";
            }
            return "-";
        }
    }

    public int RepeatCount
    {
        get => _repeatCount;
        set
        {
            if (SetProperty(ref _repeatCount, value))
            {
                OnPropertyChanged(nameof(LoopProgressText));
            }
        }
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
                OnPropertyChanged(nameof(LoopProgressText));
            }
        }
    }

    public bool CanEditRepeatCount => !_isInfiniteLoop;

    public string CurrentMacroTitle
    {
        get => _currentMacroTitle;
        set
        {
            if (SetProperty(ref _currentMacroTitle, value))
            {
                if (_engine.Session.CurrentScript != null)
                {
                    _engine.Session.CurrentScript.Metadata.Title = value;
                }
            }
        }
    }

    public long TotalDurationMs
    {
        get => _totalDurationMs;
        set => SetProperty(ref _totalDurationMs, value);
    }

    public MacroEventItemViewModel? SelectedEvent
    {
        get => _selectedEvent;
        set
        {
            if (SetProperty(ref _selectedEvent, value))
            {
                OnPropertyChanged(nameof(HasSelectedEvent));
                if (_selectedEvent != null)
                {
                    SelectedEventWaitMs = _selectedEvent.WaitMs;
                }
                DeleteSelectedEventCommand.RaiseCanExecuteChanged();
                UpdateSelectedEventWaitMsCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasSelectedEvent => _selectedEvent != null;

    public long SelectedEventWaitMs
    {
        get => _selectedEventWaitMs;
        set => SetProperty(ref _selectedEventWaitMs, value);
    }

    public int ThinningDistance
    {
        get => _thinningDistance;
        set => SetProperty(ref _thinningDistance, value);
    }

    public bool ProtectDrag
    {
        get => _protectDrag;
        set => SetProperty(ref _protectDrag, value);
    }

    public MacroEngineState CurrentState => _engine.State;
    public bool IsIdle => _engine.State == MacroEngineState.Idle;
    public bool IsRecording => _engine.State == MacroEngineState.Recording;
    public bool IsPlaying => _engine.State == MacroEngineState.Playing;
    public bool IsPaused => _engine.State == MacroEngineState.Paused;
    public bool HasMacro => _engine.Session.HasScript;

    public RelayCommand StartRecordingCommand { get; }
    public RelayCommand StopRecordingCommand { get; }
    public AsyncRelayCommand StartPlaybackCommand { get; }
    public RelayCommand PausePlaybackCommand { get; }
    public RelayCommand ResumePlaybackCommand { get; }
    public RelayCommand StopPlaybackCommand { get; }
    public RelayCommand DeleteSelectedEventCommand { get; }
    public RelayCommand UpdateSelectedEventWaitMsCommand { get; }
    public RelayCommand ThinMouseMovesCommand { get; }
    public AsyncRelayCommand SaveMacroCommand { get; }
    public AsyncRelayCommand LoadMacroCommand { get; }
    public RelayCommand ClearMacroCommand { get; }

    public MainViewModel(MacroEngine engine, MacroEditService? editService = null, MouseThinningService? thinningService = null)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _editService = editService ?? new MacroEditService();
        _thinningService = thinningService ?? new MouseThinningService();

        _engine.StateChanged += OnEngineStateChanged;
        _engine.StatusMessageUpdated += msg => StatusMessage = msg;
        _engine.EventCountUpdated += count => RecordedEventCount = count;
        _engine.PlaybackProgressChanged += (curr, total) =>
        {
            PlaybackCurrentEvent = curr;
            PlaybackTotalEvents = total;
        };
        _engine.PlaybackLoopIterationChanged += loop =>
        {
            CurrentLoopIteration = loop;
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
                CurrentLoopIteration = 1;
                await _engine.StartPlaybackAsync(settings);
            },
            () => IsIdle && HasMacro
        );

        PausePlaybackCommand = new RelayCommand(
            () => _engine.PausePlayback(),
            () => IsPlaying
        );

        ResumePlaybackCommand = new RelayCommand(
            () => _engine.ResumePlayback(),
            () => IsPaused
        );

        StopPlaybackCommand = new RelayCommand(
            () => _engine.StopPlayback(),
            () => IsPlaying || IsPaused
        );

        DeleteSelectedEventCommand = new RelayCommand(
            DeleteSelectedEvent,
            () => IsIdle && HasMacro && SelectedEvent != null
        );

        UpdateSelectedEventWaitMsCommand = new RelayCommand(
            UpdateSelectedEventWaitMs,
            () => IsIdle && HasMacro && SelectedEvent != null && SelectedEventWaitMs >= 0
        );

        ThinMouseMovesCommand = new RelayCommand(
            ThinMouseMoves,
            () => IsIdle && HasMacro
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
        OnPropertyChanged(nameof(CurrentState));
        OnPropertyChanged(nameof(IsIdle));
        OnPropertyChanged(nameof(IsRecording));
        OnPropertyChanged(nameof(IsPlaying));
        OnPropertyChanged(nameof(IsPaused));
        OnPropertyChanged(nameof(LoopProgressText));
        OnPropertyChanged(nameof(EventProgressText));

        StartRecordingCommand.RaiseCanExecuteChanged();
        StopRecordingCommand.RaiseCanExecuteChanged();
        StartPlaybackCommand.RaiseCanExecuteChanged();
        PausePlaybackCommand.RaiseCanExecuteChanged();
        ResumePlaybackCommand.RaiseCanExecuteChanged();
        StopPlaybackCommand.RaiseCanExecuteChanged();
        DeleteSelectedEventCommand.RaiseCanExecuteChanged();
        UpdateSelectedEventWaitMsCommand.RaiseCanExecuteChanged();
        ThinMouseMovesCommand.RaiseCanExecuteChanged();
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
            CurrentLoopIteration = 0;
        }
        else
        {
            CurrentMacroTitle = "未記録 / 未読込";
            RecordedEventCount = 0;
            TotalDurationMs = 0;
            PlaybackTotalEvents = 0;
            PlaybackCurrentEvent = 0;
            CurrentLoopIteration = 0;
        }

        RefreshEventList();

        OnPropertyChanged(nameof(HasMacro));
        OnPropertyChanged(nameof(LoopProgressText));
        OnPropertyChanged(nameof(EventProgressText));

        StartPlaybackCommand.RaiseCanExecuteChanged();
        SaveMacroCommand.RaiseCanExecuteChanged();
        ClearMacroCommand.RaiseCanExecuteChanged();
        ThinMouseMovesCommand.RaiseCanExecuteChanged();
        DeleteSelectedEventCommand.RaiseCanExecuteChanged();
        UpdateSelectedEventWaitMsCommand.RaiseCanExecuteChanged();
    }

    public void RefreshEventList()
    {
        MacroEvents.Clear();
        var script = _engine.Session.CurrentScript;
        if (script == null || script.Events.Count == 0)
        {
            SelectedEvent = null;
            return;
        }

        long previousTime = 0;
        for (int i = 0; i < script.Events.Count; i++)
        {
            var ev = script.Events[i];
            long waitMs = (i == 0) ? ev.TimeOffsetMs : Math.Max(0, ev.TimeOffsetMs - previousTime);
            MacroEvents.Add(new MacroEventItemViewModel(ev, i + 1, waitMs));
            previousTime = ev.TimeOffsetMs;
        }

        RecordedEventCount = script.Events.Count;
        TotalDurationMs = script.Metadata.TotalDurationMs;
    }

    private void DeleteSelectedEvent()
    {
        var script = _engine.Session.CurrentScript;
        if (script == null || SelectedEvent == null) return;

        int index = SelectedEvent.Index - 1;
        if (_editService.DeleteEvent(script, index, adjustSubsequentTimes: true))
        {
            RefreshEventList();
            StatusMessage = $"イベント #{index + 1} を削除しました。後続待機時間を整合調整しました。";
        }
    }

    private void UpdateSelectedEventWaitMs()
    {
        var script = _engine.Session.CurrentScript;
        if (script == null || SelectedEvent == null) return;

        int index = SelectedEvent.Index - 1;
        long newWait = Math.Max(0, SelectedEventWaitMs);

        if (_editService.UpdateEventWaitMs(script, index, newWait))
        {
            RefreshEventList();
            StatusMessage = $"イベント #{index + 1} の待機時間を {newWait} ms に変更しました。";
        }
    }

    private void ThinMouseMoves()
    {
        var script = _engine.Session.CurrentScript;
        if (script == null || script.Events.Count == 0) return;

        var settings = new MouseThinningSettings
        {
            DistanceThreshold = Math.Max(0, ThinningDistance),
            ProtectDrag = ProtectDrag
        };

        int removed = _thinningService.ThinMouseMoves(script, settings);
        if (removed > 0)
        {
            _editService.RecalculateMetadata(script);
            RefreshEventList();
            StatusMessage = $"間引き完了: {removed} 件の微小マウス移動を削除しました (残り {script.Events.Count} 件)。";
        }
        else
        {
            StatusMessage = "間引き対象となる微小マウス移動は見つかりませんでした。";
        }
    }

    private async Task SaveMacroAsync()
    {
        var script = _engine.Session.CurrentScript;
        if (script == null) return;

        var sfd = new SaveFileDialog
        {
            Filter = "Macro Files (*.macro.json)|*.macro.json|JSON Files (*.json)|*.json|All Files (*.*)|*.*",
            DefaultExt = ".macro.json",
            FileName = $"{SanitizeFileName(CurrentMacroTitle)}.macro.json"
        };

        if (sfd.ShowDialog() == true)
        {
            try
            {
                await _engine.SaveAsync(sfd.FileName);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"保存に失敗しました:\n{ex.Message}", "保存エラー", MessageBoxButton.OK, MessageBoxImage.Error);
                StatusMessage = $"保存エラー: {ex.Message}";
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
                var script = _engine.Session.CurrentScript;
                if (script != null)
                {
                    StatusMessage = $"読込完了: 「{script.Metadata.Title}」 ({script.Events.Count} 件, {script.Metadata.TotalDurationMs} ms)";
                }
            }
            catch (JsonException jEx)
            {
                MessageBox.Show($"JSONフォーマットが不正です:\n{jEx.Message}", "ファイル読込エラー", MessageBoxButton.OK, MessageBoxImage.Error);
                StatusMessage = "読込失敗: 不正なJSON形式です。";
            }
            catch (NotSupportedException nsEx)
            {
                MessageBox.Show($"対応していないスキーマバージョンです:\n{nsEx.Message}", "バージョン不適合", MessageBoxButton.OK, MessageBoxImage.Warning);
                StatusMessage = "読込失敗: 未対応のスキーマバージョンです。";
            }
            catch (InvalidDataException idEx)
            {
                MessageBox.Show($"マクロデータの構造に問題があります:\n{idEx.Message}", "データ不正", MessageBoxButton.OK, MessageBoxImage.Error);
                StatusMessage = "読込失敗: マクロデータが不正です。";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"読み込み中に予期せぬエラーが発生しました:\n{ex.Message}", "読込エラー", MessageBoxButton.OK, MessageBoxImage.Error);
                StatusMessage = $"読込失敗: {ex.Message}";
            }
        }
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        string clean = string.Concat(name.Select(c => invalid.Contains(c) ? '_' : c)).Trim();
        return string.IsNullOrWhiteSpace(clean) ? "macro" : clean;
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
