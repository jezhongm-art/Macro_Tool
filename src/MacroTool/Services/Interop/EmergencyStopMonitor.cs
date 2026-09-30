using System.Windows.Interop;
using MacroTool.Services.Interop;

namespace MacroTool.Services.Interop;

public interface IEmergencyStopMonitor : IDisposable
{
    event Action? EmergencyStopTriggered;
    void AttachWindow(IntPtr hwnd);
    void StartMonitoring();
    void StopMonitoring();
}

public class EmergencyStopMonitor : IEmergencyStopMonitor
{
    private const int HotKeyId = 9001;
    private readonly IHookManager _hookManager;
    private IntPtr _hwnd = IntPtr.Zero;
    private HwndSource? _hwndSource;
    private bool _isHotKeyRegistered;
    private bool _isMonitoring;
    private bool _disposed;

    public event Action? EmergencyStopTriggered;

    public EmergencyStopMonitor(IHookManager hookManager)
    {
        _hookManager = hookManager ?? throw new ArgumentNullException(nameof(hookManager));
        _hookManager.EmergencyStopRequested += OnHookEmergencyStop;
    }

    public void AttachWindow(IntPtr hwnd)
    {
        if (_hwnd != IntPtr.Zero) return;

        _hwnd = hwnd;
        _hwndSource = HwndSource.FromHwnd(hwnd);
        _hwndSource?.AddHook(WndProc);
    }

    public void StartMonitoring()
    {
        if (_isMonitoring) return;
        _isMonitoring = true;

        // 1. RegisterHotKey によるOSレベル登録 (F12, MOD_NOREPEAT)
        if (_hwnd != IntPtr.Zero && !_isHotKeyRegistered)
        {
            _isHotKeyRegistered = NativeMethods.RegisterHotKey(
                _hwnd,
                HotKeyId,
                NativeConstants.MOD_NOREPEAT,
                NativeConstants.VK_F12
            );
        }

        // 2. 再生中専用のキーボード低レベルフックによる多重監視
        _hookManager.StartHooks(captureMouse: false, captureKeyboard: false, monitorEmergencyKey: true);
    }

    public void StopMonitoring()
    {
        if (!_isMonitoring) return;
        _isMonitoring = false;

        if (_isHotKeyRegistered && _hwnd != IntPtr.Zero)
        {
            NativeMethods.UnregisterHotKey(_hwnd, HotKeyId);
            _isHotKeyRegistered = false;
        }

        _hookManager.StopHooks();
    }

    private void OnHookEmergencyStop()
    {
        if (_isMonitoring)
        {
            EmergencyStopTriggered?.Invoke();
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_HOTKEY = 0x0312;
        if (msg == WM_HOTKEY && wParam.ToInt32() == HotKeyId)
        {
            handled = true;
            if (_isMonitoring)
            {
                EmergencyStopTriggered?.Invoke();
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            StopMonitoring();
            _hwndSource?.RemoveHook(WndProc);
            _hookManager.EmergencyStopRequested -= OnHookEmergencyStop;
            _disposed = true;
        }
    }
}
