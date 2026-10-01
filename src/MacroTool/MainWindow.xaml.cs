using System.Windows;
using System.Windows.Interop;
using MacroTool.Services;
using MacroTool.Services.Interop;
using MacroTool.Services.Playback;
using MacroTool.Services.Recording;
using MacroTool.Services.Storage;
using MacroTool.ViewModels;

namespace MacroTool;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly MacroEngine _engine;

    public MainWindow()
    {
        InitializeComponent();

        // サービス群のインスタンス化 (DI構築)
        var hookManager = new HookManager();
        var windowFilter = new WindowFilter();
        var hotkeyManager = new Services.Hotkeys.GlobalHotkeyManager();
        var inputSimulator = new InputSimulator();
        var safetyManager = new SafetyManager(inputSimulator);
        var recorder = new MacroRecorder(hookManager, windowFilter, hotkeyManager);
        var player = new MacroPlayer(inputSimulator, safetyManager);
        var storage = new JsonMacroStorage();
        var session = new MacroSession();
        var emergencyStopMonitor = new EmergencyStopMonitor(hookManager);

        _engine = new MacroEngine(recorder, player, storage, session, emergencyStopMonitor, windowFilter, hotkeyManager);
        _viewModel = new MainViewModel(_engine);

        DataContext = _viewModel;

        SourceInitialized += OnSourceInitialized;
        Closing += OnClosing;
        PreviewKeyDown += OnPreviewKeyDown;
    }

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (_viewModel.IsCapturingKey)
        {
            var key = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
            _viewModel.CaptureKey(key, System.Windows.Input.Keyboard.Modifiers);
            e.Handled = true;
        }
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var helper = new WindowInteropHelper(this);
        IntPtr hwnd = helper.Handle;
        _engine.SetWindowHandle(hwnd);
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _viewModel.Dispose();
    }
}