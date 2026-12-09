using Microsoft.Data.Sqlite;
using Twofold.Core.Models;
using Twofold.Core.OTP;
using Twofold.Infrastructure.Platform;
using Twofold.Infrastructure.Security;
using Twofold.Infrastructure.Storage;
using Xunit;
using ZXing;
using ZXing.Common;

namespace Twofold.Integration.Tests;

public sealed class AccountAndQrIntegrationTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "TwofoldIntTest_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempDir))
        {
            try { Directory.Delete(_tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task FullLifecycle_AddGenerateIncrementHotpEditAndDelete()
    {
        var secretStore = new DpapiSecretStore(_tempDir);
        var repo = new SqliteAccountRepository(_tempDir);
        var service = new AccountService(repo, secretStore);

        // 1. Add TOTP & HOTP accounts
        var totpRes = await service.AddAccountAsync(new OTPAccountInput("GitHub", "dev@example.com", "JBSWY3DPEHPK3PXP", OTPAlgorithm.Sha256, 6, 30, OTPType.Totp));
        var hotpRes = await service.AddAccountAsync(new OTPAccountInput("YubiTest", "key1", "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", OTPAlgorithm.Sha1, 6, 30, OTPType.Hotp, Counter: 0));

        Assert.True(totpRes.IsSuccess);
        Assert.True(hotpRes.IsSuccess);

        // 2. Verify SQLite database does NOT contain raw Base32 secret
        SqliteConnection.ClearAllPools();
        using var fs = new FileStream(repo.DatabasePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var sr = new StreamReader(fs);
        string dbText = await sr.ReadToEndAsync();
        Assert.DoesNotContain("JBSWY3DPEHPK3PXP", dbText);
        Assert.DoesNotContain("GEZDGNBVGY3TQOJQ", dbText);

        // 3. Verify HOTP counter progression matches RFC 4226
        var hotpAcc = hotpRes.Account!;
        Assert.Equal("755224", service.GenerateCode(hotpAcc).Code);
        ulong nextCounter = await service.IncrementHotpCounterAsync(hotpAcc);
        Assert.Equal(1UL, nextCounter);

        var reloaded = await repo.GetByIdAsync(hotpAcc.Id);
        Assert.NotNull(reloaded);
        Assert.Equal(1UL, reloaded!.Counter);
        Assert.Equal("287082", service.GenerateCode(reloaded).Code);

        // 4. Edit account
        await service.UpdateAccountAsync(totpRes.Account! with { Issuer = "GitHub Enterprise" });
        var all = await service.GetAccountsAsync();
        Assert.Contains(all, a => a.Issuer == "GitHub Enterprise");

        // 5. Delete removes both DB row and DPAPI secret file
        await service.DeleteAccountAsync(totpRes.Account);
        Assert.False(secretStore.Exists(totpRes.Account.SecretRef));
        Assert.Null(await repo.GetByIdAsync(totpRes.Account.Id));
    }

    [Fact]
    public async Task BatchImport_SkipsDuplicatesAndIsolatesFailures()
    {
        var secretStore = new DpapiSecretStore(_tempDir);
        var repo = new SqliteAccountRepository(_tempDir);
        var service = new AccountService(repo, secretStore);

        await service.AddAccountAsync(new OTPAccountInput("Existing", "a@test.com", "JBSWY3DPEHPK3PXP"));

        var batch = await service.ImportBatchAsync([
            new OTPAccountInput("Existing", "a@test.com", "JBSWY3DPEHPK3PXP"), // duplicate
            new OTPAccountInput("ValidNew", "b@test.com", "MZXW6YTBOI======"), // valid
            new OTPAccountInput("BadSecret", "c@test.com", "NOT_VALID_BASE32_1") // invalid
        ]);

        Assert.Equal(1, batch.ImportedCount);
        Assert.Equal(1, batch.DuplicateCount);
        Assert.Equal(1, batch.FailedCount);

        var accounts = await service.GetAccountsAsync();
        Assert.Equal(2, accounts.Count);
    }

    [Fact]
    public async Task QrEncodeDecode_RoundTripsOtpAuthAndImportsAccount()
    {
        const string uri = "otpauth://totp/Cloudflare:ops%40example.com?secret=JBSWY3DPEHPK3PXP&issuer=Cloudflare&algorithm=SHA1&digits=6&period=30";

        // Generate synthetic QR matrix with ZXing
        var writer = new BarcodeWriterGeneric
        {
            Format = BarcodeFormat.QR_CODE,
            Options = new EncodingOptions { Width = 256, Height = 256, Margin = 4 }
        };
        BitMatrix matrix = writer.Encode(uri);

        byte[] bgra = new byte[matrix.Width * matrix.Height * 4];
        for (int y = 0; y < matrix.Height; y++)
        {
            for (int x = 0; x < matrix.Width; x++)
            {
                byte v = matrix[x, y] ? (byte)0 : (byte)255;
                int idx = (y * matrix.Width + x) * 4;
                bgra[idx] = v;
                bgra[idx + 1] = v;
                bgra[idx + 2] = v;
                bgra[idx + 3] = 255;
            }
        }

        var decoder = new QrImageDecoder();
        var qrResult = decoder.DecodeBgra32Pixels(bgra, matrix.Width, matrix.Height);
        Assert.True(qrResult.IsSuccess);
        Assert.Equal(uri, qrResult.Text);

        var parsed = OTPAuthParser.Parse(qrResult.Text);
        Assert.True(parsed.IsSuccess);

        var service = new AccountService(new SqliteAccountRepository(_tempDir), new DpapiSecretStore(_tempDir));
        var added = await service.AddAccountAsync(parsed.Account!);
        Assert.True(added.IsSuccess);
        Assert.Equal("Cloudflare", added.Account!.Issuer);
        Assert.Equal("ops@example.com", added.Account.Label);
    }
}
