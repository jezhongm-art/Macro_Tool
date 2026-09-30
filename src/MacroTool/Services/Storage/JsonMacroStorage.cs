using System.IO;
using System.Text.Json;
using MacroTool.Models;

namespace MacroTool.Services.Storage;

public class JsonMacroStorage : IMacroStorage
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    public async Task SaveToFileAsync(MacroScript script, string filePath, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        string directory = Path.GetDirectoryName(filePath) ?? string.Empty;
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string json = Serialize(script);
        await File.WriteAllTextAsync(filePath, json, ct).ConfigureAwait(false);
    }

    public async Task<MacroScript> LoadFromFileAsync(string filePath, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException($"マクロファイルが見つかりません: {filePath}", filePath);
        }

        string json = await File.ReadAllTextAsync(filePath, ct).ConfigureAwait(false);
        return Deserialize(json);
    }

    public string Serialize(MacroScript script)
    {
        ArgumentNullException.ThrowIfNull(script);
        return JsonSerializer.Serialize(script, JsonOptions);
    }

    public MacroScript Deserialize(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);

        var script = JsonSerializer.Deserialize<MacroScript>(json, JsonOptions);
        if (script == null)
        {
            throw new JsonException("マクロファイルのパースに失敗しました。JSONの構造が不正です。");
        }

        if (string.IsNullOrWhiteSpace(script.SchemaVersion))
        {
            throw new InvalidDataException("マクロファイルに schemaVersion が存在しません。");
        }

        return script;
    }
}
