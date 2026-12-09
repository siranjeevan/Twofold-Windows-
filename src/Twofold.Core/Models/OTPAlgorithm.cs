namespace Twofold.Core.Models;

/// <summary>
/// Defines the hash algorithm used for HMAC-based OTP code generation.
/// </summary>
public enum OTPAlgorithm
{
    Sha1,
    Sha256,
    Sha512
}

public static class OTPAlgorithmExtensions
{
    public static string ToCanonicalString(this OTPAlgorithm algorithm) => algorithm switch
    {
        OTPAlgorithm.Sha1 => "SHA1",
        OTPAlgorithm.Sha256 => "SHA256",
        OTPAlgorithm.Sha512 => "SHA512",
        _ => throw new ArgumentOutOfRangeException(nameof(algorithm), algorithm, null)
    };

    public static string ToDisplayName(this OTPAlgorithm algorithm) => algorithm switch
    {
        OTPAlgorithm.Sha1 => "SHA-1",
        OTPAlgorithm.Sha256 => "SHA-256",
        OTPAlgorithm.Sha512 => "SHA-512",
        _ => algorithm.ToString()
    };

    public static bool TryParse(string? value, out OTPAlgorithm algorithm)
    {
        algorithm = OTPAlgorithm.Sha1;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        switch (value.Trim().ToUpperInvariant())
        {
            case "SHA1":
            case "SHA-1":
                algorithm = OTPAlgorithm.Sha1;
                return true;
            case "SHA256":
            case "SHA-256":
                algorithm = OTPAlgorithm.Sha256;
                return true;
            case "SHA512":
            case "SHA-512":
                algorithm = OTPAlgorithm.Sha512;
                return true;
            default:
                return false;
        }
    }
}
