namespace MacroTool.Services.Hotkeys;

[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Win = 8,
    NoRepeat = 0x4000
}

public enum HotkeyActionType
{
    StartRecording,
    StopRecording,
    StartPlayback,
    PauseResumePlayback,
    EmergencyStop,
    PlaySpecificMacro
}

public enum HotkeyRegistrationStatus
{
    Registered,
    Failed,
    Conflict,
    Unregistered
}
