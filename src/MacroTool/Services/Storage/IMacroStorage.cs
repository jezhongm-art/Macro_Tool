using MacroTool.Models;

namespace MacroTool.Services.Storage;

public interface IMacroStorage
{
    Task SaveToFileAsync(MacroScript script, string filePath, CancellationToken ct = default);
    Task<MacroScript> LoadFromFileAsync(string filePath, CancellationToken ct = default);
    string Serialize(MacroScript script);
    MacroScript Deserialize(string json);
}
