using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Interop;
using MacroTool.Services.Interop;

namespace MacroTool.Services.Hotkeys;

public class GlobalHotkeyManager : IGlobalHotkeyManager
{
    private const int WM_HOTKEY = 0x0312;

    // 定義済みグローバル操作のホットキーID
    private const int IdStartRecording = 1001;
    private const int IdStopRecording = 1002;
    private const int IdStartPlayback = 1003;
    private const int IdPauseResumePlayback = 1004;
    private const int IdEmergencyStop = 1005;
    private const int BaseMacroId = 2000;

    private readonly object _lock = new();
    private IntPtr _hwnd = IntPtr.Zero;
    private HwndSource? _hwndSource;
    private bool _disposed;

    private GlobalHotkeySettings _settings = new();
    private readonly Dictionary<HotkeyActionType, HotkeyRegistrationStatus> _registrationStatuses = new();
    private readonly Dictionary<string, HotkeyRegistrationStatus> _macroRegistrationStatuses = new(StringComparer.OrdinalIgnoreCase);

    // ID -> (ActionType, MacroPath) のマッピング
    private readonly Dictionary<int, (HotkeyActionType Action, string? MacroPath)> _registeredIdMap = new();
    private int _nextMacroId = BaseMacroId;

    // ショートカット実行直後のキー誤記録防止用一時抑制テーブル (VK -> 有効期限)
    private readonly ConcurrentDictionary<int, DateTime> _suppressedKeys = new();

    public event Action<HotkeyActionType, string?>? HotkeyTriggered;

    public GlobalHotkeySettings Settings => _settings;

    public IReadOnlyDictionary<HotkeyActionType, HotkeyRegistrationStatus> RegistrationStatuses
    {
        get
        {
            lock (_lock)
            {
                return new Dictionary<HotkeyActionType, HotkeyRegistrationStatus>(_registrationStatuses);
            }
        }
    }

    public IReadOnlyDictionary<string, HotkeyRegistrationStatus> MacroRegistrationStatuses
    {
        get
        {
            lock (_lock)
            {
                return new Dictionary<string, HotkeyRegistrationStatus>(_macroRegistrationStatuses, StringComparer.OrdinalIgnoreCase);
            }
        }
    }

    public static string SettingsFilePath
    {
        get
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string dir = Path.Combine(appData, "MacroTool");
            try
            {
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                return Path.Combine(dir, "hotkeys.json");
            }
            catch
            {
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "hotkeys.json");
            }
        }
    }

    public GlobalHotkeyManager()
    {
        LoadSettings();
    }

    public void AttachWindow(IntPtr hwnd)
    {
        lock (_lock)
        {
            if (_hwnd != IntPtr.Zero || hwnd == IntPtr.Zero) return;

            _hwnd = hwnd;
            _hwndSource = HwndSource.FromHwnd(hwnd);
            _hwndSource?.AddHook(WndProc);

            RegisterAll();
        }
    }

    public void LoadSettings()
    {
        lock (_lock)
        {
            string path = SettingsFilePath;
            try
            {
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path);
                    var loaded = JsonSerializer.Deserialize<GlobalHotkeySettings>(json, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });
                    if (loaded != null)
                    {
                        _settings = loaded;
                        DiagnosticLogger.Log($"[GlobalHotkeyManager] Settings loaded successfully from {path}");
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Log($"[GlobalHotkeyManager] Failed to load settings from {path}: {ex.Message}");
            }

            // ロード失敗またはファイル未存在時は初期設定
            _settings = new GlobalHotkeySettings();
        }
    }

    public void SaveSettings()
    {
        lock (_lock)
        {
            string path = SettingsFilePath;
            try
            {
                string json = JsonSerializer.Serialize(_settings, new JsonSerializerOptions
                {
                    WriteIndented = true
                });
                File.WriteAllText(path, json);
                DiagnosticLogger.Log($"[GlobalHotkeyManager] Settings saved successfully to {path}");
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Log($"[GlobalHotkeyManager] Failed to save settings to {path}: {ex.Message}");
            }
        }
    }

    public void RegisterAll()
    {
        lock (_lock)
        {
            if (_hwnd == IntPtr.Zero) return;

            UnregisterAll();

            // グローバル操作の登録
            RegisterSingleAction(HotkeyActionType.StartRecording, IdStartRecording, _settings.StartRecording);
            RegisterSingleAction(HotkeyActionType.StopRecording, IdStopRecording, _settings.StopRecording);
            RegisterSingleAction(HotkeyActionType.StartPlayback, IdStartPlayback, _settings.StartPlayback);
            RegisterSingleAction(HotkeyActionType.PauseResumePlayback, IdPauseResumePlayback, _settings.PauseResumePlayback);
            RegisterSingleAction(HotkeyActionType.EmergencyStop, IdEmergencyStop, _settings.EmergencyStop);

            // 保存済みマクロ個別ショートカットの登録
            _nextMacroId = BaseMacroId;
            foreach (var kvp in _settings.MacroShortcuts)
            {
                string macroPath = kvp.Key;
                HotkeyDefinition hotkey = kvp.Value;
                if (!hotkey.IsEmpty)
                {
                    int id = _nextMacroId++;
                    bool ok = RegisterWin32Hotkey(id, hotkey);
                    if (ok)
                    {
                        _registeredIdMap[id] = (HotkeyActionType.PlaySpecificMacro, macroPath);
                        _macroRegistrationStatuses[macroPath] = HotkeyRegistrationStatus.Registered;
                    }
                    else
                    {
                        _macroRegistrationStatuses[macroPath] = HotkeyRegistrationStatus.Failed;
                    }
                }
                else
                {
                    _macroRegistrationStatuses[macroPath] = HotkeyRegistrationStatus.Unregistered;
                }
            }
        }
    }

    public void UnregisterAll()
    {
        lock (_lock)
        {
            if (_hwnd == IntPtr.Zero) return;

            foreach (var id in _registeredIdMap.Keys.ToList())
            {
                NativeMethods.UnregisterHotKey(_hwnd, id);
            }

            _registeredIdMap.Clear();
            _registrationStatuses.Clear();
            _macroRegistrationStatuses.Clear();
        }
    }

    public bool UpdateGlobalHotkey(HotkeyActionType actionType, HotkeyDefinition hotkey, out string errorMessage)
    {
        errorMessage = string.Empty;
        lock (_lock)
        {
            if (CheckConflict(hotkey, actionType, null, out string conflict))
            {
                errorMessage = $"このショートカットは既に使用されています ({conflict})。";
                return false;
            }

            switch (actionType)
            {
                case HotkeyActionType.StartRecording:
                    _settings.StartRecording = hotkey.Clone();
                    break;
                case HotkeyActionType.StopRecording:
                    _settings.StopRecording = hotkey.Clone();
                    break;
                case HotkeyActionType.StartPlayback:
                    _settings.StartPlayback = hotkey.Clone();
                    break;
                case HotkeyActionType.PauseResumePlayback:
                    _settings.PauseResumePlayback = hotkey.Clone();
                    break;
                case HotkeyActionType.EmergencyStop:
                    _settings.EmergencyStop = hotkey.Clone();
                    break;
            }

            SaveSettings();
            RegisterAll();

            if (_registrationStatuses.TryGetValue(actionType, out var status) && status == HotkeyRegistrationStatus.Failed)
            {
                errorMessage = "Windows側でショートカットを登録できませんでした。他のアプリケーションで使用されている可能性があります。";
                return false;
            }

            return true;
        }
    }

    public bool UpdateMacroHotkey(string macroFilePath, HotkeyDefinition? hotkey, out string errorMessage)
    {
        errorMessage = string.Empty;
        lock (_lock)
        {
            if (hotkey == null || hotkey.IsEmpty)
            {
                _settings.MacroShortcuts.Remove(macroFilePath);
                SaveSettings();
                RegisterAll();
                return true;
            }

            if (CheckConflict(hotkey, HotkeyActionType.PlaySpecificMacro, macroFilePath, out string conflict))
            {
                errorMessage = $"このショートカットは既に使用されています ({conflict})。";
                return false;
            }

            _settings.MacroShortcuts[macroFilePath] = hotkey.Clone();
            SaveSettings();
            RegisterAll();

            if (_macroRegistrationStatuses.TryGetValue(macroFilePath, out var status) && status == HotkeyRegistrationStatus.Failed)
            {
                errorMessage = "Windows側でショートカットを登録できませんでした。他のアプリケーションで使用されている可能性があります。";
                return false;
            }

            return true;
        }
    }

    public bool CheckConflict(HotkeyDefinition candidate, HotkeyActionType targetAction, string? targetMacroPath, out string conflictDescription)
    {
        conflictDescription = string.Empty;
        if (candidate.IsEmpty) return false;

        // 1. グローバル操作との照合
        if (targetAction != HotkeyActionType.StartRecording && candidate == _settings.StartRecording)
        {
            conflictDescription = "記録開始";
            return true;
        }
        if (targetAction != HotkeyActionType.StopRecording && candidate == _settings.StopRecording)
        {
            conflictDescription = "記録停止";
            return true;
        }
        if (targetAction != HotkeyActionType.StartPlayback && candidate == _settings.StartPlayback)
        {
            conflictDescription = "再生開始";
            return true;
        }
        if (targetAction != HotkeyActionType.PauseResumePlayback && candidate == _settings.PauseResumePlayback)
        {
            conflictDescription = "一時停止 / 再開";
            return true;
        }
        if (targetAction != HotkeyActionType.EmergencyStop && candidate == _settings.EmergencyStop)
        {
            conflictDescription = "緊急停止 (F12)";
            return true;
        }

        // 2. 他のマクロ個別ショートカットとの照合
        foreach (var kvp in _settings.MacroShortcuts)
        {
            if (string.Equals(kvp.Key, targetMacroPath, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (candidate == kvp.Value)
            {
                string title = Path.GetFileNameWithoutExtension(kvp.Key);
                conflictDescription = $"マクロ「{title}」";
                return true;
            }
        }

        return false;
    }

    public bool IsKeySuppressed(int virtualKey)
    {
        if (_suppressedKeys.TryGetValue(virtualKey, out var expireTime))
        {
            if (DateTime.UtcNow < expireTime)
            {
                return true;
            }
            _suppressedKeys.TryRemove(virtualKey, out _);
        }
        return false;
    }

    private void RegisterSingleAction(HotkeyActionType action, int id, HotkeyDefinition hotkey)
    {
        if (hotkey.IsEmpty)
        {
            _registrationStatuses[action] = HotkeyRegistrationStatus.Unregistered;
            return;
        }

        bool ok = RegisterWin32Hotkey(id, hotkey);
        if (ok)
        {
            _registeredIdMap[id] = (action, null);
            _registrationStatuses[action] = HotkeyRegistrationStatus.Registered;
            DiagnosticLogger.Log($"[GlobalHotkeyManager] Registered hotkey {hotkey.DisplayString} for action {action} (ID={id})");
        }
        else
        {
            int err = Marshal.GetLastWin32Error();
            _registrationStatuses[action] = HotkeyRegistrationStatus.Failed;
            DiagnosticLogger.Log($"[GlobalHotkeyManager] Failed to register hotkey {hotkey.DisplayString} for action {action} (err={err})");
        }
    }

    private bool RegisterWin32Hotkey(int id, HotkeyDefinition hotkey)
    {
        if (_hwnd == IntPtr.Zero || hotkey.IsEmpty) return false;

        uint fsModifiers = 0;
        if ((hotkey.Modifiers & HotkeyModifiers.Alt) != 0) fsModifiers |= NativeConstants.MOD_ALT;
        if ((hotkey.Modifiers & HotkeyModifiers.Control) != 0) fsModifiers |= NativeConstants.MOD_CONTROL;
        if ((hotkey.Modifiers & HotkeyModifiers.Shift) != 0) fsModifiers |= NativeConstants.MOD_SHIFT;
        if ((hotkey.Modifiers & HotkeyModifiers.Win) != 0) fsModifiers |= NativeConstants.MOD_WIN;

        // キーリピートによる連続発火を防止
        fsModifiers |= NativeConstants.MOD_NOREPEAT;

        return NativeMethods.RegisterHotKey(_hwnd, id, fsModifiers, (uint)hotkey.VirtualKey);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (_registeredIdMap.TryGetValue(id, out var info))
            {
                handled = true;
                DiagnosticLogger.Log($"[GlobalHotkeyManager] WM_HOTKEY received for ID={id}, Action={info.Action}, MacroPath={info.MacroPath}");

                // ショートカット構成キーの誤記録を防止するため、一定時間(350ms)抑制対象に登録
                SuppressTriggerKeys(info.Action);

                HotkeyTriggered?.Invoke(info.Action, info.MacroPath);
            }
        }
        return IntPtr.Zero;
    }

    private void SuppressTriggerKeys(HotkeyActionType action)
    {
        var expire = DateTime.UtcNow.AddMilliseconds(350);

        HotkeyDefinition? def = action switch
        {
            HotkeyActionType.StartRecording => _settings.StartRecording,
            HotkeyActionType.StopRecording => _settings.StopRecording,
            HotkeyActionType.StartPlayback => _settings.StartPlayback,
            HotkeyActionType.PauseResumePlayback => _settings.PauseResumePlayback,
            HotkeyActionType.EmergencyStop => _settings.EmergencyStop,
            _ => null
        };

        if (def != null && !def.IsEmpty)
        {
            _suppressedKeys[def.VirtualKey] = expire;
            if ((def.Modifiers & HotkeyModifiers.Control) != 0)
            {
                _suppressedKeys[0x11] = expire; // VK_CONTROL
                _suppressedKeys[0xA2] = expire; // VK_LCONTROL
                _suppressedKeys[0xA3] = expire; // VK_RCONTROL
            }
            if ((def.Modifiers & HotkeyModifiers.Alt) != 0)
            {
                _suppressedKeys[0x12] = expire; // VK_MENU
                _suppressedKeys[0xA4] = expire; // VK_LMENU
                _suppressedKeys[0xA5] = expire; // VK_RMENU
            }
            if ((def.Modifiers & HotkeyModifiers.Shift) != 0)
            {
                _suppressedKeys[0x10] = expire; // VK_SHIFT
                _suppressedKeys[0xA0] = expire; // VK_LSHIFT
                _suppressedKeys[0xA1] = expire; // VK_RSHIFT
            }
            if ((def.Modifiers & HotkeyModifiers.Win) != 0)
            {
                _suppressedKeys[0x5B] = expire; // VK_LWIN
                _suppressedKeys[0x5C] = expire; // VK_RWIN
            }
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            UnregisterAll();
            _hwndSource?.RemoveHook(WndProc);
            _hwndSource = null;
            _hwnd = IntPtr.Zero;
            _disposed = true;
        }
    }
}
