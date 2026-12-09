using System.Text;
using Twofold.Core.Models;
using Twofold.Core.OTP;
using Xunit;

namespace Twofold.Core.Tests;

public class HotpGeneratorTests
{
    // RFC 4226 Appendix D secret: "12345678901234567890" (20 bytes)
    private static readonly byte[] RfcSecret = Encoding.ASCII.GetBytes("12345678901234567890");

    [Theory]
    [InlineData(0UL, "755224")]
    [InlineData(1UL, "287082")]
    [InlineData(2UL, "359152")]
    [InlineData(3UL, "969429")]
    [InlineData(4UL, "338314")]
    [InlineData(5UL, "254676")]
    [InlineData(6UL, "287922")]
    [InlineData(7UL, "162583")]
    [InlineData(8UL, "399871")]
    [InlineData(9UL, "520489")]
    public void Generate_MatchesRfc4226Vectors(ulong counter, string expected)
    {
        string? code = HotpGenerator.Generate(RfcSecret, counter, OTPAlgorithm.Sha1, 6);
        Assert.Equal(expected, code);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void Generate_SupportsValidDigitCounts(int digits)
    {
        string? code = HotpGenerator.Generate(RfcSecret, 0, OTPAlgorithm.Sha1, digits);
        Assert.NotNull(code);
        Assert.Equal(digits, code!.Length);
        Assert.True(code.All(char.IsDigit));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(9)]
    [InlineData(0)]
    public void Generate_RejectsInvalidDigits(int digits)
    {
        Assert.Null(HotpGenerator.Generate(RfcSecret, 0, OTPAlgorithm.Sha1, digits));
    }

    [Fact]
    public void Generate_RejectsEmptySecret()
    {
        Assert.Null(HotpGenerator.Generate([], 0, OTPAlgorithm.Sha1, 6));
    }
}
