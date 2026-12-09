using System.Buffers.Binary;
using System.Security.Cryptography;
using Twofold.Core.Models;

namespace Twofold.Core.OTP;

/// <summary>
/// RFC 4226 HMAC-Based One-Time Password (HOTP) generator.
/// </summary>
public static class HotpGenerator
{
    private static readonly int[] Pow10 =
    [
        1,
        10,
        100,
        1_000,
        10_000,
        100_000,
        1_000_000,
        10_000_000,
        100_000_000
    ];

    /// <summary>
    /// Generates an HOTP code for the given secret, 64-bit counter, hash algorithm, and digit count (6, 7, or 8).
    /// </summary>
    public static string? Generate(
        ReadOnlySpan<byte> secret,
        ulong counter,
        OTPAlgorithm algorithm = OTPAlgorithm.Sha1,
        int digits = 6)
    {
        if (secret.IsEmpty || digits is < 6 or > 8)
            return null;

        Span<byte> counterBytes = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(counterBytes, counter);

        Span<byte> hash = stackalloc byte[64]; // Max size is SHA-512 (64 bytes)
        int hashLength;

        switch (algorithm)
        {
            case OTPAlgorithm.Sha1:
                hashLength = HMACSHA1.HashData(secret, counterBytes, hash);
                break;
            case OTPAlgorithm.Sha256:
                hashLength = HMACSHA256.HashData(secret, counterBytes, hash);
                break;
            case OTPAlgorithm.Sha512:
                hashLength = HMACSHA512.HashData(secret, counterBytes, hash);
                break;
            default:
                return null;
        }

        if (hashLength < 20)
            return null;

        int offset = hash[hashLength - 1] & 0x0F;
        if (offset + 4 > hashLength)
            return null;

        uint binaryCode =
            ((uint)(hash[offset] & 0x7F) << 24) |
            ((uint)hash[offset + 1] << 16) |
            ((uint)hash[offset + 2] << 8) |
            hash[offset + 3];

        CryptographicOperations.ZeroMemory(hash);
        CryptographicOperations.ZeroMemory(counterBytes);

        uint otp = binaryCode % (uint)Pow10[digits];
        return otp.ToString($"D{digits}");
    }
}
