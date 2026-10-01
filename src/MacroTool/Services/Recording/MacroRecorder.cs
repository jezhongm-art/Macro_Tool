using System.Diagnostics;
using MacroTool.Models;
using MacroTool.Services.Interop;

namespace MacroTool.Services.Recording;

public class MacroRecorder : IMacroRecorder
{
    private readonly IHookManager _hookManager;
    private readonly IWindowFilter _windowFilter;
    private readonly Services.Hotkeys.IGlobalHotkeyManager? _hotkeyManager;
    private readonly Stopwatch _stopwatch = new();
    private readonly List<MacroEvent> _recordedEvents = new();
    private readonly object _lock = new();

    private bool _isRecording;
    private bool _disposed;
    private ScreenBounds _capturedBounds = new();

    // 直前のマウス移動座標（不要な同一座標の連続重複を抑止）
    private int _lastMouseX = int.MinValue;
    private int _lastMouseY = int.MinValue;

    public event Action<int>? EventCountUpdated;
    public event Action<MacroScript>? RecordingCompleted;

    public bool IsRecording => _isRecording;

    public MacroRecorder(IHookManager hookManager, IWindowFilter windowFilter, Services.Hotkeys.IGlobalHotkeyManager? hotkeyManager = null)
    {
        _hookManager = hookManager ?? throw new ArgumentNullException(nameof(hookManager));
        _windowFilter = windowFilter ?? throw new ArgumentNullException(nameof(windowFilter));
        _hotkeyManager = hotkeyManager;

        _hookManager.EventCaptured += OnEventCaptured;
    }

    public void StartRecording()
    {
        lock (_lock)
        {
            if (_isRecording) return;

            DiagnosticCounters.Reset();
            DiagnosticCounters.IncrementRecordingStart();
            DiagnosticLogger.Log("[MacroRecorder] Recording started");

            _recordedEvents.Clear();
            _lastMouseX = int.MinValue;
            _lastMouseY = int.MinValue;

            // 仮想スクリーン領域を取得
            _capturedBounds = new ScreenBounds(
                NativeMethods.GetSystemMetrics(NativeConstants.SM_XVIRTUALSCREEN),
                NativeMethods.GetSystemMetrics(NativeConstants.SM_YVIRTUALSCREEN),
                NativeMethods.GetSystemMetrics(NativeConstants.SM_CXVIRTUALSCREEN),
                NativeMethods.GetSystemMetrics(NativeConstants.SM_CYVIRTUALSCREEN)
            );

            _stopwatch.Restart();
            _isRecording = true;

            // マウス・キーボード両方のフックを開始
            _hookManager.StartHooks(captureMouse: true, captureKeyboard: true, monitorEmergencyKey: false);
            EventCountUpdated?.Invoke(0);
        }
    }

    public MacroScript StopRecording()
    {
        MacroScript script;
        lock (_lock)
        {
            if (!_isRecording)
            {
                return new MacroScript();
            }

            _isRecording = false;
            _stopwatch.Stop();
            _hookManager.StopHooks();

            long totalDuration = _stopwatch.ElapsedMilliseconds;

            script = new MacroScript
            {
                SchemaVersion = "1.0",
                Metadata = new MacroMetadata
                {
                    Title = $"Recorded Macro {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
                    CreatedAt = DateTime.UtcNow,
                    TotalDurationMs = totalDuration,
                    EventCount = _recordedEvents.Count,
                    ScreenBounds = _capturedBounds
                },
                Events = new List<MacroEvent>(_recordedEvents)
            };
        }

        DiagnosticCounters.IncrementRecordingStop();
        RecordingCompleted?.Invoke(script);
        return script;
    }

    private void OnEventCaptured(MacroEvent rawEvent)
    {
        if (!_isRecording) return;

        DiagnosticCounters.IncrementRecorderReceived();

        // 1. 自ツールウィンドウに対する入力は除外
        if (rawEvent.Mouse != null)
        {
            if (_windowFilter.IsSelfWindow(rawEvent.Mouse.X, rawEvent.Mouse.Y))
            {
                return;
            }

            // 同一座標への連続MouseMoveは冗長なため除外
            if (rawEvent.Type == MacroEventType.MouseMove)
            {
                if (rawEvent.Mouse.X == _lastMouseX && rawEvent.Mouse.Y == _lastMouseY)
                {
                    return;
                }
                _lastMouseX = rawEvent.Mouse.X;
                _lastMouseY = rawEvent.Mouse.Y;
            }
        }
        else if (rawEvent.Keyboard != null)
        {
            if (_hotkeyManager != null && _hotkeyManager.IsKeySuppressed(rawEvent.Keyboard.VirtualKey))
            {
                DiagnosticLogger.Log($"[MacroRecorder] Suppressed shortcut key event: VK=0x{rawEvent.Keyboard.VirtualKey:X2} ('{rawEvent.Keyboard.KeyName}')");
                return;
            }

            if (_windowFilter.IsSelfForeground())
            {
                return;
            }
        }

        // 2. 経過ミリ秒をセット
        rawEvent.TimeOffsetMs = _stopwatch.ElapsedMilliseconds;

        int currentCount;
        lock (_lock)
        {
            _recordedEvents.Add(rawEvent);
            currentCount = _recordedEvents.Count;
        }

        DiagnosticCounters.IncrementRecordedEvents();
        EventCountUpdated?.Invoke(currentCount);
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            if (_isRecording)
            {
                StopRecording();
            }
            _hookManager.EventCaptured -= OnEventCaptured;
            _disposed = true;
        }
    }
}
