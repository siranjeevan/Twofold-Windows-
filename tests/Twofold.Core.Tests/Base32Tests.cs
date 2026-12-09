using System.Text;
using Twofold.Core.OTP;
using Xunit;

namespace Twofold.Core.Tests;

public class Base32Tests
{
    [Theory]
    [InlineData("", "")]
    [InlineData("f", "MY======")]
    [InlineData("fo", "MZXQ====")]
    [InlineData("foo", "MZXW6===")]
    [InlineData("foob", "MZXW6YQ=")]
    [InlineData("fooba", "MZXW6YTB")]
    [InlineData("foobar", "MZXW6YTBOI======")]
    public void EncodeAndDecode_MatchesRfc4648Vectors(string plain, string encoded)
    {
        byte[] raw = Encoding.ASCII.GetBytes(plain);
        Assert.Equal(encoded, Base32.Encode(raw));

        Assert.True(Base32.TryDecode(encoded, out byte[] decoded));
        Assert.Equal(raw, decoded);
    }

    [Theory]
    [InlineData("mzxw6ytb", "fooba")]
    [InlineData("MZXW 6YTB", "fooba")]
    [InlineData("mzxw-6ytb-oi", "foobar")]
    [InlineData("MZXW6", "foo")]
    public void Decode_HandlesFormattingAndMissingPadding(string input, string expectedPlain)
    {
        Assert.True(Base32.TryDecode(input, out byte[] decoded));
        Assert.Equal(Encoding.ASCII.GetBytes(expectedPlain), decoded);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("INVALID1")]   // '1' is not in Base32 alphabet
    [InlineData("INVALID0")]   // '0' is not in Base32 alphabet
    [InlineData("INVALID8")]   // '8' is not in Base32 alphabet
    [InlineData("MZXW=YTB")]   // '=' in the middle
    [InlineData("A")]          // Invalid length (mod 8 == 1)
    [InlineData("ABC")]        // Invalid length (mod 8 == 3)
    [InlineData("ABCDEF")]     // Invalid length (mod 8 == 6)
    [InlineData("MY=====")]    // Not a multiple of 8 when padded
    [InlineData("MZXW6Y==")]   // Invalid pad count (2)
    [InlineData("========")]   // Padding only
    public void Decode_RejectsInvalidInput(string? input)
    {
        Assert.False(Base32.TryDecode(input, out _));
    }
}
