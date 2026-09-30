using MacroTool.Models;

namespace MacroTool.Services.Storage;

/// <summary>
/// 現在メモリ上にロード・記録されたマクロスクリプトを保持・管理するサービス
/// </summary>
public class MacroSession
{
    private MacroScript? _currentScript;
    private string? _currentFilePath;

    public event Action<MacroScript?>? CurrentScriptChanged;
    public event Action<string?>? CurrentFilePathChanged;

    public MacroScript? CurrentScript
    {
        get => _currentScript;
        set
        {
            if (_currentScript != value)
            {
                _currentScript = value;
                CurrentScriptChanged?.Invoke(_currentScript);
            }
        }
    }

    public string? CurrentFilePath
    {
        get => _currentFilePath;
        set
        {
            if (_currentFilePath != value)
            {
                _currentFilePath = value;
                CurrentFilePathChanged?.Invoke(_currentFilePath);
            }
        }
    }

    public bool HasScript => _currentScript != null && _currentScript.Events.Count > 0;

    public void Clear()
    {
        CurrentScript = null;
        CurrentFilePath = null;
    }
}
