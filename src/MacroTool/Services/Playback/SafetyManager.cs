using MacroTool.Models;
using MacroTool.Services.Interop;

namespace MacroTool.Services.Playback;

public interface ISafetyManager
{
    void TrackEvent(MacroEvent macroEvent);
    void ReleaseAllHeldInputs();
    void Reset();
}

public class SafetyManager : ISafetyManager
{
    private readonly IInputSimulator _inputSimulator;
    private readonly HashSet<int> _pressedKeys = new();
    private readonly object _lock = new();

    public SafetyManager(IInputSimulator inputSimulator)
    {
        _inputSimulator = inputSimulator ?? throw new ArgumentNullException(nameof(inputSimulator));
    }

    public void TrackEvent(MacroEvent macroEvent)
    {
        if (macroEvent.Keyboard == null) return;

        lock (_lock)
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
    }

    public void ReleaseAllHeldInputs()
    {
        int[] keysToRelease;
        lock (_lock)
        {
            keysToRelease = _pressedKeys.ToArray();
            _pressedKeys.Clear();
        }

        // 全ボタン・全修飾キーおよび追跡中のキーを解放
        _inputSimulator.ReleaseAllHeldInputs(keysToRelease);
    }

    public void Reset()
    {
        lock (_lock)
        {
            _pressedKeys.Clear();
        }
    }
}
