using System.Windows.Input;
using MacroTool.Models;

namespace MacroTool.Services.Interop;

/// <summary>
/// UI表示およびキー選択用アイテム
/// </summary>
public class KeyOptionItem
{
    public Key Key { get; }
    public string DisplayName { get; }
    public string KeyName { get; }
    public int VirtualKey { get; }
    public int ScanCode { get; }
    public bool IsExtendedKey { get; }

    public KeyOptionItem(Key key, string displayName, string keyName, int virtualKey, int scanCode, bool isExtendedKey)
    {
        Key = key;
        DisplayName = displayName;
        KeyName = keyName;
        VirtualKey = virtualKey;
        ScanCode = scanCode;
        IsExtendedKey = isExtendedKey;
    }

    public override string ToString() => DisplayName;
}

/// <summary>
/// キーボードキーの変換、スキャンコード解決、整合性維持を行うヘルパークラス
/// </summary>
public static class KeyboardHelper
{
    private static readonly Lazy<List<KeyOptionItem>> _lazySupportedKeys = new(BuildSupportedKeys);

    /// <summary>
    /// UIで選択可能な主要キー一覧
    /// </summary>
    public static IReadOnlyList<KeyOptionItem> SupportedKeys => _lazySupportedKeys.Value;

    /// <summary>
    /// WPFのKeyから整合性のあるKeyboardEventDataを生成します。
    /// </summary>
    public static KeyboardEventData CreateKeyboardData(Key key)
    {
        int vk = KeyInterop.VirtualKeyFromKey(key);
        return CreateKeyboardDataFromVirtualKey(vk, key);
    }

    /// <summary>
    /// 仮想キーコード (VK) から整合性のあるKeyboardEventDataを生成します。
    /// </summary>
    public static KeyboardEventData CreateKeyboardDataFromVirtualKey(int virtualKey, Key? originalKey = null)
    {
        Key key = originalKey ?? KeyInterop.KeyFromVirtualKey(virtualKey);
        int scanCode = (int)NativeMethods.MapVirtualKey((uint)virtualKey, NativeConstants.MAPVK_VK_TO_VSC);
        bool isExtended = IsExtendedKey(virtualKey, key);
        string keyName = FormatKeyName(key, virtualKey);

        return new KeyboardEventData(virtualKey, scanCode, isExtended, keyName);
    }

    /// <summary>
    /// キー名称文字列からKeyboardEventDataを解決します (大文字小文字区別なし)。
    /// </summary>
    public static bool TryResolveKey(string input, out KeyboardEventData result)
    {
        result = new KeyboardEventData();
        if (string.IsNullOrWhiteSpace(input)) return false;

        string trimmed = input.Trim();

        // 1. 0xXX 形式の仮想キーコード直接指定
        if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(trimmed[2..], System.Globalization.NumberStyles.HexNumber, null, out int hexVk) &&
            hexVk > 0 && hexVk < 256)
        {
            result = CreateKeyboardDataFromVirtualKey(hexVk);
            return true;
        }

        // 2. 10進数仮想キーコード直接指定 (2桁以上の数値、例: 65 = 'A', 66 = 'B')
        if (trimmed.Length >= 2 && int.TryParse(trimmed, out int decVk) && decVk >= 1 && decVk < 256)
        {
            result = CreateKeyboardDataFromVirtualKey(decVk);
            return true;
        }

        // 3. 単一の数字 '0'〜'9' の場合 (数字キー '0'〜'9' として解決)
        if (trimmed.Length == 1 && char.IsDigit(trimmed[0]))
        {
            int digitVk = 0x30 + (trimmed[0] - '0');
            result = CreateKeyboardDataFromVirtualKey(digitVk);
            return true;
        }

        // 4. よくある別名マッピング (Enter, Space, Ctrl, Shift, Alt, etc.)
        var aliasMatch = ResolveAlias(trimmed);
        if (aliasMatch.HasValue)
        {
            result = CreateKeyboardData(aliasMatch.Value);
            return true;
        }

        // 5. SupportedKeys の DisplayName / KeyName との照合
        var item = SupportedKeys.FirstOrDefault(k =>
            string.Equals(k.KeyName, trimmed, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(k.DisplayName, trimmed, StringComparison.OrdinalIgnoreCase));
        if (item != null)
        {
            result = new KeyboardEventData(item.VirtualKey, item.ScanCode, item.IsExtendedKey, item.KeyName);
            return true;
        }

        // 6. WPF Key 列挙体での名前パース (数値文字列以外の名前のみ)
        if (!char.IsDigit(trimmed[0]) &&
            Enum.TryParse<Key>(trimmed, ignoreCase: true, out var parsedKey) && parsedKey != Key.None)
        {
            result = CreateKeyboardData(parsedKey);
            return true;
        }

        return false;
    }

    /// <summary>
    /// 指定されたキーがWin32の拡張キー (KEYEVENTF_EXTENDEDKEY) かどうかを判定します。
    /// </summary>
    public static bool IsExtendedKey(int virtualKey, Key key)
    {
        return virtualKey switch
        {
            0x21 => true, // PageUp (VK_PRIOR)
            0x22 => true, // PageDown (VK_NEXT)
            0x23 => true, // End
            0x24 => true, // Home
            0x25 => true, // Left
            0x26 => true, // Up
            0x27 => true, // Right
            0x28 => true, // Down
            0x2C => true, // PrintScreen (VK_SNAPSHOT)
            0x2D => true, // Insert
            0x2E => true, // Delete
            0x5B => true, // LWin
            0x5C => true, // RWin
            0x5D => true, // Apps (ContextMenu)
            0x6F => true, // NumPad Divide (/)
            0x90 => true, // NumLock
            0xA3 => true, // Right Ctrl
            0xA5 => true, // Right Alt (VK_RMENU)
            _ => key switch
            {
                Key.RightCtrl => true,
                Key.RightAlt => true,
                Key.RWin => true,
                Key.LWin => true,
                Key.Apps => true,
                Key.Up => true,
                Key.Down => true,
                Key.Left => true,
                Key.Right => true,
                Key.Insert => true,
                Key.Delete => true,
                Key.Home => true,
                Key.End => true,
                Key.PageUp => true,
                Key.PageDown => true,
                Key.PrintScreen => true,
                _ => false
            }
        };
    }

    private static string FormatKeyName(Key key, int virtualKey)
    {
        // 既存のHookManager実装と同じく、基本はKeyFromVirtualKey(vk).ToString()
        var directKey = (Key)KeyInterop.KeyFromVirtualKey(virtualKey);
        if (directKey != Key.None)
        {
            return directKey.ToString();
        }
        if (key != Key.None)
        {
            return key.ToString();
        }
        return $"VK_0x{virtualKey:X2}";
    }

    private static Key? ResolveAlias(string alias)
    {
        return alias.ToUpperInvariant() switch
        {
            "ENTER" => Key.Return,
            "RETURN" => Key.Return,
            "SPACE" => Key.Space,
            "SPACEBAR" => Key.Space,
            "ESC" => Key.Escape,
            "ESCAPE" => Key.Escape,
            "BACKSPACE" => Key.Back,
            "BACK" => Key.Back,
            "CTRL" => Key.LeftCtrl,
            "CONTROL" => Key.LeftCtrl,
            "LCTRL" => Key.LeftCtrl,
            "RCTRL" => Key.RightCtrl,
            "SHIFT" => Key.LeftShift,
            "LSHIFT" => Key.LeftShift,
            "RSHIFT" => Key.RightShift,
            "ALT" => Key.LeftAlt,
            "LALT" => Key.LeftAlt,
            "RALT" => Key.RightAlt,
            "WIN" => Key.LWin,
            "WINDOWS" => Key.LWin,
            "DEL" => Key.Delete,
            "INS" => Key.Insert,
            "PGUP" => Key.PageUp,
            "PGDN" => Key.PageDown,
            "UP" => Key.Up,
            "DOWN" => Key.Down,
            "LEFT" => Key.Left,
            "RIGHT" => Key.Right,
            "TAB" => Key.Tab,
            _ => null
        };
    }

    private static List<KeyOptionItem> BuildSupportedKeys()
    {
        var list = new List<KeyOptionItem>();

        void AddKey(Key key, string displayName)
        {
            int vk = KeyInterop.VirtualKeyFromKey(key);
            if (vk == 0) return;
            int scanCode = (int)NativeMethods.MapVirtualKey((uint)vk, NativeConstants.MAPVK_VK_TO_VSC);
            bool isExtended = IsExtendedKey(vk, key);
            string keyName = key.ToString();
            list.Add(new KeyOptionItem(key, displayName, keyName, vk, scanCode, isExtended));
        }

        // アルファベット A-Z
        for (char c = 'A'; c <= 'Z'; c++)
        {
            if (Enum.TryParse<Key>(c.ToString(), out var k))
            {
                AddKey(k, $"{c} キー");
            }
        }

        // 数字 0-9
        for (int i = 0; i <= 9; i++)
        {
            if (Enum.TryParse<Key>($"D{i}", out var k))
            {
                AddKey(k, $"{i} (数字キー)");
            }
        }

        // ファンクションキー F1-F12
        for (int i = 1; i <= 12; i++)
        {
            if (Enum.TryParse<Key>($"F{i}", out var k))
            {
                AddKey(k, $"F{i} (ファンクション)");
            }
        }

        // 特殊制御キー
        AddKey(Key.Return, "Enter (決定)");
        AddKey(Key.Space, "Space (空白)");
        AddKey(Key.Tab, "Tab (タブ)");
        AddKey(Key.Back, "Backspace (後退)");
        AddKey(Key.Escape, "Escape (ESC)");

        // 修飾キー
        AddKey(Key.LeftShift, "Shift (左)");
        AddKey(Key.RightShift, "Shift (右)");
        AddKey(Key.LeftCtrl, "Ctrl (左)");
        AddKey(Key.RightCtrl, "Ctrl (右)");
        AddKey(Key.LeftAlt, "Alt (左)");
        AddKey(Key.RightAlt, "Alt (右)");
        AddKey(Key.LWin, "Windows (左)");
        AddKey(Key.RWin, "Windows (右)");

        // カーソル・ナビゲーションキー
        AddKey(Key.Up, "↑ (上矢印)");
        AddKey(Key.Down, "↓ (下矢印)");
        AddKey(Key.Left, "← (左矢印)");
        AddKey(Key.Right, "→ (右矢印)");
        AddKey(Key.Insert, "Insert");
        AddKey(Key.Delete, "Delete (削除)");
        AddKey(Key.Home, "Home");
        AddKey(Key.End, "End");
        AddKey(Key.PageUp, "PageUp");
        AddKey(Key.PageDown, "PageDown");

        // テンキー
        for (int i = 0; i <= 9; i++)
        {
            if (Enum.TryParse<Key>($"NumPad{i}", out var k))
            {
                AddKey(k, $"テンキー {i}");
            }
        }
        AddKey(Key.Add, "テンキー +");
        AddKey(Key.Subtract, "テンキー -");
        AddKey(Key.Multiply, "テンキー *");
        AddKey(Key.Divide, "テンキー /");

        // よく使う記号
        AddKey(Key.OemMinus, "- (マイナス)");
        AddKey(Key.OemPlus, "+ (プラス / セミコロン)");
        AddKey(Key.OemComma, ", (カンマ)");
        AddKey(Key.OemPeriod, ". (ピリオド)");
        AddKey(Key.OemQuestion, "/ (スラッシュ / ？)");
        AddKey(Key.Oem1, ": (コロン)");
        AddKey(Key.OemOpenBrackets, "[ (角括弧開)");
        AddKey(Key.OemCloseBrackets, "] (角括弧閉)");
        AddKey(Key.OemBackslash, "\\ (バックスラッシュ / ￥)");

        return list;
    }
}
