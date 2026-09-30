using MacroTool.Models;

namespace MacroTool.Services.Recording;

public interface IMacroRecorder : IDisposable
{
    event Action<int>? EventCountUpdated;
    event Action<MacroScript>? RecordingCompleted;

    bool IsRecording { get; }
    void StartRecording();
    MacroScript StopRecording();
}
