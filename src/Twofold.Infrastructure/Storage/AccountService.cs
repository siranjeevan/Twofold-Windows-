using System.Security.Cryptography;
using Twofold.Core.Models;
using Twofold.Core.OTP;
using Twofold.Core.Utilities;
using Twofold.Infrastructure.Security;

namespace Twofold.Infrastructure.Storage;

public sealed record AddAccountResult(
    bool IsSuccess,
    OTPAccount? Account,
    bool IsDuplicate,
    string? ErrorMessage);

public sealed record BatchImportItemResult(
    string DisplayName,
    bool IsSuccess,
    bool IsDuplicate,
    string? ErrorMessage);

public sealed record BatchImportResult(
    int ImportedCount,
    int DuplicateCount,
    int FailedCount,
    IReadOnlyList<BatchImportItemResult> Items);

public sealed record OtpGenerationResult(
    bool IsSuccess,
    string? Code,
    string? ErrorMessage);

/// <summary>
/// High-level account management service coordinating SQLite metadata and DPAPI secret storage.
/// </summary>
public sealed class AccountService
{
    private readonly SqliteAccountRepository _repository;
    private readonly ISecretStore _secretStore;
    private readonly ITimeProvider _timeProvider;

    public AccountService(
        SqliteAccountRepository repository,
        ISecretStore secretStore,
        ITimeProvider? timeProvider = null)
    {
        _repository = repository;
        _secretStore = secretStore;
        _timeProvider = timeProvider ?? SystemTimeProvider.Instance;
    }

    public Task<IReadOnlyList<OTPAccount>> GetAccountsAsync(CancellationToken ct = default) =>
        _repository.GetAllAsync(ct);

    public async Task<AddAccountResult> AddAccountAsync(
        OTPAccountInput input,
        bool allowDuplicate = false,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(input.Issuer))
            return new AddAccountResult(false, null, false, "Issuer is required.");

        if (string.IsNullOrWhiteSpace(input.Label))
            return new AddAccountResult(false, null, false, "Account label is required.");

        if (input.Digits is < 6 or > 8)
            return new AddAccountResult(false, null, false, "Digits must be 6, 7, or 8.");

        if (input.Period <= 0)
            return new AddAccountResult(false, null, false, "Period must be greater than 0.");

        if (!Base32.TryDecodeNonEmpty(input.Base32Secret, out byte[] secretBytes))
            return new AddAccountResult(false, null, false, "Secret is not valid Base32.");

        try
        {
            if (!allowDuplicate && await _repository.ExistsDuplicateAsync(input.Issuer, input.Label, input.Type, ct))
            {
                return new AddAccountResult(false, null, true, $"Account '{input.Issuer} ({input.Label})' already exists.");
            }

            var existing = await _repository.GetAllAsync(ct);
            int nextOrder = existing.Count > 0 ? existing.Max(a => a.SortOrder) + 1 : 0;

            string secretRef = Guid.NewGuid().ToString("N");
            var now = _timeProvider.UtcNow;
            var account = new OTPAccount
            {
                Id = Guid.NewGuid(),
                Issuer = input.Issuer.Trim(),
                Label = input.Label.Trim(),
                SecretRef = secretRef,
                Algorithm = input.Algorithm,
                Digits = input.Digits,
                Period = input.Period,
                Type = input.Type,
                Counter = input.Counter,
                SortOrder = nextOrder,
                CreatedAt = now,
                UpdatedAt = now
            };

            // Save DPAPI secret first, then SQLite metadata; roll back secret file if DB write fails.
            _secretStore.Save(secretRef, secretBytes);
            try
            {
                await _repository.InsertAsync(account, ct);
            }
            catch
            {
                _secretStore.Delete(secretRef);
                throw;
            }

            return new AddAccountResult(true, account, false, null);
        }
        catch (Exception ex)
        {
            return new AddAccountResult(false, null, false, ex.Message);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secretBytes);
        }
    }

    public async Task<BatchImportResult> ImportBatchAsync(
        IEnumerable<OTPAccountInput> inputs,
        bool skipDuplicates = true,
        CancellationToken ct = default)
    {
        var items = new List<BatchImportItemResult>();
        int imported = 0;
        int duplicates = 0;
        int failed = 0;

        foreach (var input in inputs)
        {
            ct.ThrowIfCancellationRequested();
            string display = $"{input.Issuer} ({input.Label})";
            var res = await AddAccountAsync(input, allowDuplicate: !skipDuplicates, ct);
            if (res.IsSuccess)
            {
                imported++;
                items.Add(new BatchImportItemResult(display, true, false, null));
            }
            else if (res.IsDuplicate)
            {
                duplicates++;
                items.Add(new BatchImportItemResult(display, false, true, res.ErrorMessage));
            }
            else
            {
                failed++;
                items.Add(new BatchImportItemResult(display, false, false, res.ErrorMessage));
            }
        }

        return new BatchImportResult(imported, duplicates, failed, items);
    }

    public async Task UpdateAccountAsync(OTPAccount updated, CancellationToken ct = default)
    {
        await _repository.UpdateAsync(updated, ct);
    }

    public async Task DeleteAccountAsync(OTPAccount account, CancellationToken ct = default)
    {
        await _repository.DeleteAsync(account.Id, ct);
        _secretStore.Delete(account.SecretRef);
    }

    public OtpGenerationResult GenerateCode(OTPAccount account, DateTimeOffset? atTime = null)
    {
        var loadResult = _secretStore.Load(account.SecretRef);
        if (loadResult.Status != SecretLoadStatus.Found || loadResult.SecretBytes is null)
        {
            return new OtpGenerationResult(false, null, loadResult.ErrorMessage ?? "Secret unavailable.");
        }

        try
        {
            string? code = account.Type == OTPType.Hotp
                ? HotpGenerator.Generate(loadResult.SecretBytes, account.Counter, account.Algorithm, account.Digits)
                : TotpGenerator.Generate(loadResult.SecretBytes, atTime ?? _timeProvider.UtcNow, account.Algorithm, account.Digits, account.Period);

            return code is not null
                ? new OtpGenerationResult(true, code, null)
                : new OtpGenerationResult(false, null, "Failed to generate OTP code.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(loadResult.SecretBytes);
        }
    }

    public async Task<ulong> IncrementHotpCounterAsync(OTPAccount account, CancellationToken ct = default)
    {
        return await _repository.IncrementHotpCounterAsync(account.Id, ct);
    }

    public SecretLoadResult InspectSecretHealth(OTPAccount account)
    {
        var res = _secretStore.Load(account.SecretRef);
        if (res.SecretBytes is not null)
            CryptographicOperations.ZeroMemory(res.SecretBytes);
        return res with { SecretBytes = null };
    }
}
