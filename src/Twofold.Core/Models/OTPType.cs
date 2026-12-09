namespace Twofold.Core.Models;

/// <summary>
/// Defines the type of One-Time Password.
/// </summary>
public enum OTPType
{
    Totp,
    Hotp
}

public static class OTPTypeExtensions
{
    public static string ToCanonicalString(this OTPType type) => type switch
    {
        OTPType.Totp => "totp",
        OTPType.Hotp => "hotp",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };

    public static bool TryParse(string? value, out OTPType type)
    {
        type = OTPType.Totp;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        switch (value.Trim().ToLowerInvariant())
        {
            case "totp":
                type = OTPType.Totp;
                return true;
            case "hotp":
                type = OTPType.Hotp;
                return true;
            default:
                return false;
        }
    }
}
