using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Twofold.Core.Models;
using Twofold.Core.OTP;
using Twofold.Infrastructure.Security;

namespace Twofold.Infrastructure.Storage;

public sealed record BackupEnvelope(
    int Version,
    string Kdf,
    int Iterations,
    string Salt,
    string Nonce,
    string Tag,
    string Ciphertext);

public sealed record BackupAccountEntry(
    string Issuer,
    string Label,
    string Base32Secret,
    string Algorithm,
    int Digits,
    int Period,
    string Type,
    ulong Counter);

public sealed record BackupPayload(
    int Version,
    DateTimeOffset ExportedAt,
    List<BackupAccountEntry> Accounts);

public sealed record BackupRestoreResult(
    bool IsSuccess,
    int ImportedCount,
    int SkippedDuplicates,
    int FailedCount,
    string? ErrorMessage);

/// <summary>
/// Provides explicit AES-256-GCM encrypted backup and restore using PBKDF2-SHA256.
/// Never stores or caches the user's backup passphrase.
/// </summary>
public sealed class BackupService
{
    private const int Pbkdf2Iterations = 600_000;
    private const int SaltSize = 16;
    private const int NonceSize = 12;
    private const int KeySize = 32;

    private readonly AccountService _accountService;
    private readonly ISecretStore _secretStore;

    public BackupService(AccountService accountService, ISecretStore secretStore)
    {
        _accountService = accountService;
        _secretStore = secretStore;
    }

    public async Task<(bool Success, int ExportedCount, int SkippedCorrupted, string? ErrorMessage)> ExportEncryptedBackupAsync(
        string filePath,
        string passphrase,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(passphrase) || passphrase.Length < 8)
            return (false, 0, 0, "Backup passphrase must be at least 8 characters.");

        var accounts = await _accountService.GetAccountsAsync(ct);
        var entries = new List<BackupAccountEntry>();
        int skipped = 0;

        foreach (var account in accounts)
        {
            var load = _secretStore.Load(account.SecretRef);
            if (load.Status != SecretLoadStatus.Found || load.SecretBytes is null)
            {
                skipped++;
                continue;
            }

            try
            {
                string base32 = Base32.Encode(load.SecretBytes);
                entries.Add(new BackupAccountEntry(
                    account.Issuer,
                    account.Label,
                    base32,
                    account.Algorithm.ToCanonicalString(),
                    account.Digits,
                    account.Period,
                    account.Type.ToCanonicalString(),
                    account.Counter));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(load.SecretBytes);
            }
        }

        var payload = new BackupPayload(1, DateTimeOffset.UtcNow, entries);
        byte[] plaintext = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));
        byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
        byte[] nonce = RandomNumberGenerator.GetBytes(NonceSize);
        byte[] key = new byte[KeySize];
        byte[] ciphertext = new byte[plaintext.Length];
        byte[] tag = new byte[16];

        try
        {
            Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(passphrase),
                salt,
                key,
                Pbkdf2Iterations,
                HashAlgorithmName.SHA256);

            using var aes = new AesGcm(key, 16);
            aes.Encrypt(nonce, plaintext, ciphertext, tag);

            var envelope = new BackupEnvelope(
                Version: 1,
                Kdf: "PBKDF2-SHA256",
                Iterations: Pbkdf2Iterations,
                Salt: Convert.ToBase64String(salt),
                Nonce: Convert.ToBase64String(nonce),
                Tag: Convert.ToBase64String(tag),
                Ciphertext: Convert.ToBase64String(ciphertext));

            string json = JsonSerializer.Serialize(envelope, new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(filePath, json, ct);
            return (true, entries.Count, skipped, null);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
            CryptographicOperations.ZeroMemory(key);
        }
    }

    public async Task<BackupRestoreResult> RestoreEncryptedBackupAsync(
        string filePath,
        string passphrase,
        bool skipDuplicates = true,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(passphrase))
            return new BackupRestoreResult(false, 0, 0, 0, "Passphrase is required.");

        if (!File.Exists(filePath))
            return new BackupRestoreResult(false, 0, 0, 0, "Backup file does not exist.");

        BackupEnvelope? envelope;
        try
        {
            string json = await File.ReadAllTextAsync(filePath, ct);
            envelope = JsonSerializer.Deserialize<BackupEnvelope>(json);
        }
        catch (Exception ex)
        {
            return new BackupRestoreResult(false, 0, 0, 0, $"Invalid backup file format: {ex.Message}");
        }

        if (envelope is null || envelope.Version != 1 || envelope.Iterations < 10_000)
            return new BackupRestoreResult(false, 0, 0, 0, "Unsupported or corrupted backup header.");

        byte[] salt, nonce, tag, ciphertext;
        try
        {
            salt = Convert.FromBase64String(envelope.Salt);
            nonce = Convert.FromBase64String(envelope.Nonce);
            tag = Convert.FromBase64String(envelope.Tag);
            ciphertext = Convert.FromBase64String(envelope.Ciphertext);
        }
        catch (FormatException)
        {
            return new BackupRestoreResult(false, 0, 0, 0, "Corrupted Base64 fields in backup.");
        }

        byte[] key = new byte[KeySize];
        byte[] plaintext = new byte[ciphertext.Length];

        try
        {
            Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(passphrase),
                salt,
                key,
                envelope.Iterations,
                HashAlgorithmName.SHA256);

            using var aes = new AesGcm(key, 16);
            aes.Decrypt(nonce, ciphertext, tag, plaintext);

            var payload = JsonSerializer.Deserialize<BackupPayload>(plaintext);
            if (payload?.Accounts is null)
                return new BackupRestoreResult(false, 0, 0, 0, "Backup payload contained no accounts.");

            var inputs = new List<OTPAccountInput>();
            int malformed = 0;

            foreach (var entry in payload.Accounts)
            {
                if (!OTPAlgorithmExtensions.TryParse(entry.Algorithm, out var alg))
                {
                    malformed++;
                    continue;
                }
                if (!OTPTypeExtensions.TryParse(entry.Type, out var type))
                {
                    malformed++;
                    continue;
                }
                inputs.Add(new OTPAccountInput(
                    entry.Issuer,
                    entry.Label,
                    entry.Base32Secret,
                    alg,
                    entry.Digits,
                    entry.Period,
                    type,
                    entry.Counter));
            }

            var batch = await _accountService.ImportBatchAsync(inputs, skipDuplicates, ct);
            return new BackupRestoreResult(
                true,
                batch.ImportedCount,
                batch.DuplicateCount,
                batch.FailedCount + malformed,
                null);
        }
        catch (CryptographicException)
        {
            return new BackupRestoreResult(false, 0, 0, 0, "Incorrect passphrase or tampered backup file.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }
}
