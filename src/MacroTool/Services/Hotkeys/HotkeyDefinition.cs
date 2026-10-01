using System.Text.Json.Serialization;
using System.Windows.Input;

namespace MacroTool.Services.Hotkeys;

/// <summary>
/// グローバルショートカットキーの定義モデル
/// </summary>
public class HotkeyDefinition : IEquatable<HotkeyDefinition>
{
    public HotkeyModifiers Modifiers { get; set; } = HotkeyModifiers.None;
    public int VirtualKey { get; set; }
    public string KeyName { get; set; } = string.Empty;

    [JsonIgnore]
    public string DisplayString => FormatDisplayString();

    [JsonIgnore]
    public bool IsEmpty => VirtualKey == 0;

    public HotkeyDefinition() { }

    public HotkeyDefinition(HotkeyModifiers modifiers, int virtualKey, string? keyName = null)
    {
        Modifiers = modifiers;
        VirtualKey = virtualKey;
        if (!string.IsNullOrEmpty(keyName))
        {
            KeyName = keyName;
        }
        else if (virtualKey > 0)
        {
            Key key = KeyInterop.KeyFromVirtualKey(virtualKey);
            KeyName = key != Key.None ? key.ToString() : $"0x{virtualKey:X2}";
        }
    }

    public string FormatDisplayString()
    {
        if (IsEmpty) return "未設定";

        var parts = new List<string>();
        if ((Modifiers & HotkeyModifiers.Control) != 0) parts.Add("Ctrl");
        if ((Modifiers & HotkeyModifiers.Alt) != 0) parts.Add("Alt");
        if ((Modifiers & HotkeyModifiers.Shift) != 0) parts.Add("Shift");
        if ((Modifiers & HotkeyModifiers.Win) != 0) parts.Add("Win");

        string mainKey = !string.IsNullOrEmpty(KeyName) ? KeyName : $"0x{VirtualKey:X2}";
        parts.Add(mainKey);

        return string.Join(" + ", parts);
    }

    /// <summary>
    /// 有効な修飾キー（NoRepeatを除外）を取得
    /// </summary>
    [JsonIgnore]
    public HotkeyModifiers NormalizedModifiers =>
        Modifiers & (HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift | HotkeyModifiers.Win);

    public bool Equals(HotkeyDefinition? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;
        if (IsEmpty && other.IsEmpty) return true;
        return NormalizedModifiers == other.NormalizedModifiers && VirtualKey == other.VirtualKey;
    }

    public override bool Equals(object? obj) => Equals(obj as HotkeyDefinition);

    public override int GetHashCode()
    {
        return HashCode.Combine((int)NormalizedModifiers, VirtualKey);
    }

    public override string ToString() => DisplayString;

    public static bool operator ==(HotkeyDefinition? left, HotkeyDefinition? right)
    {
        if (left is null) return right is null;
        return left.Equals(right);
    }

    public static bool operator !=(HotkeyDefinition? left, HotkeyDefinition? right) => !(left == right);

    public HotkeyDefinition Clone()
    {
        return new HotkeyDefinition(Modifiers, VirtualKey, KeyName);
    }
}
