using System.IO;
using System.Text.Json;
using MacroTool.Models;
using MacroTool.Services.Hotkeys;
using MacroTool.Services.Interop;
using MacroTool.Services.Recording;
using MacroTool.Services.Storage;

namespace MacroTool.Tests;

public class HotkeyTests
{
    private class DummyHookManager : IHookManager
    {
        public event Action<MacroEvent>? EventCaptured;
        public event Action? EmergencyStopRequested { add { } remove { } }
        public bool IsRunning { get; private set; }

        public void StartHooks(bool captureMouse, bool captureKeyboard, bool monitorEmergencyKey) => IsRunning = true;
        public void StopHooks() => IsRunning = false;
        public void TriggerEvent(MacroEvent e) => EventCaptured?.Invoke(e);
        public void Dispose() { }
    }

    private class DummyWindowFilter : IWindowFilter
    {
        public bool BypassFilter { get; set; }
        public bool IsSelfWindow(int screenX, int screenY) => false;
        public bool IsSelfForeground() => false;
        public void SetMainWindowHandle(IntPtr hwnd) { }
    }

    [Fact]
    public void HotkeyDefinition_DisplayString_FormatsCorrectly()
    {
        var hk1 = new HotkeyDefinition(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x52, "R");
        Assert.Equal("Ctrl + Alt + R", hk1.DisplayString);

        var hk2 = new HotkeyDefinition(HotkeyModifiers.None, 0x7B, "F12");
        Assert.Equal("F12", hk2.DisplayString);

        var hk3 = new HotkeyDefinition(HotkeyModifiers.Control | HotkeyModifiers.Shift | HotkeyModifiers.Win, 0x41, "A");
        Assert.Equal("Ctrl + Shift + Win + A", hk3.DisplayString);

        var empty = new HotkeyDefinition();
        Assert.Equal("未設定", empty.DisplayString);
    }

    [Fact]
    public void HotkeyDefinition_EqualityAndClone_WorkCorrectly()
    {
        var hk1 = new HotkeyDefinition(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x52, "R");
        var hk2 = new HotkeyDefinition(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x52, "R");
        var hk3 = new HotkeyDefinition(HotkeyModifiers.Control, 0x52, "R");

        Assert.Equal(hk1, hk2);
        Assert.True(hk1 == hk2);
        Assert.False(hk1 == hk3);
        Assert.Equal(hk1.GetHashCode(), hk2.GetHashCode());

        var clone = hk1.Clone();
        Assert.Equal(hk1, clone);
        Assert.NotSame(hk1, clone);
    }

    [Fact]
    public void GlobalHotkeySettings_Defaults_AreValid()
    {
        var settings = new GlobalHotkeySettings();

        Assert.Equal("Ctrl + Alt + R", settings.StartRecording.DisplayString);
        Assert.Equal("Ctrl + Alt + S", settings.StopRecording.DisplayString);
        Assert.Equal("Ctrl + Alt + P", settings.StartPlayback.DisplayString);
        Assert.Equal("Ctrl + Alt + Space", settings.PauseResumePlayback.DisplayString);
        Assert.Equal("F12", settings.EmergencyStop.DisplayString);
    }

    [Fact]
    public void GlobalHotkeySettings_Serialization_PreservesValues()
    {
        var settings = new GlobalHotkeySettings();
        settings.MacroShortcuts["C:\\macros\\test.json"] = new HotkeyDefinition(HotkeyModifiers.Alt | HotkeyModifiers.Shift, 0x31, "1");

        string json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        var deserialized = JsonSerializer.Deserialize<GlobalHotkeySettings>(json);

        Assert.NotNull(deserialized);
        Assert.Equal(settings.StartRecording, deserialized.StartRecording);
        Assert.Equal(settings.StopRecording, deserialized.StopRecording);
        Assert.Equal(settings.StartPlayback, deserialized.StartPlayback);
        Assert.Equal(settings.PauseResumePlayback, deserialized.PauseResumePlayback);
        Assert.Equal(settings.EmergencyStop, deserialized.EmergencyStop);
        Assert.True(deserialized.MacroShortcuts.ContainsKey("C:\\macros\\test.json"));
        Assert.Equal("Alt + Shift + 1", deserialized.MacroShortcuts["C:\\macros\\test.json"].DisplayString);
    }

    [Fact]
    public void CheckConflict_DetectsDuplicateKeys()
    {
        var manager = new GlobalHotkeyManager();

        // 記録開始と同じキー (Ctrl+Alt+R) を再生開始に設定しようとした場合
        var candidate = new HotkeyDefinition(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x52, "R");
        bool hasConflict = manager.CheckConflict(candidate, HotkeyActionType.StartPlayback, null, out string desc);

        Assert.True(hasConflict);
        Assert.Equal("記録開始", desc);

        // 自身のアクション (記録開始) に同じキーを設定するのは競合とみなさない
        bool selfConflict = manager.CheckConflict(candidate, HotkeyActionType.StartRecording, null, out _);
        Assert.False(selfConflict);

        // 緊急停止 (F12) との重複検出
        var f12Candidate = new HotkeyDefinition(HotkeyModifiers.None, 0x7B, "F12");
        bool f12Conflict = manager.CheckConflict(f12Candidate, HotkeyActionType.StartRecording, null, out string f12Desc);
        Assert.True(f12Conflict);
        Assert.Contains("緊急停止", f12Desc);
    }

    [Fact]
    public void CheckConflict_DetectsMacroShortcutConflict()
    {
        var manager = new GlobalHotkeyManager();
        string macroPathA = @"C:\macros\macroA.json";
        string macroPathB = @"C:\macros\macroB.json";

        var hotkey = new HotkeyDefinition(HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x4D, "M");
        manager.UpdateMacroHotkey(macroPathA, hotkey, out _);

        // macroB に同一キーを設定しようとすると競合
        bool conflict = manager.CheckConflict(hotkey, HotkeyActionType.PlaySpecificMacro, macroPathB, out string desc);
        Assert.True(conflict);
        Assert.Contains("macroA", desc);

        // macroA 自身の再設定は競合しない
        bool selfConflict = manager.CheckConflict(hotkey, HotkeyActionType.PlaySpecificMacro, macroPathA, out _);
        Assert.False(selfConflict);
    }

    [Fact]
    public void MacroScript_ShortcutSerialization_SavesAndLoadsCorrectly()
    {
        var script = new MacroScript
        {
            SchemaVersion = "1.0",
            Metadata = new MacroMetadata
            {
                Title = "Test Shortcut Macro",
                Shortcut = new HotkeyDefinition(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x54, "T")
            },
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateKeyEvent(MacroEventType.KeyDown, 0, 0x41, 0x1E, false, "A")
            }
        };

        var storage = new JsonMacroStorage();
        string json = storage.Serialize(script);
        var loaded = storage.Deserialize(json);

        Assert.NotNull(loaded.Metadata.Shortcut);
        Assert.Equal("Ctrl + Alt + T", loaded.Metadata.Shortcut.DisplayString);
        Assert.Equal(HotkeyModifiers.Control | HotkeyModifiers.Alt, loaded.Metadata.Shortcut.Modifiers);
        Assert.Equal(0x54, loaded.Metadata.Shortcut.VirtualKey);
    }

    private class TestHotkeyManager : IGlobalHotkeyManager
    {
        private readonly HashSet<int> _suppressed = new();
        public event Action<HotkeyActionType, string?>? HotkeyTriggered { add { } remove { } }
        public GlobalHotkeySettings Settings { get; } = new();
        public IReadOnlyDictionary<HotkeyActionType, HotkeyRegistrationStatus> RegistrationStatuses { get; } = new Dictionary<HotkeyActionType, HotkeyRegistrationStatus>();
        public IReadOnlyDictionary<string, HotkeyRegistrationStatus> MacroRegistrationStatuses { get; } = new Dictionary<string, HotkeyRegistrationStatus>();

        public void SuppressKey(int vk) => _suppressed.Add(vk);
        public void UnsuppressKey(int vk) => _suppressed.Remove(vk);
        public bool IsKeySuppressed(int virtualKey) => _suppressed.Contains(virtualKey);

        public void AttachWindow(IntPtr hwnd) { }
        public void LoadSettings() { }
        public void SaveSettings() { }
        public void RegisterAll() { }
        public void UnregisterAll() { }
        public bool UpdateGlobalHotkey(HotkeyActionType actionType, HotkeyDefinition hotkey, out string errorMessage)
        {
            errorMessage = string.Empty;
            return true;
        }
        public bool UpdateMacroHotkey(string macroFilePath, HotkeyDefinition? hotkey, out string errorMessage)
        {
            errorMessage = string.Empty;
            return true;
        }
        public bool CheckConflict(HotkeyDefinition candidate, HotkeyActionType targetAction, string? targetMacroPath, out string conflictDescription)
        {
            conflictDescription = string.Empty;
            return false;
        }
        public void Dispose() { }
    }

    [Fact]
    public void MacroRecorder_SuppressesKeys_WhenHotkeyManagerReportsSuppressed()
    {
        var hookManager = new DummyHookManager();
        var windowFilter = new DummyWindowFilter();
        var hotkeyManager = new TestHotkeyManager();

        using var recorder = new MacroRecorder(hookManager, windowFilter, hotkeyManager);
        int eventCount = 0;
        recorder.EventCountUpdated += c => eventCount = c;
        recorder.StartRecording();

        // 通常時は記録される (A: 0x41)
        hookManager.TriggerEvent(MacroEvent.CreateKeyEvent(MacroEventType.KeyDown, 0, 0x41, 0x1E, false, "A"));
        Assert.Equal(1, eventCount);

        // R (0x52) を抑制対象にする (Ctrl+Alt+R押下直後など)
        hotkeyManager.SuppressKey(0x52);

        // 抑制対象キーの入力はスキップされる
        hookManager.TriggerEvent(MacroEvent.CreateKeyEvent(MacroEventType.KeyDown, 0, 0x52, 0x13, false, "R"));
        Assert.Equal(1, eventCount);

        // 抑制解除後は再び記録される
        hotkeyManager.UnsuppressKey(0x52);
        hookManager.TriggerEvent(MacroEvent.CreateKeyEvent(MacroEventType.KeyDown, 0, 0x52, 0x13, false, "R"));
        Assert.Equal(2, eventCount);

        var script = recorder.StopRecording();
        Assert.Equal(2, script.Events.Count);
    }
}
