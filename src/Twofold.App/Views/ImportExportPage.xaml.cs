using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Twofold.Infrastructure.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Twofold.App.Views;

public sealed partial class ImportExportPage : Page
{
    private MainWindow? _mainWindow;

    public ImportExportPage()
    {
        InitializeComponent();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _mainWindow = e.Parameter as MainWindow;
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        BackupStatusBar.IsOpen = false;
        if (_mainWindow is null)
            return;

        string pass = ExportPassphraseBox.Password;
        string confirm = ExportConfirmBox.Password;

        if (pass.Length < 8)
        {
            ShowStatus(InfoBarSeverity.Error, "Passphrase Too Short", "Use at least 8 characters.");
            return;
        }

        if (!string.Equals(pass, confirm, StringComparison.Ordinal))
        {
            ShowStatus(InfoBarSeverity.Error, "Mismatch", "Passphrases do not match.");
            return;
        }

        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = $"Twofold-Backup-{DateTime.Now:yyyyMMdd}"
        };
        picker.FileTypeChoices.Add("Twofold Encrypted Backup", [".twofold"]);

        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(_mainWindow));
        var file = await picker.PickSaveFileAsync();
        if (file is null)
            return;

        var backupService = App.Current.Services.GetRequiredService<BackupService>();
        var res = await backupService.ExportEncryptedBackupAsync(file.Path, pass);

        ExportPassphraseBox.Password = string.Empty;
        ExportConfirmBox.Password = string.Empty;

        if (res.Success)
        {
            ShowStatus(InfoBarSeverity.Success, "Backup Created",
                $"Exported {res.ExportedCount} account(s) to {file.Name}." +
                (res.SkippedCorrupted > 0 ? $" Skipped {res.SkippedCorrupted} unreadable secret(s)." : string.Empty));
        }
        else
        {
            ShowStatus(InfoBarSeverity.Error, "Export Failed", res.ErrorMessage ?? "Unknown error.");
        }
    }

    private async void Restore_Click(object sender, RoutedEventArgs e)
    {
        BackupStatusBar.IsOpen = false;
        if (_mainWindow is null)
            return;

        string pass = RestorePassphraseBox.Password;
        if (string.IsNullOrWhiteSpace(pass))
        {
            ShowStatus(InfoBarSeverity.Error, "Passphrase Required", "Enter the passphrase used when creating the backup.");
            return;
        }

        var picker = new FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary
        };
        picker.FileTypeFilter.Add(".twofold");

        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(_mainWindow));
        var file = await picker.PickSingleFileAsync();
        if (file is null)
            return;

        var backupService = App.Current.Services.GetRequiredService<BackupService>();
        var res = await backupService.RestoreEncryptedBackupAsync(file.Path, pass);

        RestorePassphraseBox.Password = string.Empty;

        if (!res.IsSuccess)
        {
            ShowStatus(InfoBarSeverity.Error, "Restore Failed", res.ErrorMessage ?? "Unable to decrypt backup.");
            return;
        }

        await App.Current.MainViewModel.ReloadAccountsAsync();
        ShowStatus(InfoBarSeverity.Success, "Restore Complete",
            $"Imported: {res.ImportedCount}, Duplicates skipped: {res.SkippedDuplicates}, Failed: {res.FailedCount}.");
    }

    private void ShowStatus(InfoBarSeverity severity, string title, string message)
    {
        BackupStatusBar.Severity = severity;
        BackupStatusBar.Title = title;
        BackupStatusBar.Message = message;
        BackupStatusBar.IsOpen = true;
    }
}
