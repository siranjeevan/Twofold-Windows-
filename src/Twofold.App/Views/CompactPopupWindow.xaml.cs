using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Twofold.App.ViewModels;
using Windows.Graphics;
using WinRT.Interop;

namespace Twofold.App.Views;

public sealed partial class CompactPopupWindow : Window
{
    private const int LogicalWidth = 400;
    private const int LogicalHeight = 520;
    private const int LogicalMargin = 12;

    private readonly Action _openDashboard;
    private bool _isVisible;

    public CompactPopupWindow(MainViewModel viewModel, Action openDashboard)
    {
        ViewModel = viewModel;
        _openDashboard = openDashboard;
        InitializeComponent();
        RootGrid.DataContext = ViewModel;

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
            presenter.SetBorderAndTitleBar(true, false);
        }

        ResizeToDpi();
        Activated += CompactPopupWindow_Activated;
    }

    public MainViewModel ViewModel { get; }

    private double GetDpiScale()
    {
        IntPtr hwnd = WindowNative.GetWindowHandle(this);
        uint dpi = GetDpiForWindow(hwnd);
        return dpi > 0 ? dpi / 96.0 : 1.0;
    }

    private (int Width, int Height, int Margin) ResizeToDpi()
    {
        double scale = GetDpiScale();
        int width = (int)Math.Round(LogicalWidth * scale);
        int height = (int)Math.Round(LogicalHeight * scale);
        int margin = (int)Math.Round(LogicalMargin * scale);
        AppWindow.Resize(new SizeInt32(width, height));
        return (width, height, margin);
    }

    public void ToggleNearTray()
    {
        if (_isVisible)
        {
            HidePopup();
            return;
        }

        var (width, height, margin) = ResizeToDpi();
        var displayArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        var workArea = displayArea.WorkArea;
        int x = Math.Max(workArea.X + margin, workArea.X + workArea.Width - width - margin);
        int y = Math.Max(workArea.Y + margin, workArea.Y + workArea.Height - height - margin);
        AppWindow.Move(new PointInt32(x, y));

        AppWindow.Show();
        Activate();
        SetForegroundWindow(WindowNative.GetWindowHandle(this));
        _isVisible = true;
    }

    public void HidePopup()
    {
        AppWindow.Hide();
        _isVisible = false;
    }

    private void CompactPopupWindow_Activated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated)
        {
            HidePopup();
        }
    }

    private void OpenDashboard_Click(object sender, RoutedEventArgs e)
    {
        HidePopup();
        _openDashboard();
    }

    private async void PopupList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is AccountCardViewModel card)
        {
            await ViewModel.CopyCodeAsync(card);
        }
    }

    private async void CopyPopupButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: AccountCardViewModel card })
        {
            await ViewModel.CopyCodeAsync(card);
        }
    }

    private void PopupSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ViewModel.SearchQuery = PopupSearchBox.Text;
    }

    private async void Unlock_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.UnlockWithWindowsHelloAsync();
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}
