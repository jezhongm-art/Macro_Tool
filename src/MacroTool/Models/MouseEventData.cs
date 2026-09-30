namespace MacroTool.Models;

/// <summary>
/// マウスイベントの詳細データ
/// </summary>
public class MouseEventData
{
    public int X { get; set; }
    public int Y { get; set; }
    public MouseButton Button { get; set; } = MouseButton.None;
    public int WheelDelta { get; set; }

    public MouseEventData() { }

    public MouseEventData(int x, int y, MouseButton button = MouseButton.None, int wheelDelta = 0)
    {
        X = x;
        Y = y;
        Button = button;
        WheelDelta = wheelDelta;
    }
}
