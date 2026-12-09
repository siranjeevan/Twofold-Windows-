using System.Text;
using Google.Protobuf;
using Twofold.Core.Models;
using Twofold.Core.OTP;
using Xunit;

namespace Twofold.Core.Tests;

public class GoogleMigrationParserTests
{
    private static byte[] BuildOtpParameters(
        byte[]? secret,
        string? name,
        string? issuer,
        int? algorithm = null,
        int? digits = null,
        int? type = null,
        long? counter = null)
    {
        using var ms = new MemoryStream();
        using var output = new CodedOutputStream(ms, leaveOpen: true);
        if (secret is not null)
        {
            output.WriteTag(1, WireFormat.WireType.LengthDelimited);
            output.WriteBytes(ByteString.CopyFrom(secret));
        }
        if (name is not null)
        {
            output.WriteTag(2, WireFormat.WireType.LengthDelimited);
            output.WriteString(name);
        }
        if (issuer is not null)
        {
            output.WriteTag(3, WireFormat.WireType.LengthDelimited);
            output.WriteString(issuer);
        }
        if (algorithm is not null)
        {
            output.WriteTag(4, WireFormat.WireType.Varint);
            output.WriteInt32(algorithm.Value);
        }
        if (digits is not null)
        {
            output.WriteTag(5, WireFormat.WireType.Varint);
            output.WriteInt32(digits.Value);
        }
        if (type is not null)
        {
            output.WriteTag(6, WireFormat.WireType.Varint);
            output.WriteInt32(type.Value);
        }
        if (counter is not null)
        {
            output.WriteTag(7, WireFormat.WireType.Varint);
            output.WriteInt64(counter.Value);
        }
        output.Flush();
        return ms.ToArray();
    }

    private static string BuildMigrationUri(params byte[][] entries)
    {
        using var ms = new MemoryStream();
        using var output = new CodedOutputStream(ms, leaveOpen: true);
        foreach (var entry in entries)
        {
            output.WriteTag(1, WireFormat.WireType.LengthDelimited);
            output.WriteBytes(ByteString.CopyFrom(entry));
        }
        output.WriteTag(2, WireFormat.WireType.Varint);
        output.WriteInt32(1); // version
        output.Flush();

        string urlSafeBase64 = Convert.ToBase64String(ms.ToArray())
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

        return $"otpauth-migration://offline?data={urlSafeBase64}";
    }

    [Fact]
    public void Parse_ValidMultiAccountPayload_DecodesAllEntries()
    {
        byte[] secret1 = Encoding.ASCII.GetBytes("12345678901234567890");
        byte[] secret2 = Encoding.ASCII.GetBytes("ABCDEFGHIJ");

        string uri = BuildMigrationUri(
            BuildOtpParameters(secret1, "alice@example.com", "GitHub", algorithm: 2, digits: 2, type: 2),
            BuildOtpParameters(secret2, "bob@corp.local", "Corp", algorithm: 1, digits: 1, type: 1, counter: 7));

        var result = GoogleMigrationParser.Parse(uri);

        Assert.True(result.IsPayloadValid);
        Assert.Equal(2, result.SuccessCount);
        Assert.Equal(0, result.FailureCount);

        var first = result.ValidAccounts[0];
        Assert.Equal("GitHub", first.Issuer);
        Assert.Equal("alice@example.com", first.Label);
        Assert.Equal(OTPAlgorithm.Sha256, first.Algorithm);
        Assert.Equal(8, first.Digits);
        Assert.Equal(OTPType.Totp, first.Type);
        Assert.Equal(Base32.Encode(secret1), first.Base32Secret);

        var second = result.ValidAccounts[1];
        Assert.Equal("Corp", second.Issuer);
        Assert.Equal(OTPType.Hotp, second.Type);
        Assert.Equal(7UL, second.Counter);
    }

    [Fact]
    public void Parse_PartialFailureInBatch_PreservesValidEntries()
    {
        byte[] validSecret = Encoding.ASCII.GetBytes("1234567890");
        string uri = BuildMigrationUri(
            BuildOtpParameters(validSecret, "good@example.com", "GoodService", algorithm: 1, digits: 1, type: 2),
            BuildOtpParameters(validSecret, "bad@example.com", "LegacyMD5", algorithm: 4, digits: 1, type: 2),
            BuildOtpParameters(null, "missing@example.com", "NoSecret"));

        var result = GoogleMigrationParser.Parse(uri);

        Assert.True(result.IsPayloadValid);
        Assert.Equal(1, result.SuccessCount);
        Assert.Equal(2, result.FailureCount);
        Assert.Single(result.ValidAccounts);
        Assert.Equal("GoodService", result.ValidAccounts[0].Issuer);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("otpauth://totp/Test:a?secret=JBSWY3DPEHPK3PXP")]
    [InlineData("otpauth-migration://online?data=AAAA")]
    [InlineData("otpauth-migration://offline")]
    [InlineData("otpauth-migration://offline?data=!!!invalid_base64!!!")]
    [InlineData("otpauth-migration://offline?data=A")]
    public void Parse_MalformedPayloads_ReturnInvalid(string? uri)
    {
        var result = GoogleMigrationParser.Parse(uri);
        Assert.False(result.IsPayloadValid);
        Assert.Empty(result.ValidAccounts);
    }
}
