using System.Web;
using Twofold.Core.Models;

namespace Twofold.Core.OTP;

public sealed record OTPAuthParseResult(
    bool IsSuccess,
    OTPAccountInput? Account,
    string? ErrorMessage)
{
    public static OTPAuthParseResult Success(OTPAccountInput account) =>
        new(true, account, null);

    public static OTPAuthParseResult Failure(string error) =>
        new(false, null, error);
}

/// <summary>
/// Parser and validator for standard <c>otpauth://</c> URIs.
/// </summary>
public static class OTPAuthParser
{
    public const int MaxUriLength = 4096;

    /// <summary>
    /// Parses an <c>otpauth://totp/...</c> or <c>otpauth://hotp/...</c> URI.
    /// </summary>
    public static OTPAuthParseResult Parse(string? uriString)
    {
        if (string.IsNullOrWhiteSpace(uriString))
            return OTPAuthParseResult.Failure("URI is empty.");

        string trimmed = uriString.Trim();
        if (trimmed.Length > MaxUriLength)
            return OTPAuthParseResult.Failure($"URI exceeds maximum allowed length of {MaxUriLength} characters.");

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            return OTPAuthParseResult.Failure("Malformed URI syntax.");

        if (!string.Equals(uri.Scheme, "otpauth", StringComparison.OrdinalIgnoreCase))
            return OTPAuthParseResult.Failure("URI scheme must be 'otpauth://'.");

        if (!OTPTypeExtensions.TryParse(uri.Host, out var otpType))
            return OTPAuthParseResult.Failure($"Unsupported OTP type '{uri.Host}'. Expected 'totp' or 'hotp'.");

        // Path represents "/Issuer:Label" or "/Label"
        string rawPath = uri.AbsolutePath.Trim('/');
        string decodedPath;
        try
        {
            decodedPath = Uri.UnescapeDataString(rawPath);
        }
        catch (UriFormatException)
        {
            return OTPAuthParseResult.Failure("Malformed percent-encoding in account label.");
        }

        string pathIssuer = string.Empty;
        string parsedLabel = decodedPath;

        int colonIndex = decodedPath.IndexOf(':');
        if (colonIndex >= 0)
        {
            pathIssuer = decodedPath[..colonIndex].Trim();
            parsedLabel = decodedPath[(colonIndex + 1)..].Trim();
        }
        else
        {
            parsedLabel = parsedLabel.Trim();
        }

        if (string.IsNullOrWhiteSpace(uri.Query))
            return OTPAuthParseResult.Failure("URI is missing query parameters.");

        var query = HttpUtility.ParseQueryString(uri.Query);

        string? rawSecret = query["secret"];
        if (string.IsNullOrWhiteSpace(rawSecret))
            return OTPAuthParseResult.Failure("Missing required 'secret' parameter.");

        string normalizedSecret = rawSecret.Replace(" ", string.Empty).Replace("-", string.Empty);
        if (!Base32.TryDecodeNonEmpty(normalizedSecret, out _))
            return OTPAuthParseResult.Failure("Secret is not valid Base32.");

        string queryIssuer = query["issuer"]?.Trim() ?? string.Empty;

        var algorithm = OTPAlgorithm.Sha1;
        string? rawAlgorithm = query["algorithm"];
        if (!string.IsNullOrWhiteSpace(rawAlgorithm))
        {
            if (!OTPAlgorithmExtensions.TryParse(rawAlgorithm, out algorithm))
                return OTPAuthParseResult.Failure($"Unsupported algorithm '{rawAlgorithm}'.");
        }

        int digits = 6;
        string? rawDigits = query["digits"];
        if (!string.IsNullOrWhiteSpace(rawDigits))
        {
            if (!int.TryParse(rawDigits, out digits) || digits is < 6 or > 8)
                return OTPAuthParseResult.Failure($"Invalid digits '{rawDigits}'. Must be 6, 7, or 8.");
        }

        int period = 30;
        string? rawPeriod = query["period"];
        if (!string.IsNullOrWhiteSpace(rawPeriod))
        {
            if (!int.TryParse(rawPeriod, out period) || period < 1 || period > 86400)
                return OTPAuthParseResult.Failure($"Invalid period '{rawPeriod}'. Must be between 1 and 86400 seconds.");
        }

        ulong counter = 0;
        string? rawCounter = query["counter"];
        if (!string.IsNullOrWhiteSpace(rawCounter))
        {
            if (!ulong.TryParse(rawCounter, out counter))
                return OTPAuthParseResult.Failure($"Invalid HOTP counter '{rawCounter}'.");
        }

        string finalIssuer = string.IsNullOrEmpty(queryIssuer) ? pathIssuer : queryIssuer;
        if (string.IsNullOrWhiteSpace(finalIssuer))
            finalIssuer = "Unknown";

        string finalLabel = string.IsNullOrWhiteSpace(parsedLabel) ? "Account" : parsedLabel;

        return OTPAuthParseResult.Success(new OTPAccountInput(
            Issuer: finalIssuer,
            Label: finalLabel,
            Base32Secret: normalizedSecret.ToUpperInvariant(),
            Algorithm: algorithm,
            Digits: digits,
            Period: period,
            Type: otpType,
            Counter: counter));
    }
}
