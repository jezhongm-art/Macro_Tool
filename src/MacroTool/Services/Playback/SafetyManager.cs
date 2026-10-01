using MacroTool.Models;
using MacroTool.Services.Interop;

namespace MacroTool.Services.Playback;

public interface ISafetyManager
{
    void TrackEvent(MacroEvent macroEvent);
    void ReleaseAllHeldInputs();
    void Reset();
    IReadOnlyCollection<MouseButton> GetHeldMouseButtons();
    IReadOnlyCollection<int> GetHeldKeys();
}

public class SafetyManager : ISafetyManager
{
    private readonly IInputSimulator _inputSimulator;
    private readonly HashSet<int> _pressedKeys = new();
    private readonly HashSet<MouseButton> _pressedMouseButtons = new();
    private readonly object _lock = new();

    public SafetyManager(IInputSimulator inputSimulator)
    {
        _inputSimulator = inputSimulator ?? throw new ArgumentNullException(nameof(inputSimulator));
    }

    public void TrackEvent(MacroEvent macroEvent)
    {
        lock (_lock)
        {
            // キーボードイベントの押下追跡
            if (macroEvent.Keyboard != null)
            {
                if (macroEvent.Type == MacroEventType.KeyDown)
                {
                    _pressedKeys.Add(macroEvent.Keyboard.VirtualKey);
                }
                else if (macroEvent.Type == MacroEventType.KeyUp)
                {
                    _pressedKeys.Remove(macroEvent.Keyboard.VirtualKey);
                }
            }

            // マウスボタンイベントの押下追跡
            if (macroEvent.Mouse != null)
            {
                if (macroEvent.Type == MacroEventType.MouseDown)
                {
                    _pressedMouseButtons.Add(macroEvent.Mouse.Button);
                }
                else if (macroEvent.Type == MacroEventType.MouseUp)
                {
                    _pressedMouseButtons.Remove(macroEvent.Mouse.Button);
                }
            }
        }
    }

    public void ReleaseAllHeldInputs()
    {
        int[] keysToRelease;
        MouseButton[] mouseButtonsToRelease;
        lock (_lock)
        {
            keysToRelease = _pressedKeys.ToArray();
            _pressedKeys.Clear();
            mouseButtonsToRelease = _pressedMouseButtons.ToArray();
            _pressedMouseButtons.Clear();
        }

        // 実際に押下中（Held）のキーおよびマウスボタンのみを安全解放
        _inputSimulator.ReleaseAllHeldInputs(keysToRelease, mouseButtonsToRelease);
    }

    public void Reset()
    {
        lock (_lock)
        {
            _pressedKeys.Clear();
            _pressedMouseButtons.Clear();
        }
    }

    public IReadOnlyCollection<MouseButton> GetHeldMouseButtons()
    {
        lock (_lock)
        {
            return _pressedMouseButtons.ToArray();
        }
    }

    public IReadOnlyCollection<int> GetHeldKeys()
    {
        lock (_lock)
        {
            return _pressedKeys.ToArray();
        }
    }
}
