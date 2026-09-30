using System.Runtime.InteropServices;
using MacroTool.Models;

namespace MacroTool.Services.Interop;

public interface IInputSimulator
{
    void SendMouseMove(int x, int y);
    void SendMouseButton(MouseButton button, bool isDown, int x, int y);
    void SendMouseWheel(int x, int y, int wheelDelta);
    void SendKeyboard(int virtualKey, int scanCode, bool isExtendedKey, bool isDown);
    void ReleaseAllHeldInputs(IEnumerable<int>? pressedKeys = null);
}

public class InputSimulator : IInputSimulator
{
    private static readonly int InputSize = Marshal.SizeOf<NativeStructs.INPUT>();

    /// <summary>
    /// マウスカーソルを絶対座標 (x, y) に移動
    /// </summary>
    public void SendMouseMove(int x, int y)
    {
        var (normX, normY) = ToNormalizedVirtualCoords(x, y);

        var input = new NativeStructs.INPUT
        {
            type = NativeConstants.INPUT_MOUSE,
            u = new NativeStructs.InputUnion
            {
                mi = new NativeStructs.MOUSEINPUT
                {
                    dx = normX,
                    dy = normY,
                    mouseData = 0,
                    dwFlags = NativeConstants.MOUSEEVENTF_MOVE | NativeConstants.MOUSEEVENTF_ABSOLUTE | NativeConstants.MOUSEEVENTF_VIRTUALDESK,
                    time = 0,
                    dwExtraInfo = NativeConstants.SYNTHETIC_INPUT_MARKER
                }
            }
        };

        NativeMethods.SendInput(1, [input], InputSize);
    }

    /// <summary>
    /// マウスボタンの Down または Up
    /// </summary>
    public void SendMouseButton(MouseButton button, bool isDown, int x, int y)
    {
        var (normX, normY) = ToNormalizedVirtualCoords(x, y);
        uint flags = NativeConstants.MOUSEEVENTF_ABSOLUTE | NativeConstants.MOUSEEVENTF_VIRTUALDESK;
        uint mouseData = 0;

        switch (button)
        {
            case MouseButton.Left:
                flags |= isDown ? NativeConstants.MOUSEEVENTF_LEFTDOWN : NativeConstants.MOUSEEVENTF_LEFTUP;
                break;
            case MouseButton.Right:
                flags |= isDown ? NativeConstants.MOUSEEVENTF_RIGHTDOWN : NativeConstants.MOUSEEVENTF_RIGHTUP;
                break;
            case MouseButton.Middle:
                flags |= isDown ? NativeConstants.MOUSEEVENTF_MIDDLEDOWN : NativeConstants.MOUSEEVENTF_MIDDLEUP;
                break;
            case MouseButton.XButton1:
                flags |= isDown ? NativeConstants.MOUSEEVENTF_XDOWN : NativeConstants.MOUSEEVENTF_XUP;
                mouseData = NativeConstants.XBUTTON1;
                break;
            case MouseButton.XButton2:
                flags |= isDown ? NativeConstants.MOUSEEVENTF_XDOWN : NativeConstants.MOUSEEVENTF_XUP;
                mouseData = NativeConstants.XBUTTON2;
                break;
            default:
                return;
        }

        var input = new NativeStructs.INPUT
        {
            type = NativeConstants.INPUT_MOUSE,
            u = new NativeStructs.InputUnion
            {
                mi = new NativeStructs.MOUSEINPUT
                {
                    dx = normX,
                    dy = normY,
                    mouseData = mouseData,
                    dwFlags = flags,
                    time = 0,
                    dwExtraInfo = NativeConstants.SYNTHETIC_INPUT_MARKER
                }
            }
        };

        NativeMethods.SendInput(1, [input], InputSize);
    }

    /// <summary>
    /// マウスホイールスクロール
    /// </summary>
    public void SendMouseWheel(int x, int y, int wheelDelta)
    {
        var (normX, normY) = ToNormalizedVirtualCoords(x, y);

        var input = new NativeStructs.INPUT
        {
            type = NativeConstants.INPUT_MOUSE,
            u = new NativeStructs.InputUnion
            {
                mi = new NativeStructs.MOUSEINPUT
                {
                    dx = normX,
                    dy = normY,
                    mouseData = (uint)wheelDelta,
                    dwFlags = NativeConstants.MOUSEEVENTF_WHEEL | NativeConstants.MOUSEEVENTF_ABSOLUTE | NativeConstants.MOUSEEVENTF_VIRTUALDESK,
                    time = 0,
                    dwExtraInfo = NativeConstants.SYNTHETIC_INPUT_MARKER
                }
            }
        };

        NativeMethods.SendInput(1, [input], InputSize);
    }

    /// <summary>
    /// キーボードイベントの送信
    /// </summary>
    public void SendKeyboard(int virtualKey, int scanCode, bool isExtendedKey, bool isDown)
    {
        uint flags = 0;
        if (!isDown)
        {
            flags |= NativeConstants.KEYEVENTF_KEYUP;
        }
        if (isExtendedKey)
        {
            flags |= NativeConstants.KEYEVENTF_EXTENDEDKEY;
        }

        // スキャンコードが 0 の場合は仮想キーからマッピング
        ushort sCode = (ushort)scanCode;
        if (sCode == 0 && virtualKey != 0)
        {
            sCode = (ushort)NativeMethods.MapVirtualKey((uint)virtualKey, NativeConstants.MAPVK_VK_TO_VSC);
        }

        var input = new NativeStructs.INPUT
        {
            type = NativeConstants.INPUT_KEYBOARD,
            u = new NativeStructs.InputUnion
            {
                ki = new NativeStructs.KEYBDINPUT
                {
                    wVk = (ushort)virtualKey,
                    wScan = sCode,
                    dwFlags = flags,
                    time = 0,
                    dwExtraInfo = NativeConstants.SYNTHETIC_INPUT_MARKER
                }
            }
        };

        NativeMethods.SendInput(1, [input], InputSize);
    }

    /// <summary>
    /// 押しっぱなしになっている可能性のあるすべてのマウスボタン・修飾キー・押下キーを強制解放する
    /// </summary>
    public void ReleaseAllHeldInputs(IEnumerable<int>? pressedKeys = null)
    {
        var inputs = new List<NativeStructs.INPUT>();

        // 1. マウス全ボタンの Up
        uint[] mouseUpFlags = [
            NativeConstants.MOUSEEVENTF_LEFTUP,
            NativeConstants.MOUSEEVENTF_RIGHTUP,
            NativeConstants.MOUSEEVENTF_MIDDLEUP
        ];
        foreach (var flag in mouseUpFlags)
        {
            inputs.Add(new NativeStructs.INPUT
            {
                type = NativeConstants.INPUT_MOUSE,
                u = new NativeStructs.InputUnion
                {
                    mi = new NativeStructs.MOUSEINPUT
                    {
                        dwFlags = flag,
                        dwExtraInfo = NativeConstants.SYNTHETIC_INPUT_MARKER
                    }
                }
            });
        }

        // 2. 修飾キーの強制Up
        int[] modifiers = [
            NativeConstants.VK_LCONTROL, NativeConstants.VK_RCONTROL,
            NativeConstants.VK_LSHIFT,   NativeConstants.VK_RSHIFT,
            NativeConstants.VK_LMENU,    NativeConstants.VK_RMENU, // Alt
            NativeConstants.VK_LWIN,     NativeConstants.VK_RWIN
        ];
        foreach (var vk in modifiers)
        {
            inputs.Add(CreateKeyboardUpInput(vk));
        }

        // 3. 追跡対象の押下キーの強制Up
        if (pressedKeys != null)
        {
            foreach (var vk in pressedKeys)
            {
                inputs.Add(CreateKeyboardUpInput(vk));
            }
        }

        if (inputs.Count > 0)
        {
            NativeMethods.SendInput((uint)inputs.Count, inputs.ToArray(), InputSize);
        }
    }

    private static NativeStructs.INPUT CreateKeyboardUpInput(int vk)
    {
        ushort scan = (ushort)NativeMethods.MapVirtualKey((uint)vk, NativeConstants.MAPVK_VK_TO_VSC);
        return new NativeStructs.INPUT
        {
            type = NativeConstants.INPUT_KEYBOARD,
            u = new NativeStructs.InputUnion
            {
                ki = new NativeStructs.KEYBDINPUT
                {
                    wVk = (ushort)vk,
                    wScan = scan,
                    dwFlags = NativeConstants.KEYEVENTF_KEYUP,
                    dwExtraInfo = NativeConstants.SYNTHETIC_INPUT_MARKER
                }
            }
        };
    }

    /// <summary>
    /// マルチモニター全域（負の座標を含む）を 0 〜 65535 に正規化する
    /// </summary>
    public static (int normX, int normY) ToNormalizedVirtualCoords(int pixelX, int pixelY)
    {
        int vLeft = NativeMethods.GetSystemMetrics(NativeConstants.SM_XVIRTUALSCREEN);
        int vTop = NativeMethods.GetSystemMetrics(NativeConstants.SM_YVIRTUALSCREEN);
        int vWidth = NativeMethods.GetSystemMetrics(NativeConstants.SM_CXVIRTUALSCREEN);
        int vHeight = NativeMethods.GetSystemMetrics(NativeConstants.SM_CYVIRTUALSCREEN);

        if (vWidth <= 1) vWidth = 1920;
        if (vHeight <= 1) vHeight = 1080;

        int normX = (int)Math.Round((double)(pixelX - vLeft) * 65535.0 / (vWidth - 1));
        int normY = (int)Math.Round((double)(pixelY - vTop) * 65535.0 / (vHeight - 1));

        normX = Math.Clamp(normX, 0, 65535);
        normY = Math.Clamp(normY, 0, 65535);

        return (normX, normY);
    }
}
