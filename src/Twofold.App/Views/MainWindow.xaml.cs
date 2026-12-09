using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Twofold.App.ViewModels;
using Windows.Graphics;
using WinRT.Interop;

namespace Twofold.App.Views;

public sealed partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        uint dpi = GetDpiForWindow(WindowNative.GetWindowHandle(this));
        double scale = dpi > 0 ? dpi / 96.0 : 1.0;
        AppWindow.Resize(new SizeInt32((int)Math.Round(960 * scale), (int)Math.Round(680 * scale)));
        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(iconPath))
        {
            AppWindow.SetIcon(iconPath);
        }

        NavView.SelectedItem = NavView.MenuItems[0];
        NavigateTo("accounts");

        ViewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(MainViewModel.IsLocked) or nameof(MainViewModel.LockStatusMessage))
            {
                DispatcherQueue.TryEnqueue(UpdateLockOverlay);
            }
        };
        UpdateLockOverlay();
    }

    private void UpdateLockOverlay()
    {
        LockOverlay.Visibility = ViewModel.IsLocked ? Visibility.Visible : Visibility.Collapsed;
        LockStatusText.Text = ViewModel.LockStatusMessage ?? string.Empty;
    }

    public MainViewModel ViewModel { get; }

    public void NavigateTo(string tag)
    {
        switch (tag)
        {
            case "accounts":
                ContentFrame.Navigate(typeof(AccountsPage), this);
                NavView.SelectedItem = NavView.MenuItems[0];
                break;
            case "add":
                ContentFrame.Navigate(typeof(AddAccountPage), this);
                NavView.SelectedItem = NavView.MenuItems[1];
                break;
            case "backup":
                ContentFrame.Navigate(typeof(ImportExportPage), this);
                NavView.SelectedItem = NavView.MenuItems[2];
                break;
            case "settings":
                ContentFrame.Navigate(typeof(SettingsPage), this);
                NavView.SelectedItem = NavView.SettingsItem;
                break;
        }
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.IsSettingsSelected)
        {
            ContentFrame.Navigate(typeof(SettingsPage), this);
            return;
        }

        if (args.SelectedItem is NavigationViewItem item && item.Tag is string tag)
        {
            switch (tag)
            {
                case "accounts":
                    ContentFrame.Navigate(typeof(AccountsPage), this);
                    break;
                case "add":
                    ContentFrame.Navigate(typeof(AddAccountPage), this);
                    break;
                case "backup":
                    ContentFrame.Navigate(typeof(ImportExportPage), this);
                    break;
            }
        }
    }

    private async void UnlockButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.UnlockWithWindowsHelloAsync();
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}
