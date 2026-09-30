namespace MacroTool.Models;

/// <summary>
/// キーボードイベントの詳細データ
/// </summary>
public class KeyboardEventData
{
    /// <summary>
    /// Windows 仮想キーコード (例: VK_CONTROL = 0x11, VK_A = 0x41)
    /// </summary>
    public int VirtualKey { get; set; }

    /// <summary>
    /// ハードウェアスキャンコード
    /// </summary>
    public int ScanCode { get; set; }

    /// <summary>
    /// テンキーEnterや右Ctrl/Altなどの拡張キーフラグ
    /// </summary>
    public bool IsExtendedKey { get; set; }

    /// <summary>
    /// 人間が判読するためのキー名称 (例: "Ctrl", "Shift", "A", "Enter")
    /// </summary>
    public string KeyName { get; set; } = string.Empty;

    public KeyboardEventData() { }

    public KeyboardEventData(int virtualKey, int scanCode, bool isExtendedKey, string keyName)
    {
        VirtualKey = virtualKey;
        ScanCode = scanCode;
        IsExtendedKey = isExtendedKey;
        KeyName = keyName;
    }
}
