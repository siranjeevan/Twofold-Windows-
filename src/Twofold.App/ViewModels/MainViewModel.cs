using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Twofold.Core.Models;
using Twofold.Core.Utilities;
using Twofold.Infrastructure.Platform;
using Twofold.Infrastructure.Security;
using Twofold.Infrastructure.Storage;

namespace Twofold.App.ViewModels;

public enum AccountFilterMode
{
    All,
    Totp,
    Hotp
}

public sealed partial class MainViewModel : ObservableObject
{
    private readonly AccountService _accountService;
    private readonly SettingsService _settingsService;
    private readonly ClipboardService _clipboardService;
    private readonly IWindowsHelloService _windowsHelloService;
    private readonly IStartupService _startupService;
    private readonly ITimeProvider _timeProvider;

    private readonly List<AccountCardViewModel> _allCards = [];

    public MainViewModel(
        AccountService accountService,
        SettingsService settingsService,
        ClipboardService clipboardService,
        IWindowsHelloService windowsHelloService,
        IStartupService startupService,
        ITimeProvider timeProvider)
    {
        _accountService = accountService;
        _settingsService = settingsService;
        _clipboardService = clipboardService;
        _windowsHelloService = windowsHelloService;
        _startupService = startupService;
        _timeProvider = timeProvider;
    }

    public ObservableCollection<AccountCardViewModel> FilteredAccounts { get; } = [];

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private AccountFilterMode _filterMode = AccountFilterMode.All;

    [ObservableProperty]
    private bool _isLocked;

    [ObservableProperty]
    private string? _lockStatusMessage;

    [ObservableProperty]
    private AppSettings _settings = new();

    [ObservableProperty]
    private string? _statusBannerMessage;

    [ObservableProperty]
    private bool _isEmptyState;

    public event Action<AppThemeMode>? ThemeChanged;

    partial void OnSearchQueryChanged(string value) => ApplyFilter();
    partial void OnFilterModeChanged(AccountFilterMode value) => ApplyFilter();

    public async Task InitializeAsync()
    {
        Settings = await _settingsService.LoadAsync();
        bool hasStartupPref = await _settingsService.HasStartAtLoginPreferenceAsync();
        bool startupActual = await _startupService.IsEnabledAsync();

        if (!hasStartupPref && Settings.StartAtLogin && !startupActual)
        {
            startupActual = await _startupService.SetEnabledAsync(true);
        }

        if (startupActual != Settings.StartAtLogin)
        {
            Settings = Settings with { StartAtLogin = startupActual };
        }

        ThemeChanged?.Invoke(Settings.Theme);

        if (Settings.RequireWindowsHello)
        {
            IsLocked = true;
            LockStatusMessage = "Twofold is locked. Verify with Windows Hello to view your codes.";
        }

        await ReloadAccountsAsync();
    }

    public async Task ReloadAccountsAsync()
    {
        var accounts = await _accountService.GetAccountsAsync();
        _allCards.Clear();
        var now = _timeProvider.UtcNow;
        foreach (var account in accounts)
        {
            var card = new AccountCardViewModel(account, _accountService);
            card.Refresh(now);
            _allCards.Add(card);
        }
        ApplyFilter();
    }

    public void Tick()
    {
        if (IsLocked)
            return;

        var now = _timeProvider.UtcNow;
        foreach (var card in _allCards)
        {
            if (card.IsTotp)
                card.Refresh(now);
        }
    }

    public void ApplyFilter()
    {
        string q = SearchQuery?.Trim() ?? string.Empty;
        FilteredAccounts.Clear();

        foreach (var card in _allCards)
        {
            bool matchesType = FilterMode switch
            {
                AccountFilterMode.Totp => card.IsTotp,
                AccountFilterMode.Hotp => card.IsHotp,
                _ => true
            };

            if (!matchesType)
                continue;

            bool matchesQuery = string.IsNullOrEmpty(q) ||
                                card.Issuer.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                                card.Label.Contains(q, StringComparison.OrdinalIgnoreCase);

            if (matchesQuery)
                FilteredAccounts.Add(card);
        }

        IsEmptyState = FilteredAccounts.Count == 0;
    }

    public async Task CopyCodeAsync(AccountCardViewModel card)
    {
        if (card.HasSecretError)
            return;

        TimeSpan? clearDelay = Settings.ClipboardClearSeconds > 0
            ? TimeSpan.FromSeconds(Settings.ClipboardClearSeconds)
            : null;

        await _clipboardService.CopyOtpAsync(card.RawCode, clearDelay);
        card.ShowCopiedFeedback();

        StatusBannerMessage = clearDelay.HasValue
            ? $"Copied code for {card.Issuer}. Clipboard will auto-clear in {Settings.ClipboardClearSeconds}s if unchanged."
            : $"Copied code for {card.Issuer}.";
    }

    public async Task DeleteAccountAsync(AccountCardViewModel card)
    {
        await _accountService.DeleteAccountAsync(card.Account);
        _allCards.Remove(card);
        ApplyFilter();
    }

    public async Task UpdateAccountAsync(AccountCardViewModel card, string issuer, string label, int period, int digits)
    {
        var updated = card.Account with
        {
            Issuer = issuer.Trim(),
            Label = label.Trim(),
            Period = period,
            Digits = digits,
            UpdatedAt = _timeProvider.UtcNow
        };
        await _accountService.UpdateAccountAsync(updated);
        card.UpdateAccount(updated);
        card.Refresh(_timeProvider.UtcNow);
        ApplyFilter();
    }

    public async Task<bool> UnlockWithWindowsHelloAsync()
    {
        var result = await _windowsHelloService.VerifyAsync("Unlock Twofold Authenticator");
        if (result == WindowsHelloVerificationResult.Verified)
        {
            IsLocked = false;
            LockStatusMessage = null;
            Tick();
            return true;
        }

        LockStatusMessage = result switch
        {
            WindowsHelloVerificationResult.Canceled => "Verification canceled. Click Unlock to try again.",
            WindowsHelloVerificationResult.Unavailable => "Windows Hello is not available or not configured on this device.",
            _ => "Verification failed. Please try again."
        };
        return false;
    }

    public void LockNow()
    {
        IsLocked = true;
        LockStatusMessage = "Twofold is locked. Verify with Windows Hello to view your codes.";
    }

    public async Task UpdateSettingsAsync(AppSettings updated)
    {
        Settings = updated;
        await _settingsService.SaveAsync(updated);
        ThemeChanged?.Invoke(updated.Theme);
    }
}
