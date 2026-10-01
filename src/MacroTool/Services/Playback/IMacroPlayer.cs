using MacroTool.Models;

namespace MacroTool.Services.Playback;

public interface IMacroPlayer : IDisposable
{
    event Action<int, int>? PlaybackProgressChanged; // (currentEventIndex, totalEvents)
    event Action<int>? LoopIterationChanged;         // (currentLoop)
    event Action? PlaybackCompleted;
    event Action? PlaybackCancelled;

    bool IsPlaying { get; }
    bool IsPaused { get; }
    int CurrentLoop { get; }
    Task PlayAsync(MacroScript script, PlaybackSettings settings, CancellationToken ct);
    void Pause();
    void Resume();
    void Stop();
}
