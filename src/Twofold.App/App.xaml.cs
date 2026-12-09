using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Twofold.App.Services;
using Twofold.App.ViewModels;
using Twofold.App.Views;
using Twofold.Infrastructure;
using Twofold.Infrastructure.Storage;

namespace Twofold.App;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;
    private SingleInstanceService? _singleInstance;
    private TrayIconManager? _trayIcon;
    private DispatcherTimer? _otpTimer;
    private MainWindow? _mainWindow;
    private CompactPopupWindow? _compactPopup;
    private bool _isExplicitExit;
    private bool _cleanedUp;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            try
            {
                string logDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Twofold");
                Directory.CreateDirectory(logDir);
                File.AppendAllText(
                    Path.Combine(logDir, "startup-error.log"),
                    $"[{DateTimeOffset.Now:O}] {e.Message}\n{e.Exception}\n\n");
            }
            catch { }
        };
    }

    public static new App Current => (App)Application.Current;
    public IServiceProvider Services => _serviceProvider ?? throw new InvalidOperationException("Services not initialized.");
    public MainViewModel MainViewModel => Services.GetRequiredService<MainViewModel>();

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        _singleInstance = new SingleInstanceService();
        if (!_singleInstance.IsPrimaryInstance)
        {
            SingleInstanceService.SignalPrimaryInstance();
            Exit();
            return;
        }

        var services = new ServiceCollection();
        services.AddTwofoldInfrastructure();
        services.AddSingleton<MainViewModel>();
        _serviceProvider = services.BuildServiceProvider();

        var dispatcher = DispatcherQueue.GetForCurrentThread();
        _singleInstance.ActivationRequested += () =>
        {
            dispatcher.TryEnqueue(ShowDashboard);
        };
        _singleInstance.StartListening();

        string iconPath = ResolveTrayIconPath();
        _trayIcon = new TrayIconManager(iconPath);
        _trayIcon.OpenDashboardRequested += () => dispatcher.TryEnqueue(ShowDashboard);
        _trayIcon.ToggleCompactPopupRequested += () => dispatcher.TryEnqueue(ToggleCompactPopup);
        _trayIcon.ExitRequested += () => dispatcher.TryEnqueue(ExitApplication);

        var vm = MainViewModel;
        vm.ThemeChanged += ApplyTheme;
        await vm.InitializeAsync();

        _otpTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _otpTimer.Tick += (_, _) => vm.Tick();
        _otpTimer.Start();

        _mainWindow = new MainWindow(vm);
        _mainWindow.Closed += MainWindow_Closed;
        ApplyTheme(vm.Settings.Theme);

        bool startMinimized = Environment.GetCommandLineArgs()
            .Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));

        if (!startMinimized)
        {
            _mainWindow.Activate();
        }
    }

    private static string ResolveTrayIconPath()
    {
        bool lightTaskbar = false;
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("SystemUsesLightTheme") is int val && val == 1)
                lightTaskbar = true;
        }
        catch { }

        string trayName = lightTaskbar ? "TrayIcon-Black.ico" : "TrayIcon-White.ico";
        string trayPath = Path.Combine(AppContext.BaseDirectory, "Assets", trayName);
        if (File.Exists(trayPath))
            return trayPath;

        return Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
    }

    public void ShowDashboard()
    {
        if (_mainWindow is null)
            return;

        _compactPopup?.HidePopup();
        _mainWindow.AppWindow.Show();
        _mainWindow.Activate();
        SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(_mainWindow));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private void ToggleCompactPopup()
    {
        if (_compactPopup is null)
        {
            _compactPopup = new CompactPopupWindow(MainViewModel, ShowDashboard);
            ApplyTheme(MainViewModel.Settings.Theme);
        }

        _compactPopup.ToggleNearTray();
    }

    public void ApplyTheme(AppThemeMode mode)
    {
        ElementTheme theme = mode switch
        {
            AppThemeMode.Light => ElementTheme.Light,
            AppThemeMode.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default
        };

        if (_mainWindow?.Content is FrameworkElement mainRoot)
            mainRoot.RequestedTheme = theme;

        if (_compactPopup?.Content is FrameworkElement popupRoot)
            popupRoot.RequestedTheme = theme;
    }

    private void MainWindow_Closed(object sender, WindowEventArgs args)
    {
        if (!_isExplicitExit && MainViewModel.Settings.MinimizeToTray)
        {
            args.Handled = true;
            _mainWindow?.AppWindow.Hide();
            return;
        }

        CleanupAndExit();
    }

    public void ExitApplication()
    {
        _isExplicitExit = true;
        CleanupAndExit();
        Exit();
        Environment.Exit(0);
    }

    private void CleanupAndExit()
    {
        if (_cleanedUp)
            return;
        _cleanedUp = true;

        _otpTimer?.Stop();
        _trayIcon?.Dispose();
        _singleInstance?.Dispose();
        try { _compactPopup?.Close(); } catch { }
        try { _mainWindow?.Close(); } catch { }
        _serviceProvider?.Dispose();
    }
}
