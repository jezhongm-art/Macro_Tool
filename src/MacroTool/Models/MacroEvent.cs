using System.Text.Json.Serialization;

namespace MacroTool.Models;

/// <summary>
/// マクロの個別操作イベント (マウスまたはキーボード)
/// </summary>
public class MacroEvent
{
    /// <summary>
    /// イベント種別 (MouseMove, MouseDown, MouseUp, MouseWheel, KeyDown, KeyUp)
    /// </summary>
    public MacroEventType Type { get; set; }

    /// <summary>
    /// 記録開始時点からの経過ミリ秒 (TimeOffsetMs)
    /// </summary>
    public long TimeOffsetMs { get; set; }

    /// <summary>
    /// マウス操作データ (マウスイベントの場合のみ格納)
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MouseEventData? Mouse { get; set; }

    /// <summary>
    /// キーボード操作データ (キーボードイベントの場合のみ格納)
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public KeyboardEventData? Keyboard { get; set; }

    public static MacroEvent CreateMouseMove(long timeOffsetMs, int x, int y)
    {
        return new MacroEvent
        {
            Type = MacroEventType.MouseMove,
            TimeOffsetMs = timeOffsetMs,
            Mouse = new MouseEventData(x, y)
        };
    }

    public static MacroEvent CreateMouseButton(MacroEventType type, long timeOffsetMs, int x, int y, MouseButton button)
    {
        return new MacroEvent
        {
            Type = type,
            TimeOffsetMs = timeOffsetMs,
            Mouse = new MouseEventData(x, y, button)
        };
    }

    public static MacroEvent CreateMouseWheel(long timeOffsetMs, int x, int y, int wheelDelta)
    {
        return new MacroEvent
        {
            Type = MacroEventType.MouseWheel,
            TimeOffsetMs = timeOffsetMs,
            Mouse = new MouseEventData(x, y, MouseButton.None, wheelDelta)
        };
    }

    public static MacroEvent CreateKeyEvent(MacroEventType type, long timeOffsetMs, int virtualKey, int scanCode, bool isExtendedKey, string keyName)
    {
        return new MacroEvent
        {
            Type = type,
            TimeOffsetMs = timeOffsetMs,
            Keyboard = new KeyboardEventData(virtualKey, scanCode, isExtendedKey, keyName)
        };
    }
}
