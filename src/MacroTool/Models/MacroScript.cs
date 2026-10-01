namespace MacroTool.Models;

/// <summary>
/// マクロ記録時の画面仮想領域境界
/// </summary>
public class ScreenBounds
{
    public int VirtualLeft { get; set; }
    public int VirtualTop { get; set; }
    public int VirtualWidth { get; set; }
    public int VirtualHeight { get; set; }

    public ScreenBounds() { }

    public ScreenBounds(int left, int top, int width, int height)
    {
        VirtualLeft = left;
        VirtualTop = top;
        VirtualWidth = width;
        VirtualHeight = height;
    }
}

/// <summary>
/// マクロファイルのメタデータ
/// </summary>
public class MacroMetadata
{
    public string Title { get; set; } = "Recorded Macro";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public long TotalDurationMs { get; set; }
    public int EventCount { get; set; }
    public ScreenBounds ScreenBounds { get; set; } = new();
    public Services.Hotkeys.HotkeyDefinition? Shortcut { get; set; }
}

/// <summary>
/// マクロスクリプトのルートデータ構造
/// </summary>
public class MacroScript
{
    /// <summary>
    /// スキーマバージョン ("1.0")
    /// </summary>
    public string SchemaVersion { get; set; } = "1.0";

    /// <summary>
    /// メタデータ
    /// </summary>
    public MacroMetadata Metadata { get; set; } = new();

    /// <summary>
    /// 時系列順のイベント一覧
    /// </summary>
    public List<MacroEvent> Events { get; set; } = new();
}
