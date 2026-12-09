using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Twofold.App.ViewModels;
using Twofold.Infrastructure.Platform;
using Twofold.Infrastructure.Security;
using Twofold.Infrastructure.Storage;

namespace Twofold.App.Views;

public sealed partial class SettingsPage : Page
{
    private bool _loading;

    public SettingsPage()
    {
        InitializeComponent();
    }

    public MainViewModel ViewModel => App.Current.MainViewModel;

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _loading = true;
        try
        {
            var s = ViewModel.Settings;
            ThemeComboBox.SelectedIndex = s.Theme switch
            {
                AppThemeMode.Light => 1,
                AppThemeMode.Dark => 2,
                _ => 0
            };

            ClipboardComboBox.SelectedIndex = s.ClipboardClearSeconds switch
            {
                15 => 0,
                30 => 1,
                60 => 2,
                0 => 3,
                _ => 1
            };

            MinimizeTrayToggle.IsOn = s.MinimizeToTray;
            StartupToggle.IsOn = s.StartAtLogin;
            HelloToggle.IsOn = s.RequireWindowsHello;

            var hello = App.Current.Services.GetRequiredService<IWindowsHelloService>();
            var avail = await hello.CheckAvailabilityAsync();
            HelloAvailabilityText.Text = avail switch
            {
                WindowsHelloAvailability.Available => "Windows Hello is available on this device.",
                WindowsHelloAvailability.NotConfigured => "Windows Hello is not configured in Windows Settings.",
                WindowsHelloAvailability.DeviceNotPresent => "No compatible biometric or PIN device detected.",
                WindowsHelloAvailability.DisabledByPolicy => "Windows Hello is disabled by system policy.",
                _ => "Windows Hello status unavailable."
            };
            HelloToggle.IsEnabled = avail == WindowsHelloAvailability.Available || s.RequireWindowsHello;
        }
        finally
        {
            _loading = false;
        }
    }

    private async void ThemeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ThemeComboBox.SelectedItem is not ComboBoxItem item || item.Tag is not string tag)
            return;

        if (Enum.TryParse<AppThemeMode>(tag, out var mode))
        {
            await ViewModel.UpdateSettingsAsync(ViewModel.Settings with { Theme = mode });
        }
    }

    private async void ClipboardComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ClipboardComboBox.SelectedItem is not ComboBoxItem item || item.Tag is not string tag)
            return;

        if (int.TryParse(tag, out int seconds))
        {
            await ViewModel.UpdateSettingsAsync(ViewModel.Settings with { ClipboardClearSeconds = seconds });
        }
    }

    private async void HelloToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading)
            return;

        bool enable = HelloToggle.IsOn;
        if (enable)
        {
            var hello = App.Current.Services.GetRequiredService<IWindowsHelloService>();
            var verify = await hello.VerifyAsync("Confirm Windows Hello to enable Twofold lock");
            if (verify != WindowsHelloVerificationResult.Verified)
            {
                _loading = true;
                HelloToggle.IsOn = false;
                _loading = false;
                return;
            }
        }

        await ViewModel.UpdateSettingsAsync(ViewModel.Settings with { RequireWindowsHello = enable });
    }

    private async void MinimizeTrayToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading)
            return;

        await ViewModel.UpdateSettingsAsync(ViewModel.Settings with { MinimizeToTray = MinimizeTrayToggle.IsOn });
    }

    private async void StartupToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading)
            return;

        var startup = App.Current.Services.GetRequiredService<IStartupService>();
        bool actual = await startup.SetEnabledAsync(StartupToggle.IsOn);
        _loading = true;
        StartupToggle.IsOn = actual;
        _loading = false;

        await ViewModel.UpdateSettingsAsync(ViewModel.Settings with { StartAtLogin = actual });
    }

    private void ExitApp_Click(object sender, RoutedEventArgs e)
    {
        App.Current.ExitApplication();
    }
}
