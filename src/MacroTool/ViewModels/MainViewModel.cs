using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using MacroTool.Common;
using MacroTool.Models;
using MacroTool.Services;
using MacroTool.Services.Editing;
using MacroTool.Services.Interop;
using MacroTool.Services.Optimization;
using MacroTool.Services.Playback;
using MouseButton = MacroTool.Models.MouseButton;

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
    private readonly System.Windows.Threading.DispatcherTimer _diagTimer;

    public string DiagnosticStatusText =>
        $"Hook: {(IsRecording ? "ACTIVE" : "IDLE")} | Mouse: {DiagnosticCounters.MouseHookCallbackCount} | Kbd: {DiagnosticCounters.KeyboardHookCallbackCount} | Passed: {DiagnosticCounters.MouseFilterPassedCount + DiagnosticCounters.KeyboardFilterPassedCount} | Rejected: {DiagnosticCounters.MouseFilterRejectedCount + DiagnosticCounters.KeyboardFilterRejectedCount} | Recorded: {DiagnosticCounters.RecordedEventsCount}";

    public bool BypassFilter
    {
        get => _engine.WindowFilter.BypassFilter;
        set
        {
            if (_engine.WindowFilter.BypassFilter != value)
            {
                _engine.WindowFilter.BypassFilter = value;
                OnPropertyChanged(nameof(BypassFilter));
                DiagnosticLogger.Log($"[MainViewModel] BypassFilter changed to: {value}");
            }
        }
    }

    // イベント一覧 & 選択項目
    private MacroEventItemViewModel? _selectedEvent;
    private long _selectedEventWaitMs;

    // ショートカット設定用フィールド
    private bool _isHotkeySettingsOpen;
    private Services.Hotkeys.HotkeyActionType? _editingHotkeyAction;
    private bool _isEditingCurrentMacroHotkey;
    private Services.Hotkeys.HotkeyDefinition? _editingHotkeyValue;
    private string _editingHotkeyTitle = string.Empty;
    private string _hotkeyErrorMessage = string.Empty;
    private bool _isCapturingKey;

    // イベント編集・追加用フィールド
    private MacroEventType _editEventType = MacroEventType.MouseMove;
    private string _editWaitMsText = "100";
    private string _editXText = "0";
    private string _editYText = "0";
    private MouseButton _editMouseButton = MouseButton.Left;
    private string _editWheelDeltaText = "120";
    private KeyOptionItem? _editSelectedKey;
    private string _editKeyInputText = "A";
    private string _editErrorMessage = string.Empty;
    private string _editingTargetHeader = "イベント未選択";

    // マウス間引き設定
    private int _thinningDistance = 3;
    private bool _protectDrag = true;

    public MacroEngine Engine => _engine;
    public Services.Hotkeys.IGlobalHotkeyManager? HotkeyManager => _engine.HotkeyManager;
    public ObservableCollection<MacroEventItemViewModel> MacroEvents { get; } = new();

    public IReadOnlyList<KeyOptionItem> AvailableKeys => KeyboardHelper.SupportedKeys;
    public IReadOnlyList<MacroEventType> AvailableEventTypes { get; } =
    [
        MacroEventType.MouseMove,
        MacroEventType.MouseDown,
        MacroEventType.MouseUp,
        MacroEventType.MouseWheel,
        MacroEventType.KeyDown,
        MacroEventType.KeyUp
    ];
    public IReadOnlyList<MouseButton> AvailableMouseButtons { get; } =
    [
        MouseButton.Left,
        MouseButton.Right,
        MouseButton.Middle,
        MouseButton.XButton1,
        MouseButton.XButton2
    ];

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
                OnPropertyChanged(nameof(CanMoveUp));
                OnPropertyChanged(nameof(CanMoveDown));

                if (_selectedEvent != null)
                {
                    SelectedEventWaitMs = _selectedEvent.WaitMs;
                }

                LoadSelectedEventToEditor(_selectedEvent);

                DeleteSelectedEventCommand.RaiseCanExecuteChanged();
                UpdateSelectedEventWaitMsCommand.RaiseCanExecuteChanged();
                MoveSelectedEventUpCommand.RaiseCanExecuteChanged();
                MoveSelectedEventDownCommand.RaiseCanExecuteChanged();
                ApplyEventEditCommand.RaiseCanExecuteChanged();
                InsertNewEventCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasSelectedEvent => _selectedEvent != null;
    public bool CanMoveUp => IsIdle && HasMacro && SelectedEvent != null && SelectedEvent.Index > 1;
    public bool CanMoveDown => IsIdle && HasMacro && SelectedEvent != null && SelectedEvent.Index < MacroEvents.Count;

    public long SelectedEventWaitMs
    {
        get => _selectedEventWaitMs;
        set => SetProperty(ref _selectedEventWaitMs, value);
    }

    // 編集パネル用プロパティ
    public string EditingTargetHeader
    {
        get => _editingTargetHeader;
        set => SetProperty(ref _editingTargetHeader, value);
    }

    public MacroEventType EditEventType
    {
        get => _editEventType;
        set
        {
            if (SetProperty(ref _editEventType, value))
            {
                OnPropertyChanged(nameof(IsMouseEditVisible));
                OnPropertyChanged(nameof(IsButtonEditVisible));
                OnPropertyChanged(nameof(IsWheelEditVisible));
                OnPropertyChanged(nameof(IsKeyboardEditVisible));
                ValidateEditorInputs(out _, out _, out _, out _, out _);
                ApplyEventEditCommand.RaiseCanExecuteChanged();
                InsertNewEventCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string EditWaitMsText
    {
        get => _editWaitMsText;
        set
        {
            if (SetProperty(ref _editWaitMsText, value))
            {
                ValidateEditorInputs(out _, out _, out _, out _, out _);
                ApplyEventEditCommand.RaiseCanExecuteChanged();
                InsertNewEventCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string EditXText
    {
        get => _editXText;
        set
        {
            if (SetProperty(ref _editXText, value))
            {
                ValidateEditorInputs(out _, out _, out _, out _, out _);
                ApplyEventEditCommand.RaiseCanExecuteChanged();
                InsertNewEventCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string EditYText
    {
        get => _editYText;
        set
        {
            if (SetProperty(ref _editYText, value))
            {
                ValidateEditorInputs(out _, out _, out _, out _, out _);
                ApplyEventEditCommand.RaiseCanExecuteChanged();
                InsertNewEventCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public MouseButton EditMouseButton
    {
        get => _editMouseButton;
        set => SetProperty(ref _editMouseButton, value);
    }

    public string EditWheelDeltaText
    {
        get => _editWheelDeltaText;
        set
        {
            if (SetProperty(ref _editWheelDeltaText, value))
            {
                ValidateEditorInputs(out _, out _, out _, out _, out _);
                ApplyEventEditCommand.RaiseCanExecuteChanged();
                InsertNewEventCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public KeyOptionItem? EditSelectedKey
    {
        get => _editSelectedKey;
        set
        {
            if (SetProperty(ref _editSelectedKey, value))
            {
                if (value != null)
                {
                    _editKeyInputText = value.KeyName;
                    OnPropertyChanged(nameof(EditKeyInputText));
                }
                ValidateEditorInputs(out _, out _, out _, out _, out _);
                ApplyEventEditCommand.RaiseCanExecuteChanged();
                InsertNewEventCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string EditKeyInputText
    {
        get => _editKeyInputText;
        set
        {
            if (SetProperty(ref _editKeyInputText, value))
            {
                // 対応するKeyOptionItemがあれば同期
                var matched = AvailableKeys.FirstOrDefault(k => string.Equals(k.KeyName, value, StringComparison.OrdinalIgnoreCase));
                if (matched != null && _editSelectedKey != matched)
                {
                    _editSelectedKey = matched;
                    OnPropertyChanged(nameof(EditSelectedKey));
                }
                ValidateEditorInputs(out _, out _, out _, out _, out _);
                ApplyEventEditCommand.RaiseCanExecuteChanged();
                InsertNewEventCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string EditErrorMessage
    {
        get => _editErrorMessage;
        set
        {
            if (SetProperty(ref _editErrorMessage, value))
            {
                OnPropertyChanged(nameof(HasEditError));
            }
        }
    }

    public bool HasEditError => !string.IsNullOrEmpty(_editErrorMessage);

    public bool IsMouseEditVisible =>
        EditEventType is MacroEventType.MouseMove or MacroEventType.MouseDown or MacroEventType.MouseUp or MacroEventType.MouseWheel;

    public bool IsButtonEditVisible =>
        EditEventType is MacroEventType.MouseDown or MacroEventType.MouseUp;

    public bool IsWheelEditVisible =>
        EditEventType is MacroEventType.MouseWheel;

    public bool IsKeyboardEditVisible =>
        EditEventType is MacroEventType.KeyDown or MacroEventType.KeyUp;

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
    public RelayCommand MoveSelectedEventUpCommand { get; }
    public RelayCommand MoveSelectedEventDownCommand { get; }
    public RelayCommand ApplyEventEditCommand { get; }
    public RelayCommand InsertNewEventCommand { get; }
    public RelayCommand ResetEditFieldsCommand { get; }
    public RelayCommand ThinMouseMovesCommand { get; }
    public AsyncRelayCommand SaveMacroCommand { get; }
    public AsyncRelayCommand LoadMacroCommand { get; }
    public RelayCommand ClearMacroCommand { get; }

    // ショートカット設定関連プロパティ
    public bool IsHotkeySettingsOpen
    {
        get => _isHotkeySettingsOpen;
        set => SetProperty(ref _isHotkeySettingsOpen, value);
    }

    public string StartRecordingHotkeyText => HotkeyManager?.Settings.StartRecording.DisplayString ?? "Ctrl + Alt + R";
    public string StopRecordingHotkeyText => HotkeyManager?.Settings.StopRecording.DisplayString ?? "Ctrl + Alt + S";
    public string StartPlaybackHotkeyText => HotkeyManager?.Settings.StartPlayback.DisplayString ?? "Ctrl + Alt + P";
    public string PauseResumeHotkeyText => HotkeyManager?.Settings.PauseResumePlayback.DisplayString ?? "Ctrl + Alt + Space";
    public string EmergencyStopHotkeyText => HotkeyManager?.Settings.EmergencyStop.DisplayString ?? "F12";

    public string CurrentMacroHotkeyText =>
        _engine.Session.CurrentScript?.Metadata.Shortcut?.DisplayString ?? "未設定";

    public bool IsEditingHotkey => _editingHotkeyAction.HasValue || _isEditingCurrentMacroHotkey;

    public string EditingHotkeyTitle
    {
        get => _editingHotkeyTitle;
        set => SetProperty(ref _editingHotkeyTitle, value);
    }

    public string EditingHotkeyValueText =>
        _editingHotkeyValue?.DisplayString ?? (_isCapturingKey ? "キーを押してください..." : "未設定");

    public string HotkeyErrorMessage
    {
        get => _hotkeyErrorMessage;
        set
        {
            if (SetProperty(ref _hotkeyErrorMessage, value))
            {
                OnPropertyChanged(nameof(HasHotkeyError));
            }
        }
    }

    public bool HasHotkeyError => !string.IsNullOrEmpty(_hotkeyErrorMessage);

    public bool IsCapturingKey
    {
        get => _isCapturingKey;
        set
        {
            if (SetProperty(ref _isCapturingKey, value))
            {
                OnPropertyChanged(nameof(EditingHotkeyValueText));
            }
        }
    }

    // ショートカット設定用コマンド
    public RelayCommand ToggleHotkeySettingsCommand { get; }
    public RelayCommand<string> StartEditHotkeyCommand { get; }
    public RelayCommand ApplyHotkeyEditCommand { get; }
    public RelayCommand CancelHotkeyEditCommand { get; }
    public RelayCommand ClearCurrentMacroHotkeyCommand { get; }
    public RelayCommand ResetDefaultHotkeysCommand { get; }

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
            () =>
            {
                DiagnosticLogger.Log("[MainViewModel] StartRecordingCommand executed");
                _engine.StartRecording();
            },
            () => IsIdle
        );

        StopRecordingCommand = new RelayCommand(
            () =>
            {
                DiagnosticLogger.Log("[MainViewModel] StopRecordingCommand executed");
                _engine.StopRecording();
            },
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

        MoveSelectedEventUpCommand = new RelayCommand(
            MoveSelectedEventUp,
            () => CanMoveUp
        );

        MoveSelectedEventDownCommand = new RelayCommand(
            MoveSelectedEventDown,
            () => CanMoveDown
        );

        ApplyEventEditCommand = new RelayCommand(
            ApplyEventEdit,
            () => IsIdle && HasMacro && SelectedEvent != null && !HasEditError
        );

        InsertNewEventCommand = new RelayCommand(
            InsertNewEvent,
            () => IsIdle && HasMacro && !HasEditError
        );

        ResetEditFieldsCommand = new RelayCommand(
            ResetEditFields,
            () => IsIdle && HasMacro && SelectedEvent != null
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

        // ショートカット設定コマンド初期化
        ToggleHotkeySettingsCommand = new RelayCommand(
            () =>
            {
                IsHotkeySettingsOpen = !IsHotkeySettingsOpen;
                if (!IsHotkeySettingsOpen)
                {
                    CancelHotkeyEdit();
                }
            }
        );

        StartEditHotkeyCommand = new RelayCommand<string>(
            target => StartEditHotkey(target)
        );

        ApplyHotkeyEditCommand = new RelayCommand(
            ApplyHotkeyEdit,
            () => IsEditingHotkey && _editingHotkeyValue != null && !_editingHotkeyValue.IsEmpty
        );

        CancelHotkeyEditCommand = new RelayCommand(
            CancelHotkeyEdit
        );

        ClearCurrentMacroHotkeyCommand = new RelayCommand(
            ClearCurrentMacroHotkey,
            () => HasMacro
        );

        ResetDefaultHotkeysCommand = new RelayCommand(
            ResetDefaultHotkeys
        );

        // 初期状態でキー「A」を選択
        _editSelectedKey = AvailableKeys.FirstOrDefault(k => k.KeyName == "A");

        _diagTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(100)
        };
        _diagTimer.Tick += (s, e) => OnPropertyChanged(nameof(DiagnosticStatusText));
    }

    public void StartEditHotkey(string? target)
    {
        if (string.IsNullOrEmpty(target)) return;

        CancelHotkeyEdit();

        if (string.Equals(target, "CurrentMacro", StringComparison.OrdinalIgnoreCase))
        {
            _isEditingCurrentMacroHotkey = true;
            EditingHotkeyTitle = $"マクロ「{CurrentMacroTitle}」のショートカット";
            _editingHotkeyValue = _engine.Session.CurrentScript?.Metadata.Shortcut?.Clone();
        }
        else if (Enum.TryParse<Services.Hotkeys.HotkeyActionType>(target, true, out var action))
        {
            _editingHotkeyAction = action;
            EditingHotkeyTitle = action switch
            {
                Services.Hotkeys.HotkeyActionType.StartRecording => "記録開始",
                Services.Hotkeys.HotkeyActionType.StopRecording => "記録停止",
                Services.Hotkeys.HotkeyActionType.StartPlayback => "再生開始",
                Services.Hotkeys.HotkeyActionType.PauseResumePlayback => "一時停止 / 再開",
                Services.Hotkeys.HotkeyActionType.EmergencyStop => "緊急停止 (F12)",
                _ => target
            };

            if (HotkeyManager != null)
            {
                _editingHotkeyValue = action switch
                {
                    Services.Hotkeys.HotkeyActionType.StartRecording => HotkeyManager.Settings.StartRecording.Clone(),
                    Services.Hotkeys.HotkeyActionType.StopRecording => HotkeyManager.Settings.StopRecording.Clone(),
                    Services.Hotkeys.HotkeyActionType.StartPlayback => HotkeyManager.Settings.StartPlayback.Clone(),
                    Services.Hotkeys.HotkeyActionType.PauseResumePlayback => HotkeyManager.Settings.PauseResumePlayback.Clone(),
                    Services.Hotkeys.HotkeyActionType.EmergencyStop => HotkeyManager.Settings.EmergencyStop.Clone(),
                    _ => null
                };
            }
        }

        IsCapturingKey = true;
        HotkeyErrorMessage = string.Empty;
        OnPropertyChanged(nameof(IsEditingHotkey));
        OnPropertyChanged(nameof(EditingHotkeyTitle));
        OnPropertyChanged(nameof(EditingHotkeyValueText));
        ApplyHotkeyEditCommand.RaiseCanExecuteChanged();
    }

    public void CaptureKey(Key key, ModifierKeys modifiers)
    {
        if (!IsCapturingKey) return;

        // 単体の修飾キーのみ押下時はメインキーを待機
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System)
        {
            return;
        }

        Services.Hotkeys.HotkeyModifiers mods = Services.Hotkeys.HotkeyModifiers.None;
        if ((modifiers & ModifierKeys.Control) != 0) mods |= Services.Hotkeys.HotkeyModifiers.Control;
        if ((modifiers & ModifierKeys.Alt) != 0) mods |= Services.Hotkeys.HotkeyModifiers.Alt;
        if ((modifiers & ModifierKeys.Shift) != 0) mods |= Services.Hotkeys.HotkeyModifiers.Shift;
        if ((modifiers & ModifierKeys.Windows) != 0) mods |= Services.Hotkeys.HotkeyModifiers.Win;

        int vk = KeyInterop.VirtualKeyFromKey(key);
        string keyName = key.ToString();

        _editingHotkeyValue = new Services.Hotkeys.HotkeyDefinition(mods, vk, keyName);
        IsCapturingKey = false;
        HotkeyErrorMessage = string.Empty;

        // 競合チェック
        if (HotkeyManager != null)
        {
            if (_isEditingCurrentMacroHotkey)
            {
                string path = _engine.Session.CurrentFilePath ?? "current";
                if (HotkeyManager.CheckConflict(_editingHotkeyValue, Services.Hotkeys.HotkeyActionType.PlaySpecificMacro, path, out string conflict))
                {
                    HotkeyErrorMessage = $"このショートカットは既に使用されています ({conflict})。";
                }
            }
            else if (_editingHotkeyAction.HasValue)
            {
                if (HotkeyManager.CheckConflict(_editingHotkeyValue, _editingHotkeyAction.Value, null, out string conflict))
                {
                    HotkeyErrorMessage = $"このショートカットは既に使用されています ({conflict})。";
                }
            }
        }

        OnPropertyChanged(nameof(EditingHotkeyValueText));
        ApplyHotkeyEditCommand.RaiseCanExecuteChanged();
    }

    public void ApplyHotkeyEdit()
    {
        if (_editingHotkeyValue == null || HotkeyManager == null) return;

        if (_isEditingCurrentMacroHotkey)
        {
            var script = _engine.Session.CurrentScript;
            string macroPath = _engine.Session.CurrentFilePath ?? script?.Metadata.Title ?? "current";

            if (HotkeyManager.CheckConflict(_editingHotkeyValue, Services.Hotkeys.HotkeyActionType.PlaySpecificMacro, macroPath, out string conflict))
            {
                HotkeyErrorMessage = $"このショートカットは既に使用されています ({conflict})。";
                return;
            }

            if (script != null)
            {
                script.Metadata.Shortcut = _editingHotkeyValue.Clone();
            }

            if (!string.IsNullOrEmpty(_engine.Session.CurrentFilePath))
            {
                HotkeyManager.UpdateMacroHotkey(_engine.Session.CurrentFilePath, _editingHotkeyValue, out string err);
                if (!string.IsNullOrEmpty(err))
                {
                    HotkeyErrorMessage = err;
                    return;
                }
            }

            StatusMessage = $"マクロショートカットを設定しました: {_editingHotkeyValue.DisplayString}";
        }
        else if (_editingHotkeyAction.HasValue)
        {
            var action = _editingHotkeyAction.Value;
            if (!HotkeyManager.UpdateGlobalHotkey(action, _editingHotkeyValue, out string err))
            {
                HotkeyErrorMessage = err;
                return;
            }

            StatusMessage = $"{EditingHotkeyTitle} のショートカットを設定しました: {_editingHotkeyValue.DisplayString}";
        }

        CancelHotkeyEdit();
        RefreshHotkeyDisplay();
    }

    public void CancelHotkeyEdit()
    {
        _editingHotkeyAction = null;
        _isEditingCurrentMacroHotkey = false;
        _editingHotkeyValue = null;
        _isCapturingKey = false;
        HotkeyErrorMessage = string.Empty;

        OnPropertyChanged(nameof(IsEditingHotkey));
        OnPropertyChanged(nameof(IsCapturingKey));
        OnPropertyChanged(nameof(EditingHotkeyValueText));
        OnPropertyChanged(nameof(HotkeyErrorMessage));
        OnPropertyChanged(nameof(HasHotkeyError));
        ApplyHotkeyEditCommand.RaiseCanExecuteChanged();
    }

    public void ClearCurrentMacroHotkey()
    {
        var script = _engine.Session.CurrentScript;
        if (script != null)
        {
            script.Metadata.Shortcut = null;
            if (!string.IsNullOrEmpty(_engine.Session.CurrentFilePath))
            {
                HotkeyManager?.UpdateMacroHotkey(_engine.Session.CurrentFilePath, null, out _);
            }
            StatusMessage = "マクロショートカットを解除しました";
            RefreshHotkeyDisplay();
        }
    }

    public void ResetDefaultHotkeys()
    {
        if (HotkeyManager == null) return;
        HotkeyManager.UpdateGlobalHotkey(Services.Hotkeys.HotkeyActionType.StartRecording, new Services.Hotkeys.HotkeyDefinition(Services.Hotkeys.HotkeyModifiers.Control | Services.Hotkeys.HotkeyModifiers.Alt, 0x52, "R"), out _);
        HotkeyManager.UpdateGlobalHotkey(Services.Hotkeys.HotkeyActionType.StopRecording, new Services.Hotkeys.HotkeyDefinition(Services.Hotkeys.HotkeyModifiers.Control | Services.Hotkeys.HotkeyModifiers.Alt, 0x53, "S"), out _);
        HotkeyManager.UpdateGlobalHotkey(Services.Hotkeys.HotkeyActionType.StartPlayback, new Services.Hotkeys.HotkeyDefinition(Services.Hotkeys.HotkeyModifiers.Control | Services.Hotkeys.HotkeyModifiers.Alt, 0x50, "P"), out _);
        HotkeyManager.UpdateGlobalHotkey(Services.Hotkeys.HotkeyActionType.PauseResumePlayback, new Services.Hotkeys.HotkeyDefinition(Services.Hotkeys.HotkeyModifiers.Control | Services.Hotkeys.HotkeyModifiers.Alt, 0x20, "Space"), out _);
        HotkeyManager.UpdateGlobalHotkey(Services.Hotkeys.HotkeyActionType.EmergencyStop, new Services.Hotkeys.HotkeyDefinition(Services.Hotkeys.HotkeyModifiers.None, 0x7B, "F12"), out _);

        RefreshHotkeyDisplay();
        StatusMessage = "ショートカットを初期設定にリセットしました";
    }

    public void RefreshHotkeyDisplay()
    {
        OnPropertyChanged(nameof(StartRecordingHotkeyText));
        OnPropertyChanged(nameof(StopRecordingHotkeyText));
        OnPropertyChanged(nameof(StartPlaybackHotkeyText));
        OnPropertyChanged(nameof(PauseResumeHotkeyText));
        OnPropertyChanged(nameof(EmergencyStopHotkeyText));
        OnPropertyChanged(nameof(CurrentMacroHotkeyText));
        OnPropertyChanged(nameof(EditingHotkeyValueText));
        OnPropertyChanged(nameof(IsEditingHotkey));
    }

    private void OnEngineStateChanged(MacroEngineState state)
    {
        if (state == MacroEngineState.Recording)
        {
            _diagTimer.Start();
        }
        else
        {
            _diagTimer.Stop();
            OnPropertyChanged(nameof(DiagnosticStatusText));
        }

        OnPropertyChanged(nameof(DiagnosticStatusText));
        OnPropertyChanged(nameof(CurrentState));
        OnPropertyChanged(nameof(IsIdle));
        OnPropertyChanged(nameof(IsRecording));
        OnPropertyChanged(nameof(IsPlaying));
        OnPropertyChanged(nameof(IsPaused));
        OnPropertyChanged(nameof(LoopProgressText));
        OnPropertyChanged(nameof(EventProgressText));
        OnPropertyChanged(nameof(CanMoveUp));
        OnPropertyChanged(nameof(CanMoveDown));

        StartRecordingCommand.RaiseCanExecuteChanged();
        StopRecordingCommand.RaiseCanExecuteChanged();
        StartPlaybackCommand.RaiseCanExecuteChanged();
        PausePlaybackCommand.RaiseCanExecuteChanged();
        ResumePlaybackCommand.RaiseCanExecuteChanged();
        StopPlaybackCommand.RaiseCanExecuteChanged();
        DeleteSelectedEventCommand.RaiseCanExecuteChanged();
        UpdateSelectedEventWaitMsCommand.RaiseCanExecuteChanged();
        MoveSelectedEventUpCommand.RaiseCanExecuteChanged();
        MoveSelectedEventDownCommand.RaiseCanExecuteChanged();
        ApplyEventEditCommand.RaiseCanExecuteChanged();
        InsertNewEventCommand.RaiseCanExecuteChanged();
        ResetEditFieldsCommand.RaiseCanExecuteChanged();
        ThinMouseMovesCommand.RaiseCanExecuteChanged();
        SaveMacroCommand.RaiseCanExecuteChanged();
        LoadMacroCommand.RaiseCanExecuteChanged();
        ClearMacroCommand.RaiseCanExecuteChanged();
    }

    private void OnCurrentScriptChanged(MacroScript? script)
    {
        DiagnosticLogger.Log($"[MainViewModel] OnCurrentScriptChanged: script null? {script == null}, events count={script?.Events.Count ?? 0}");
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
        OnPropertyChanged(nameof(CanMoveUp));
        OnPropertyChanged(nameof(CanMoveDown));

        if (script?.Metadata.Shortcut != null && !string.IsNullOrEmpty(_engine.Session.CurrentFilePath))
        {
            HotkeyManager?.UpdateMacroHotkey(_engine.Session.CurrentFilePath, script.Metadata.Shortcut, out _);
        }
        RefreshHotkeyDisplay();

        ClearCurrentMacroHotkeyCommand.RaiseCanExecuteChanged();
        StartPlaybackCommand.RaiseCanExecuteChanged();
        SaveMacroCommand.RaiseCanExecuteChanged();
        ClearMacroCommand.RaiseCanExecuteChanged();
        ThinMouseMovesCommand.RaiseCanExecuteChanged();
        DeleteSelectedEventCommand.RaiseCanExecuteChanged();
        UpdateSelectedEventWaitMsCommand.RaiseCanExecuteChanged();
        MoveSelectedEventUpCommand.RaiseCanExecuteChanged();
        MoveSelectedEventDownCommand.RaiseCanExecuteChanged();
        ApplyEventEditCommand.RaiseCanExecuteChanged();
        InsertNewEventCommand.RaiseCanExecuteChanged();
        ResetEditFieldsCommand.RaiseCanExecuteChanged();
    }

    public void RefreshEventList(int? selectIndex = null)
    {
        int? targetIndex = selectIndex ?? (SelectedEvent != null ? SelectedEvent.Index - 1 : null);

        MacroEvents.Clear();
        var script = _engine.Session.CurrentScript;
        if (script == null || script.Events.Count == 0)
        {
            SelectedEvent = null;
            LoadSelectedEventToEditor(null);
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
        DiagnosticCounters.SetUIEvents(MacroEvents.Count);
        DiagnosticLogger.Log($"[MainViewModel] RefreshEventList completed: MacroEvents.Count={MacroEvents.Count}");

        if (targetIndex.HasValue && targetIndex.Value >= 0 && targetIndex.Value < MacroEvents.Count)
        {
            SelectedEvent = MacroEvents[targetIndex.Value];
        }
        else if (MacroEvents.Count > 0 && targetIndex.HasValue && targetIndex.Value >= MacroEvents.Count)
        {
            SelectedEvent = MacroEvents[^1];
        }
        else
        {
            SelectedEvent = null;
            LoadSelectedEventToEditor(null);
        }
    }

    public void LoadSelectedEventToEditor(MacroEventItemViewModel? item)
    {
        if (item == null)
        {
            EditingTargetHeader = "イベント未選択 (設定値を入力して「新規イベントとして挿入」が可能)";
            EditErrorMessage = string.Empty;
            return;
        }

        EditingTargetHeader = $"選択中: イベント #{item.Index} ({item.EventTypeDisplay})";
        EditEventType = item.RawType;
        EditWaitMsText = item.WaitMs.ToString();

        if (item.Model.Mouse != null)
        {
            EditXText = item.Model.Mouse.X.ToString();
            EditYText = item.Model.Mouse.Y.ToString();
            EditMouseButton = item.Model.Mouse.Button != MouseButton.None ? item.Model.Mouse.Button : MouseButton.Left;
            EditWheelDeltaText = item.Model.Mouse.WheelDelta != 0 ? item.Model.Mouse.WheelDelta.ToString() : "120";
        }
        else
        {
            EditXText = "0";
            EditYText = "0";
            EditMouseButton = MouseButton.Left;
            EditWheelDeltaText = "120";
        }

        if (item.Model.Keyboard != null)
        {
            string keyName = item.Model.Keyboard.KeyName;
            EditKeyInputText = keyName;
            EditSelectedKey = AvailableKeys.FirstOrDefault(k => k.VirtualKey == item.Model.Keyboard.VirtualKey)
                              ?? AvailableKeys.FirstOrDefault(k => string.Equals(k.KeyName, keyName, StringComparison.OrdinalIgnoreCase));
        }
        else
        {
            EditKeyInputText = "A";
            EditSelectedKey = AvailableKeys.FirstOrDefault(k => k.KeyName == "A");
        }

        ValidateEditorInputs(out _, out _, out _, out _, out _);
    }

    public bool ValidateEditorInputs(out long waitMs, out int x, out int y, out int wheelDelta, out KeyboardEventData? keyData)
    {
        waitMs = 0;
        x = 0;
        y = 0;
        wheelDelta = 0;
        keyData = null;

        // 待機時間バリデーション
        if (!long.TryParse(EditWaitMsText, out waitMs) || waitMs < 0)
        {
            EditErrorMessage = "待機時間には 0 以上の整数 (ms) を入力してください。";
            return false;
        }

        // マウス系バリデーション
        if (IsMouseEditVisible)
        {
            if (!int.TryParse(EditXText, out x))
            {
                EditErrorMessage = "X座標には有効な整数を入力してください。";
                return false;
            }
            if (!int.TryParse(EditYText, out y))
            {
                EditErrorMessage = "Y座標には有効な整数を入力してください。";
                return false;
            }

            if (EditEventType == MacroEventType.MouseWheel)
            {
                if (!int.TryParse(EditWheelDeltaText, out wheelDelta) || wheelDelta == 0)
                {
                    EditErrorMessage = "ホイール量には 0 以外の整数 (例: 120, -120) を入力してください。";
                    return false;
                }
            }
        }

        // キーボード系バリデーション
        if (IsKeyboardEditVisible)
        {
            if (EditSelectedKey != null && string.Equals(EditSelectedKey.KeyName, EditKeyInputText, StringComparison.OrdinalIgnoreCase))
            {
                keyData = new KeyboardEventData(
                    EditSelectedKey.VirtualKey,
                    EditSelectedKey.ScanCode,
                    EditSelectedKey.IsExtendedKey,
                    EditSelectedKey.KeyName
                );
            }
            else if (KeyboardHelper.TryResolveKey(EditKeyInputText, out var resolved))
            {
                keyData = resolved;
            }
            else
            {
                EditErrorMessage = $"無効なキーです: '{EditKeyInputText}'。一覧から選択するか有効なキー名を入力してください。";
                return false;
            }
        }

        EditErrorMessage = string.Empty;
        return true;
    }

    private void ApplyEventEdit()
    {
        var script = _engine.Session.CurrentScript;
        if (script == null || SelectedEvent == null) return;
        if (!ValidateEditorInputs(out long waitMs, out int x, out int y, out int wheelDelta, out var keyData)) return;

        int index = SelectedEvent.Index - 1;

        if (IsMouseEditVisible)
        {
            var btn = IsButtonEditVisible ? EditMouseButton : MouseButton.None;
            var wheel = IsWheelEditVisible ? wheelDelta : 0;
            _editService.UpdateMouseEvent(script, index, EditEventType, x, y, btn, wheel);
        }
        else if (IsKeyboardEditVisible && keyData != null)
        {
            _editService.UpdateKeyboardEvent(script, index, EditEventType, keyData.VirtualKey, keyData.ScanCode, keyData.IsExtendedKey, keyData.KeyName);
        }

        // 待機時間の更新
        _editService.UpdateEventWaitMs(script, index, waitMs);

        RefreshEventList(index);
        StatusMessage = $"イベント #{index + 1} の内容を更新しました。";
    }

    private void InsertNewEvent()
    {
        var script = _engine.Session.CurrentScript;
        if (script == null) return;
        if (!ValidateEditorInputs(out long waitMs, out int x, out int y, out int wheelDelta, out var keyData)) return;

        int insertIndex = SelectedEvent != null ? SelectedEvent.Index : script.Events.Count;

        MacroEvent newEvent;
        if (IsMouseEditVisible)
        {
            var btn = IsButtonEditVisible ? EditMouseButton : MouseButton.None;
            var wheel = IsWheelEditVisible ? wheelDelta : 0;
            newEvent = new MacroEvent
            {
                Type = EditEventType,
                Mouse = new MouseEventData(x, y, btn, wheel)
            };
        }
        else if (IsKeyboardEditVisible && keyData != null)
        {
            newEvent = new MacroEvent
            {
                Type = EditEventType,
                Keyboard = keyData
            };
        }
        else
        {
            return;
        }

        if (_editService.InsertEvent(script, insertIndex, newEvent, waitMs))
        {
            RefreshEventList(insertIndex);
            StatusMessage = $"位置 #{insertIndex + 1} に新しいイベントを挿入しました。";
        }
    }

    private void MoveSelectedEventUp()
    {
        var script = _engine.Session.CurrentScript;
        if (script == null || SelectedEvent == null) return;

        int index = SelectedEvent.Index - 1;
        if (index <= 0) return;

        if (_editService.MoveEventUp(script, index))
        {
            RefreshEventList(index - 1);
            StatusMessage = $"イベント #{index + 1} を上へ移動しました (現在: #{index})。";
        }
    }

    private void MoveSelectedEventDown()
    {
        var script = _engine.Session.CurrentScript;
        if (script == null || SelectedEvent == null) return;

        int index = SelectedEvent.Index - 1;
        if (index >= script.Events.Count - 1) return;

        if (_editService.MoveEventDown(script, index))
        {
            RefreshEventList(index + 1);
            StatusMessage = $"イベント #{index + 1} を下へ移動しました (現在: #{index + 2})。";
        }
    }

    private void ResetEditFields()
    {
        LoadSelectedEventToEditor(SelectedEvent);
        StatusMessage = "編集フィールドを選択中のイベント値にリセットしました。";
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
            _diagTimer.Stop();
            _engine.Dispose();
            _disposed = true;
        }
    }
}
