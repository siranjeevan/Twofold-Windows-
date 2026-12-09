using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Twofold.Core.Models;
using Twofold.Core.OTP;
using Twofold.Infrastructure.Platform;
using Twofold.Infrastructure.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Twofold.App.Views;

public sealed class ImportPreviewRow
{
    public required string Title { get; init; }
    public required string Subtitle { get; init; }
    public required string Status { get; init; }
}

public sealed partial class AddAccountPage : Page
{
    private MainWindow? _mainWindow;
    private readonly List<OTPAccountInput> _pendingAccounts = [];

    public AddAccountPage()
    {
        InitializeComponent();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _mainWindow = e.Parameter as MainWindow;
    }

    private void ManualTypeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ManualPeriodBox is null || ManualCounterBox is null)
            return;

        bool isHotp = ManualTypeBox.SelectedIndex == 1;
        ManualPeriodBox.IsEnabled = !isHotp;
        ManualCounterBox.IsEnabled = isHotp;
    }

    private async void SaveManual_Click(object sender, RoutedEventArgs e)
    {
        ManualErrorBar.IsOpen = false;
        ImportResultBar.IsOpen = false;

        string issuer = ManualIssuerBox.Text.Trim();
        string label = ManualLabelBox.Text.Trim();
        string secret = ManualSecretBox.Text.Trim().Replace(" ", string.Empty).Replace("-", string.Empty);

        var type = ManualTypeBox.SelectedIndex == 1 ? OTPType.Hotp : OTPType.Totp;
        var alg = ManualAlgBox.SelectedIndex switch
        {
            1 => OTPAlgorithm.Sha256,
            2 => OTPAlgorithm.Sha512,
            _ => OTPAlgorithm.Sha1
        };
        int digits = ManualDigitsBox.SelectedIndex switch
        {
            1 => 7,
            2 => 8,
            _ => 6
        };
        int period = Math.Max(1, (int)ManualPeriodBox.Value);
        ulong counter = (ulong)Math.Max(0, ManualCounterBox.Value);

        var accountService = App.Current.Services.GetRequiredService<AccountService>();
        var res = await accountService.AddAccountAsync(new OTPAccountInput(
            issuer, label, secret, alg, digits, period, type, counter));

        if (!res.IsSuccess)
        {
            ManualErrorBar.Message = res.ErrorMessage ?? "Failed to save account.";
            ManualErrorBar.IsOpen = true;
            return;
        }

        await App.Current.MainViewModel.ReloadAccountsAsync();
        _mainWindow?.NavigateTo("accounts");
    }

    private async void PickQrImage_Click(object sender, RoutedEventArgs e)
    {
        ImportResultBar.IsOpen = false;
        if (_mainWindow is null)
            return;

        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add(".png");
        picker.FileTypeFilter.Add(".jpg");
        picker.FileTypeFilter.Add(".jpeg");
        picker.FileTypeFilter.Add(".bmp");
        picker.FileTypeFilter.Add(".webp");

        IntPtr hwnd = WindowNative.GetWindowHandle(_mainWindow);
        InitializeWithWindow.Initialize(picker, hwnd);

        var file = await picker.PickSingleFileAsync();
        if (file is null)
            return;

        QrFileStatusText.Text = $"Decoding {file.Name}...";
        var decoder = App.Current.Services.GetRequiredService<IQrImageDecoder>();
        var qr = await decoder.DecodeFileAsync(file.Path);

        if (!qr.IsSuccess || string.IsNullOrWhiteSpace(qr.Text))
        {
            QrFileStatusText.Text = qr.ErrorMessage ?? "No QR code found.";
            PreviewPanel.Visibility = Visibility.Collapsed;
            return;
        }

        QrFileStatusText.Text = $"Decoded QR from {file.Name}. Review preview below.";
        BuildPreviewFromUri(qr.Text);
    }

    private void PreviewUri_Click(object sender, RoutedEventArgs e)
    {
        ImportResultBar.IsOpen = false;
        BuildPreviewFromUri(UriInputBox.Text);
    }

    private void ClearPreview_Click(object sender, RoutedEventArgs e)
    {
        _pendingAccounts.Clear();
        PreviewListView.ItemsSource = null;
        PreviewPanel.Visibility = Visibility.Collapsed;
    }

    private void BuildPreviewFromUri(string? raw)
    {
        _pendingAccounts.Clear();
        var rows = new List<ImportPreviewRow>();
        string trimmed = (raw ?? string.Empty).Trim();

        if (trimmed.StartsWith("otpauth-migration://", StringComparison.OrdinalIgnoreCase))
        {
            var migration = GoogleMigrationParser.Parse(trimmed);
            if (!migration.IsPayloadValid)
            {
                PreviewSummaryText.Text = migration.PayloadError ?? "Invalid Google Migration URI.";
                ConfirmImportButton.IsEnabled = false;
                PreviewListView.ItemsSource = rows;
                PreviewPanel.Visibility = Visibility.Visible;
                return;
            }

            foreach (var entry in migration.Entries)
            {
                if (entry.IsSuccess && entry.Account is not null)
                {
                    _pendingAccounts.Add(entry.Account);
                    rows.Add(new ImportPreviewRow
                    {
                        Title = $"{entry.Account.Issuer} ({entry.Account.Label})",
                        Subtitle = $"{entry.Account.Type.ToCanonicalString().ToUpperInvariant()} · {entry.Account.Algorithm.ToDisplayName()} · {entry.Account.Digits} digits",
                        Status = "Ready"
                    });
                }
                else
                {
                    rows.Add(new ImportPreviewRow
                    {
                        Title = entry.DisplayName,
                        Subtitle = entry.ErrorMessage ?? "Invalid entry",
                        Status = "Skipped"
                    });
                }
            }

            PreviewSummaryText.Text = $"Google Migration payload: {migration.SuccessCount} valid, {migration.FailureCount} invalid.";
            ConfirmImportButton.IsEnabled = _pendingAccounts.Count > 0;
            PreviewListView.ItemsSource = rows;
            PreviewPanel.Visibility = Visibility.Visible;
        }
        else if (trimmed.StartsWith("otpauth://", StringComparison.OrdinalIgnoreCase))
        {
            var parsed = OTPAuthParser.Parse(trimmed);
            if (!parsed.IsSuccess || parsed.Account is null)
            {
                PreviewSummaryText.Text = parsed.ErrorMessage ?? "Invalid otpauth:// URI.";
                ConfirmImportButton.IsEnabled = false;
                PreviewListView.ItemsSource = rows;
                PreviewPanel.Visibility = Visibility.Visible;
                return;
            }

            var acc = parsed.Account;
            _pendingAccounts.Add(acc);
            rows.Add(new ImportPreviewRow
            {
                Title = $"{acc.Issuer} ({acc.Label})",
                Subtitle = $"{acc.Type.ToCanonicalString().ToUpperInvariant()} · {acc.Algorithm.ToDisplayName()} · {acc.Digits} digits",
                Status = "Ready"
            });

            PreviewSummaryText.Text = "1 valid account ready to import.";
            ConfirmImportButton.IsEnabled = true;
            PreviewListView.ItemsSource = rows;
            PreviewPanel.Visibility = Visibility.Visible;
        }
        else
        {
            PreviewSummaryText.Text = "URI must start with 'otpauth://' or 'otpauth-migration://'.";
            ConfirmImportButton.IsEnabled = false;
            PreviewListView.ItemsSource = rows;
            PreviewPanel.Visibility = Visibility.Visible;
        }
    }

    private async void ConfirmImport_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingAccounts.Count == 0)
            return;

        var accountService = App.Current.Services.GetRequiredService<AccountService>();
        var result = await accountService.ImportBatchAsync(_pendingAccounts, skipDuplicates: true);

        await App.Current.MainViewModel.ReloadAccountsAsync();

        var resultRows = result.Items.Select(item => new ImportPreviewRow
        {
            Title = item.DisplayName,
            Subtitle = item.ErrorMessage ?? "Encrypted with DPAPI & saved to SQLite",
            Status = item.IsSuccess ? "Imported" : item.IsDuplicate ? "Duplicate" : "Failed"
        }).ToList();

        PreviewListView.ItemsSource = resultRows;
        ConfirmImportButton.IsEnabled = false;
        _pendingAccounts.Clear();

        ImportResultBar.Severity = result.FailedCount > 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Success;
        ImportResultBar.Title = "Import Complete";
        ImportResultBar.Message = $"Imported: {result.ImportedCount}, Duplicates skipped: {result.DuplicateCount}, Failed: {result.FailedCount}.";
        ImportResultBar.IsOpen = true;
    }
}
