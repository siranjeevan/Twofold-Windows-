using Twofold.Core.Models;
using Twofold.Core.OTP;
using Xunit;

namespace Twofold.Core.Tests;

public class OTPAuthParserTests
{
    [Fact]
    public void Parse_ValidTotpUri_ExtractsAllFields()
    {
        const string uri = "otpauth://totp/GitHub:alice%40example.com?secret=JBSWY3DPEHPK3PXP&issuer=GitHub%20Inc&algorithm=SHA256&digits=8&period=60";

        var result = OTPAuthParser.Parse(uri);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Account);
        Assert.Equal(OTPType.Totp, result.Account!.Type);
        Assert.Equal("GitHub Inc", result.Account.Issuer);
        Assert.Equal("alice@example.com", result.Account.Label);
        Assert.Equal("JBSWY3DPEHPK3PXP", result.Account.Base32Secret);
        Assert.Equal(OTPAlgorithm.Sha256, result.Account.Algorithm);
        Assert.Equal(8, result.Account.Digits);
        Assert.Equal(60, result.Account.Period);
    }

    [Fact]
    public void Parse_ValidHotpUri_ExtractsCounter()
    {
        const string uri = "otpauth://hotp/Corp:bob?secret=JBSWY3DPEHPK3PXP&counter=42";

        var result = OTPAuthParser.Parse(uri);

        Assert.True(result.IsSuccess);
        Assert.Equal(OTPType.Hotp, result.Account!.Type);
        Assert.Equal("Corp", result.Account.Issuer);
        Assert.Equal("bob", result.Account.Label);
        Assert.Equal(42UL, result.Account.Counter);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://example.com")]
    [InlineData("otpauth://unknown/Test:a?secret=JBSWY3DPEHPK3PXP")]
    [InlineData("otpauth://totp/Test:a")]
    [InlineData("otpauth://totp/Test:a?secret=INVALID1")]
    [InlineData("otpauth://totp/Test:a?secret=JBSWY3DPEHPK3PXP&digits=5")]
    [InlineData("otpauth://totp/Test:a?secret=JBSWY3DPEHPK3PXP&period=0")]
    [InlineData("otpauth://totp/Test:a?secret=JBSWY3DPEHPK3PXP&algorithm=MD5")]
    [InlineData("otpauth://hotp/Test:a?secret=JBSWY3DPEHPK3PXP&counter=-1")]
    public void Parse_InvalidUris_FailWithError(string? uri)
    {
        var result = OTPAuthParser.Parse(uri);
        Assert.False(result.IsSuccess);
        Assert.Null(result.Account);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }
}
