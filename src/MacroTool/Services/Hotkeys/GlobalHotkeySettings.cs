namespace MacroTool.Services.Hotkeys;

/// <summary>
/// アプリケーション全体のグローバルショートカット設定モデル
/// </summary>
public class GlobalHotkeySettings
{
    public HotkeyDefinition StartRecording { get; set; } =
        new(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x52, "R");

    public HotkeyDefinition StopRecording { get; set; } =
        new(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x53, "S");

    public HotkeyDefinition StartPlayback { get; set; } =
        new(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x50, "P");

    public HotkeyDefinition PauseResumePlayback { get; set; } =
        new(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x20, "Space");

    public HotkeyDefinition EmergencyStop { get; set; } =
        new(HotkeyModifiers.None, 0x7B, "F12");

    /// <summary>
    /// 保存済みマクロファイルごとの個別ショートカット設定 (マクロファイルフルパス -> ショートカット定義)
    /// </summary>
    public Dictionary<string, HotkeyDefinition> MacroShortcuts { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public GlobalHotkeySettings Clone()
    {
        var clone = new GlobalHotkeySettings
        {
            StartRecording = StartRecording.Clone(),
            StopRecording = StopRecording.Clone(),
            StartPlayback = StartPlayback.Clone(),
            PauseResumePlayback = PauseResumePlayback.Clone(),
            EmergencyStop = EmergencyStop.Clone(),
            MacroShortcuts = new Dictionary<string, HotkeyDefinition>(StringComparer.OrdinalIgnoreCase)
        };

        foreach (var kvp in MacroShortcuts)
        {
            clone.MacroShortcuts[kvp.Key] = kvp.Value.Clone();
        }

        return clone;
    }
}
