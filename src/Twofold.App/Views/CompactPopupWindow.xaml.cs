using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Twofold.App.ViewModels;
using Windows.Graphics;

namespace Twofold.App.Views;

public sealed partial class CompactPopupWindow : Window
{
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

        AppWindow.Resize(new SizeInt32(370, 480));
        Activated += CompactPopupWindow_Activated;
    }

    public MainViewModel ViewModel { get; }

    public void ToggleNearTray()
    {
        if (_isVisible)
        {
            HidePopup();
            return;
        }

        var displayArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        var workArea = displayArea.WorkArea;
        int x = workArea.X + workArea.Width - 370 - 12;
        int y = workArea.Y + workArea.Height - 480 - 12;
        AppWindow.Move(new PointInt32(x, y));

        AppWindow.Show();
        Activate();
        SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
        _isVisible = true;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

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
}
