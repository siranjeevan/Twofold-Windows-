using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using Twofold.Core.Models;
using Twofold.Core.OTP;
using Twofold.Infrastructure.Storage;
using Windows.UI;

namespace Twofold.App.ViewModels;

public sealed partial class AccountCardViewModel : ObservableObject
{
    private static readonly Color[] BadgePalette =
    [
        Color.FromArgb(255, 0, 120, 212),   // Fluent Blue
        Color.FromArgb(255, 16, 137, 62),   // Emerald
        Color.FromArgb(255, 136, 23, 152),  // Plum
        Color.FromArgb(255, 202, 80, 16),   // Burnt Orange
        Color.FromArgb(255, 0, 130, 114),   // Teal
        Color.FromArgb(255, 107, 105, 214), // Iris
        Color.FromArgb(255, 196, 49, 75),   // Crimson
    ];

    private readonly AccountService _accountService;
    private CancellationTokenSource? _copiedBadgeCts;

    public AccountCardViewModel(OTPAccount account, AccountService accountService)
    {
        Account = account;
        _accountService = accountService;
        BadgeBrush = new SolidColorBrush(PickBadgeColor(account.Issuer));
    }

    public OTPAccount Account { get; private set; }

    public Guid Id => Account.Id;
    public string Issuer => Account.Issuer;
    public string Label => Account.Label;
    public OTPType Type => Account.Type;
    public bool IsTotp => Account.Type == OTPType.Totp;
    public bool IsHotp => Account.Type == OTPType.Hotp;
    public string TypeBadgeText => Account.Type == OTPType.Hotp ? $"HOTP #{Account.Counter}" : $"{Account.Algorithm.ToDisplayName()} · {Account.Period}s";
    public string Initial => string.IsNullOrWhiteSpace(Account.Issuer)
        ? "?"
        : Account.Issuer.Trim()[0].ToString().ToUpperInvariant();

    public SolidColorBrush BadgeBrush { get; }

    [ObservableProperty]
    private string _rawCode = "------";

    [ObservableProperty]
    private string _formattedCode = "--- ---";

    [ObservableProperty]
    private int _remainingSeconds = 30;

    [ObservableProperty]
    private double _progressPercent = 100.0;

    [ObservableProperty]
    private bool _isExpiringSoon;

    [ObservableProperty]
    private bool _isCopiedVisible;

    [ObservableProperty]
    private bool _hasSecretError;

    [ObservableProperty]
    private string? _secretErrorMessage;

    public void UpdateAccount(OTPAccount updated)
    {
        Account = updated;
        OnPropertyChanged(nameof(Issuer));
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(TypeBadgeText));
        OnPropertyChanged(nameof(Initial));
    }

    public void Refresh(DateTimeOffset now)
    {
        var gen = _accountService.GenerateCode(Account, now);
        if (!gen.IsSuccess || gen.Code is null)
        {
            HasSecretError = true;
            SecretErrorMessage = gen.ErrorMessage ?? "Unable to decrypt secret.";
            RawCode = new string('-', Account.Digits);
            FormattedCode = FormatCode(RawCode);
        }
        else
        {
            HasSecretError = false;
            SecretErrorMessage = null;
            RawCode = gen.Code;
            FormattedCode = FormatCode(gen.Code);
        }

        if (IsTotp)
        {
            int rem = TotpGenerator.GetRemainingSeconds(now, Account.Period);
            double progress = TotpGenerator.GetProgress(now, Account.Period) * 100.0;
            RemainingSeconds = rem;
            ProgressPercent = progress;
            IsExpiringSoon = rem <= 5;
        }
        else
        {
            RemainingSeconds = 0;
            ProgressPercent = 100.0;
            IsExpiringSoon = false;
        }
    }

    public async Task IncrementHotpAsync()
    {
        if (!IsHotp)
            return;

        ulong next = await _accountService.IncrementHotpCounterAsync(Account);
        Account = Account with { Counter = next, UpdatedAt = DateTimeOffset.UtcNow };
        OnPropertyChanged(nameof(TypeBadgeText));
        Refresh(DateTimeOffset.UtcNow);
    }

    public async void ShowCopiedFeedback()
    {
        _copiedBadgeCts?.Cancel();
        _copiedBadgeCts?.Dispose();
        var cts = new CancellationTokenSource();
        _copiedBadgeCts = cts;
        IsCopiedVisible = true;

        try
        {
            await Task.Delay(1500, cts.Token);
            IsCopiedVisible = false;
        }
        catch (OperationCanceledException)
        {
        }
    }

    public static string FormatCode(string code)
    {
        if (code.Length == 6)
            return $"{code[..3]} {code[3..]}";
        if (code.Length == 7)
            return $"{code[..3]} {code[3..]}";
        if (code.Length == 8)
            return $"{code[..4]} {code[4..]}";
        return code;
    }

    private static Color PickBadgeColor(string issuer)
    {
        if (string.IsNullOrWhiteSpace(issuer))
            return BadgePalette[0];

        int hash = 17;
        foreach (char c in issuer.ToUpperInvariant())
            hash = unchecked(hash * 31 + c);

        int index = Math.Abs(hash) % BadgePalette.Length;
        return BadgePalette[index];
    }
}
