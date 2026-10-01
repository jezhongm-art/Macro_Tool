using MacroTool.Common;
using MacroTool.Models;

namespace MacroTool.ViewModels;

/// <summary>
/// イベント一覧表示用アイテムViewModel
/// </summary>
public class MacroEventItemViewModel : ObservableObject
{
    private int _index;
    private long _waitMs;
    private long _timeOffsetMs;

    public MacroEvent Model { get; }

    public int Index
    {
        get => _index;
        set => SetProperty(ref _index, value);
    }

    public long WaitMs
    {
        get => _waitMs;
        set => SetProperty(ref _waitMs, value);
    }

    public long TimeOffsetMs
    {
        get => _timeOffsetMs;
        set => SetProperty(ref _timeOffsetMs, value);
    }

    public MacroEventType RawType => Model.Type;

    public string EventTypeDisplay { get; }

    public string KeyOrButtonDisplay { get; }

    public int? X { get; }
    public int? Y { get; }

    public string DetailsDisplay { get; }

    public MacroEventItemViewModel(MacroEvent model, int index, long waitMs)
    {
        Model = model ?? throw new ArgumentNullException(nameof(model));
        _index = index;
        _waitMs = waitMs;
        _timeOffsetMs = model.TimeOffsetMs;

        // イベント種別の日本語化
        EventTypeDisplay = model.Type switch
        {
            MacroEventType.MouseMove => "マウス移動",
            MacroEventType.MouseDown => $"{GetButtonName(model.Mouse?.Button)} 押下",
            MacroEventType.MouseUp => $"{GetButtonName(model.Mouse?.Button)} 解放",
            MacroEventType.MouseWheel => "マウスホイール",
            MacroEventType.KeyDown => "キー押下",
            MacroEventType.KeyUp => "キー解放",
            _ => model.Type.ToString()
        };

        // キーまたはボタンの表示
        if (model.Keyboard != null)
        {
            KeyOrButtonDisplay = !string.IsNullOrWhiteSpace(model.Keyboard.KeyName)
                ? model.Keyboard.KeyName
                : $"VK_0x{model.Keyboard.VirtualKey:X2}";
            X = null;
            Y = null;
            DetailsDisplay = $"ScanCode: {model.Keyboard.ScanCode}{(model.Keyboard.IsExtendedKey ? " (Ext)" : "")}";
        }
        else if (model.Mouse != null)
        {
            if (model.Type == MacroEventType.MouseWheel)
            {
                KeyOrButtonDisplay = model.Mouse.WheelDelta > 0 ? "上スクロール" : "下スクロール";
                X = model.Mouse.X;
                Y = model.Mouse.Y;
                DetailsDisplay = $"Delta: {model.Mouse.WheelDelta}";
            }
            else if (model.Type == MacroEventType.MouseMove)
            {
                KeyOrButtonDisplay = string.Empty;
                X = model.Mouse.X;
                Y = model.Mouse.Y;
                DetailsDisplay = string.Empty;
            }
            else
            {
                KeyOrButtonDisplay = GetButtonName(model.Mouse.Button);
                X = model.Mouse.X;
                Y = model.Mouse.Y;
                DetailsDisplay = string.Empty;
            }
        }
        else
        {
            KeyOrButtonDisplay = string.Empty;
            X = null;
            Y = null;
            DetailsDisplay = string.Empty;
        }
    }

    private static string GetButtonName(MouseButton? button)
    {
        return button switch
        {
            MouseButton.Left => "左ボタン",
            MouseButton.Right => "右ボタン",
            MouseButton.Middle => "中ボタン",
            MouseButton.XButton1 => "サイド1",
            MouseButton.XButton2 => "サイド2",
            _ => button?.ToString() ?? string.Empty
        };
    }
}
