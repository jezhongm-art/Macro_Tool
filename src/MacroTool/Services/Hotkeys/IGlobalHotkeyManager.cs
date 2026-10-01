namespace MacroTool.Services.Hotkeys;

public interface IGlobalHotkeyManager : IDisposable
{
    event Action<HotkeyActionType, string?>? HotkeyTriggered;

    GlobalHotkeySettings Settings { get; }

    IReadOnlyDictionary<HotkeyActionType, HotkeyRegistrationStatus> RegistrationStatuses { get; }
    IReadOnlyDictionary<string, HotkeyRegistrationStatus> MacroRegistrationStatuses { get; }

    void AttachWindow(IntPtr hwnd);

    void LoadSettings();
    void SaveSettings();

    void RegisterAll();
    void UnregisterAll();

    bool UpdateGlobalHotkey(HotkeyActionType actionType, HotkeyDefinition hotkey, out string errorMessage);
    bool UpdateMacroHotkey(string macroFilePath, HotkeyDefinition? hotkey, out string errorMessage);

    bool CheckConflict(HotkeyDefinition candidate, HotkeyActionType targetAction, string? targetMacroPath, out string conflictDescription);

    /// <summary>
    /// ショートカット実行直後に、そのキーがマクロ記録へ混入しないよう抑制対象かどうかを判定します。
    /// </summary>
    bool IsKeySuppressed(int virtualKey);
}
