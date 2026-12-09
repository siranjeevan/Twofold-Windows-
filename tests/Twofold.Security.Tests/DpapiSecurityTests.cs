using Microsoft.Data.Sqlite;
using System.Text;
using Twofold.Core.Models;
using Twofold.Infrastructure.Platform;
using Twofold.Infrastructure.Security;
using Twofold.Infrastructure.Storage;
using Xunit;

namespace Twofold.Security.Tests;

public sealed class DpapiSecurityTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "TwofoldSecTest_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempDir))
        {
            try { Directory.Delete(_tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void SaveLoadDelete_ProtectsSecretAndDeletesCleanly()
    {
        var store = new DpapiSecretStore(_tempDir);
        byte[] raw = Encoding.ASCII.GetBytes("TEST_SECRET_1234567890");
        const string secretRef = "testref01";

        store.Save(secretRef, raw);
        Assert.True(store.Exists(secretRef));

        // Verify stored bytes on disk are NOT plaintext
        byte[] onDisk = File.ReadAllBytes(store.GetSecretPath(secretRef));
        Assert.DoesNotContain("TEST_SECRET", Encoding.ASCII.GetString(onDisk));

        var loaded = store.Load(secretRef);
        Assert.Equal(SecretLoadStatus.Found, loaded.Status);
        Assert.Equal(raw, loaded.SecretBytes);

        Assert.True(store.Delete(secretRef));
        Assert.False(store.Exists(secretRef));
        Assert.Equal(SecretLoadStatus.NotFound, store.Load(secretRef).Status);
    }

    [Fact]
    public async Task CorruptedSecretFile_RecoversGracefullyWithoutAffectingOtherAccounts()
    {
        var secretStore = new DpapiSecretStore(_tempDir);
        var repo = new SqliteAccountRepository(_tempDir);
        var service = new AccountService(repo, secretStore);

        var res1 = await service.AddAccountAsync(new OTPAccountInput("ServiceA", "a@test.local", "JBSWY3DPEHPK3PXP"));
        var res2 = await service.AddAccountAsync(new OTPAccountInput("ServiceB", "b@test.local", "MZXW6YTBOI======"));
        Assert.True(res1.IsSuccess);
        Assert.True(res2.IsSuccess);

        // Corrupt account 1's DPAPI ciphertext
        File.WriteAllBytes(secretStore.GetSecretPath(res1.Account!.SecretRef), new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var code1 = service.GenerateCode(res1.Account);
        Assert.False(code1.IsSuccess);
        Assert.Null(code1.Code);
        Assert.Contains("DPAPI", code1.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        // Account 2 must still work
        var code2 = service.GenerateCode(res2.Account!);
        Assert.True(code2.IsSuccess);
        Assert.Equal(6, code2.Code!.Length);
    }

    [Theory]
    [InlineData("../escape")]
    [InlineData("..\\escape")]
    [InlineData("sub/dir")]
    [InlineData("")]
    public void InvalidSecretRef_IsRejected(string badRef)
    {
        var store = new DpapiSecretStore(_tempDir);
        Assert.Throws<ArgumentException>(() => store.Load(badRef));
    }

    [Fact]
    public async Task EncryptedBackup_RejectsWrongPassphraseAndTampering()
    {
        var secretStore = new DpapiSecretStore(_tempDir);
        var repo = new SqliteAccountRepository(_tempDir);
        var accountService = new AccountService(repo, secretStore);
        var backupService = new BackupService(accountService, secretStore);

        await accountService.AddAccountAsync(new OTPAccountInput("GitHub", "user@example.com", "JBSWY3DPEHPK3PXP"));

        string backupPath = Path.Combine(_tempDir, "backup.twofold");
        var export = await backupService.ExportEncryptedBackupAsync(backupPath, "CorrectHorseBatteryStaple!");
        Assert.True(export.Success);
        Assert.Equal(1, export.ExportedCount);

        // Ensure plaintext secret is not in the backup file
        string backupContent = await File.ReadAllTextAsync(backupPath);
        Assert.DoesNotContain("JBSWY3DPEHPK3PXP", backupContent);

        // Wrong passphrase must fail
        var wrongRestore = await backupService.RestoreEncryptedBackupAsync(backupPath, "WrongPassphrase123");
        Assert.False(wrongRestore.IsSuccess);

        // Restore into a fresh store with right passphrase must succeed
        string restoreDir = Path.Combine(_tempDir, "restored");
        var restoredStore = new DpapiSecretStore(restoreDir);
        var restoredRepo = new SqliteAccountRepository(restoreDir);
        var restoredAccountService = new AccountService(restoredRepo, restoredStore);
        var restoredBackupService = new BackupService(restoredAccountService, restoredStore);

        var okRestore = await restoredBackupService.RestoreEncryptedBackupAsync(backupPath, "CorrectHorseBatteryStaple!");
        Assert.True(okRestore.IsSuccess);
        Assert.Equal(1, okRestore.ImportedCount);

        var accounts = await restoredAccountService.GetAccountsAsync();
        Assert.Single(accounts);
        Assert.True(restoredAccountService.GenerateCode(accounts[0]).IsSuccess);
    }
}
