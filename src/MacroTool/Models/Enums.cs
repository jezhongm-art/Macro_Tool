using System.Text.Json.Serialization;

namespace MacroTool.Models;

/// <summary>
/// マクロイベントの種別
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MacroEventType
{
    MouseMove,
    MouseDown,
    MouseUp,
    MouseWheel,
    KeyDown,
    KeyUp
}

/// <summary>
/// マウスボタンの種別
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MouseButton
{
    None,
    Left,
    Right,
    Middle,
    XButton1,
    XButton2
}

/// <summary>
/// マクロエンジンの実行状態
/// </summary>
public enum MacroEngineState
{
    Idle,
    Recording,
    Playing,
    Paused
}
