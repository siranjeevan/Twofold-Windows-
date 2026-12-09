using System.Text;
using Twofold.Core.Models;
using Twofold.Core.OTP;
using Xunit;

namespace Twofold.Core.Tests;

public class TotpGeneratorTests
{
    // RFC 6238 Appendix B test secrets:
    // SHA-1: 20 bytes ("12345678901234567890")
    // SHA-256: 32 bytes ("12345678901234567890123456789012")
    // SHA-512: 64 bytes ("1234567890123456789012345678901234567890123456789012345678901234")
    private static readonly byte[] Sha1Secret = Encoding.ASCII.GetBytes("12345678901234567890");
    private static readonly byte[] Sha256Secret = Encoding.ASCII.GetBytes("12345678901234567890123456789012");
    private static readonly byte[] Sha512Secret = Encoding.ASCII.GetBytes("1234567890123456789012345678901234567890123456789012345678901234");

    [Theory]
    [InlineData(59L, OTPAlgorithm.Sha1, "94287082")]
    [InlineData(59L, OTPAlgorithm.Sha256, "46119246")]
    [InlineData(59L, OTPAlgorithm.Sha512, "90693936")]
    [InlineData(1111111109L, OTPAlgorithm.Sha1, "07081804")]
    [InlineData(1111111109L, OTPAlgorithm.Sha256, "68084774")]
    [InlineData(1111111109L, OTPAlgorithm.Sha512, "25091201")]
    [InlineData(1111111111L, OTPAlgorithm.Sha1, "14050471")]
    [InlineData(1111111111L, OTPAlgorithm.Sha256, "67062674")]
    [InlineData(1111111111L, OTPAlgorithm.Sha512, "99943326")]
    [InlineData(1234567890L, OTPAlgorithm.Sha1, "89005924")]
    [InlineData(1234567890L, OTPAlgorithm.Sha256, "91819424")]
    [InlineData(1234567890L, OTPAlgorithm.Sha512, "93441116")]
    [InlineData(2000000000L, OTPAlgorithm.Sha1, "69279037")]
    [InlineData(2000000000L, OTPAlgorithm.Sha256, "90698825")]
    [InlineData(2000000000L, OTPAlgorithm.Sha512, "38618901")]
    [InlineData(20000000000L, OTPAlgorithm.Sha1, "65353130")]
    [InlineData(20000000000L, OTPAlgorithm.Sha256, "77737706")]
    [InlineData(20000000000L, OTPAlgorithm.Sha512, "47863826")]
    public void Generate_MatchesRfc6238Vectors(long unixSeconds, OTPAlgorithm algorithm, string expected)
    {
        byte[] secret = algorithm switch
        {
            OTPAlgorithm.Sha1 => Sha1Secret,
            OTPAlgorithm.Sha256 => Sha256Secret,
            OTPAlgorithm.Sha512 => Sha512Secret,
            _ => throw new ArgumentOutOfRangeException(nameof(algorithm))
        };

        var timestamp = DateTimeOffset.FromUnixTimeSeconds(unixSeconds);
        string? code = TotpGenerator.Generate(secret, timestamp, algorithm, digits: 8, period: 30);
        Assert.Equal(expected, code);
    }

    [Theory]
    [InlineData(0L, 30, 30)]
    [InlineData(1L, 30, 29)]
    [InlineData(29L, 30, 1)]
    [InlineData(30L, 30, 30)]
    [InlineData(45L, 60, 15)]
    public void GetRemainingSeconds_ComputesExpectedCountdown(long unixSeconds, int period, int expectedRemaining)
    {
        var ts = DateTimeOffset.FromUnixTimeSeconds(unixSeconds);
        Assert.Equal(expectedRemaining, TotpGenerator.GetRemainingSeconds(ts, period));
    }

    [Fact]
    public void Generate_RejectsNonPositivePeriod()
    {
        Assert.Null(TotpGenerator.Generate(Sha1Secret, DateTimeOffset.UtcNow, OTPAlgorithm.Sha1, 6, 0));
        Assert.Null(TotpGenerator.Generate(Sha1Secret, DateTimeOffset.UtcNow, OTPAlgorithm.Sha1, 6, -30));
    }
}
