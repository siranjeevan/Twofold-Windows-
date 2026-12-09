using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Twofold.App.ViewModels;

namespace Twofold.App.Views;

public sealed partial class AccountsPage : Page
{
    private MainWindow? _mainWindow;

    public AccountsPage()
    {
        InitializeComponent();
    }

    public MainViewModel ViewModel => App.Current.MainViewModel;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _mainWindow = e.Parameter as MainWindow;
    }

    private void SearchShortcut_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        SearchBox.Focus(FocusState.Programmatic);
        args.Handled = true;
    }

    private void AddShortcut_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        _mainWindow?.NavigateTo("add");
        args.Handled = true;
    }

    private void AddAccount_Click(object sender, RoutedEventArgs e) =>
        _mainWindow?.NavigateTo("add");

    private void Lock_Click(object sender, RoutedEventArgs e) =>
        ViewModel.LockNow();

    private void FilterAll_Checked(object sender, RoutedEventArgs e) =>
        ViewModel.FilterMode = AccountFilterMode.All;

    private void FilterTotp_Checked(object sender, RoutedEventArgs e) =>
        ViewModel.FilterMode = AccountFilterMode.Totp;

    private void FilterHotp_Checked(object sender, RoutedEventArgs e) =>
        ViewModel.FilterMode = AccountFilterMode.Hotp;

    private async void AccountsList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is AccountCardViewModel card)
            await ViewModel.CopyCodeAsync(card);
    }

    private async void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: AccountCardViewModel card })
            await ViewModel.CopyCodeAsync(card);
    }

    private async void CopyMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: AccountCardViewModel card })
            await ViewModel.CopyCodeAsync(card);
    }

    private async void NextHotp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: AccountCardViewModel card })
            await card.IncrementHotpAsync();
    }

    private async void EditButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: AccountCardViewModel card })
            await ShowEditDialogAsync(card);
    }

    private async void EditMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: AccountCardViewModel card })
            await ShowEditDialogAsync(card);
    }

    private async void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: AccountCardViewModel card })
            await ConfirmDeleteAsync(card);
    }

    private async void DeleteMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: AccountCardViewModel card })
            await ConfirmDeleteAsync(card);
    }

    private async Task ShowEditDialogAsync(AccountCardViewModel card)
    {
        var issuerBox = new TextBox { Header = "Issuer", Text = card.Issuer };
        var labelBox = new TextBox { Header = "Account Label", Text = card.Label };
        var digitsBox = new NumberBox
        {
            Header = "Digits (6-8)",
            Minimum = 6,
            Maximum = 8,
            Value = card.Account.Digits,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline
        };
        var periodBox = new NumberBox
        {
            Header = "Period (seconds)",
            Minimum = 1,
            Maximum = 86400,
            Value = card.Account.Period,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline
        };

        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(issuerBox);
        panel.Children.Add(labelBox);
        panel.Children.Add(digitsBox);
        if (card.IsTotp)
            panel.Children.Add(periodBox);

        var dialog = new ContentDialog
        {
            Title = "Edit Account",
            Content = panel,
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            if (string.IsNullOrWhiteSpace(issuerBox.Text) || string.IsNullOrWhiteSpace(labelBox.Text))
                return;

            await ViewModel.UpdateAccountAsync(
                card,
                issuerBox.Text,
                labelBox.Text,
                (int)periodBox.Value,
                (int)digitsBox.Value);
        }
    }

    private async Task ConfirmDeleteAsync(AccountCardViewModel card)
    {
        var dialog = new ContentDialog
        {
            Title = "Delete Account?",
            Content = $"Remove '{card.Issuer} ({card.Label})' and permanently delete its DPAPI-protected secret?",
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.DeleteAccountAsync(card);
        }
    }
}
