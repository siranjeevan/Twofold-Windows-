using System.Web;
using Google.Protobuf;
using Twofold.Core.Models;

namespace Twofold.Core.OTP;

public sealed record MigrationEntryResult(
    bool IsSuccess,
    OTPAccountInput? Account,
    string? ErrorMessage,
    string DisplayName);

public sealed record GoogleMigrationResult(
    bool IsPayloadValid,
    string? PayloadError,
    IReadOnlyList<MigrationEntryResult> Entries)
{
    public IReadOnlyList<OTPAccountInput> ValidAccounts =>
        Entries.Where(e => e.IsSuccess && e.Account is not null).Select(e => e.Account!).ToList();

    public int SuccessCount => Entries.Count(e => e.IsSuccess);
    public int FailureCount => Entries.Count(e => !e.IsSuccess);
}

/// <summary>
/// Decodes Google Authenticator <c>otpauth-migration://offline?data=...</c> protobuf payloads.
/// Uses <see cref="CodedInputStream"/> with strict wire-type, bounds, enum, and secret-size validation.
/// </summary>
public static class GoogleMigrationParser
{
    public const int MaxPayloadBytes = 512 * 1024; // 512 KB decoded protobuf limit
    public const int MaxUriLength = 1024 * 1024;   // 1 MB URI limit
    public const int MaxSecretBytes = 1024;
    public const int MaxAccountsPerBatch = 1000;

    public static GoogleMigrationResult Parse(string? uriString)
    {
        if (string.IsNullOrWhiteSpace(uriString))
            return InvalidPayload("Migration URI is empty.");

        string trimmed = uriString.Trim();
        if (trimmed.Length > MaxUriLength)
            return InvalidPayload("Migration URI exceeds maximum allowed size.");

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            return InvalidPayload("Malformed migration URI.");

        if (!string.Equals(uri.Scheme, "otpauth-migration", StringComparison.OrdinalIgnoreCase))
            return InvalidPayload("URI scheme must be 'otpauth-migration://'.");

        if (!string.Equals(uri.Host, "offline", StringComparison.OrdinalIgnoreCase))
            return InvalidPayload("Migration URI host must be 'offline'.");

        var query = HttpUtility.ParseQueryString(uri.Query);
        string? rawData = query["data"];
        if (string.IsNullOrWhiteSpace(rawData))
            return InvalidPayload("Migration URI is missing the 'data' query parameter.");

        if (!TryDecodeUrlSafeBase64(rawData, out byte[] payloadBytes))
            return InvalidPayload("Migration payload is not valid URL-safe Base64.");

        if (payloadBytes.Length == 0)
            return InvalidPayload("Migration payload is empty.");

        if (payloadBytes.Length > MaxPayloadBytes)
            return InvalidPayload($"Migration payload exceeds {MaxPayloadBytes} bytes.");

        return ParseProtobuf(payloadBytes);
    }

    public static bool TryDecodeUrlSafeBase64(string input, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrWhiteSpace(input))
            return false;

        string normalized = input.Trim()
            .Replace('-', '+')
            .Replace('_', '/')
            .Replace(" ", string.Empty);

        int mod = normalized.Length % 4;
        if (mod == 1)
            return false; // Impossible Base64 length

        if (mod > 0)
            normalized = normalized + new string('=', 4 - mod);

        try
        {
            bytes = Convert.FromBase64String(normalized);
            return true;
        }
        catch (FormatException)
        {
            bytes = [];
            return false;
        }
    }

    private static GoogleMigrationResult ParseProtobuf(byte[] payloadBytes)
    {
        var entries = new List<MigrationEntryResult>();

        try
        {
            using var input = new CodedInputStream(payloadBytes);
            uint tag;
            while ((tag = input.ReadTag()) != 0)
            {
                int fieldNumber = WireFormat.GetTagFieldNumber(tag);
                var wireType = WireFormat.GetTagWireType(tag);

                if (fieldNumber == 1)
                {
                    if (wireType != WireFormat.WireType.LengthDelimited)
                        return InvalidPayload($"Invalid wire type {wireType} for otp_parameters field.");

                    if (entries.Count >= MaxAccountsPerBatch)
                        return InvalidPayload($"Batch exceeds maximum of {MaxAccountsPerBatch} accounts.");

                    var subBytes = input.ReadBytes();
                    entries.Add(ParseOtpParameters(subBytes.Span));
                }
                else
                {
                    // Known top-level fields: 2=version(varint), 3=batch_size(varint), 4=batch_index(varint), 5=batch_id(varint)
                    input.SkipLastField();
                }
            }
        }
        catch (InvalidProtocolBufferException ex)
        {
            return new GoogleMigrationResult(
                IsPayloadValid: false,
                PayloadError: $"Malformed protobuf payload: {ex.Message}",
                Entries: entries);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return new GoogleMigrationResult(
                IsPayloadValid: false,
                PayloadError: $"Invalid migration payload: {ex.Message}",
                Entries: entries);
        }

        if (entries.Count == 0)
            return InvalidPayload("Migration payload contained no OTP entries.");

        return new GoogleMigrationResult(true, null, entries);
    }

    private static MigrationEntryResult ParseOtpParameters(ReadOnlySpan<byte> entryBytes)
    {
        byte[]? secretBytes = null;
        string name = string.Empty;
        string issuer = string.Empty;
        OTPAlgorithm algorithm = OTPAlgorithm.Sha1;
        int digits = 6;
        OTPType type = OTPType.Totp;
        ulong counter = 0;
        string? entryError = null;

        try
        {
            using var input = new CodedInputStream(entryBytes.ToArray());
            uint tag;
            while ((tag = input.ReadTag()) != 0)
            {
                int fieldNumber = WireFormat.GetTagFieldNumber(tag);
                var wireType = WireFormat.GetTagWireType(tag);

                switch (fieldNumber)
                {
                    case 1: // bytes secret
                        if (wireType != WireFormat.WireType.LengthDelimited)
                        {
                            entryError ??= "Invalid wire type for secret.";
                            input.SkipLastField();
                            break;
                        }
                        secretBytes = input.ReadBytes().ToByteArray();
                        break;

                    case 2: // string name
                        if (wireType != WireFormat.WireType.LengthDelimited)
                        {
                            entryError ??= "Invalid wire type for name.";
                            input.SkipLastField();
                            break;
                        }
                        name = input.ReadString();
                        break;

                    case 3: // string issuer
                        if (wireType != WireFormat.WireType.LengthDelimited)
                        {
                            entryError ??= "Invalid wire type for issuer.";
                            input.SkipLastField();
                            break;
                        }
                        issuer = input.ReadString();
                        break;

                    case 4: // enum Algorithm
                        if (wireType != WireFormat.WireType.Varint)
                        {
                            entryError ??= "Invalid wire type for algorithm.";
                            input.SkipLastField();
                            break;
                        }
                        int algVal = input.ReadInt32();
                        switch (algVal)
                        {
                            case 0: // ALGORITHM_UNSPECIFIED
                            case 1: // ALGORITHM_SHA1
                                algorithm = OTPAlgorithm.Sha1;
                                break;
                            case 2: // ALGORITHM_SHA256
                                algorithm = OTPAlgorithm.Sha256;
                                break;
                            case 3: // ALGORITHM_SHA512
                                algorithm = OTPAlgorithm.Sha512;
                                break;
                            default:
                                entryError ??= $"Unsupported algorithm enum value ({algVal}).";
                                break;
                        }
                        break;

                    case 5: // enum DigitCount
                        if (wireType != WireFormat.WireType.Varint)
                        {
                            entryError ??= "Invalid wire type for digits.";
                            input.SkipLastField();
                            break;
                        }
                        int digitVal = input.ReadInt32();
                        switch (digitVal)
                        {
                            case 0: // DIGIT_COUNT_UNSPECIFIED
                            case 1: // DIGIT_COUNT_SIX
                                digits = 6;
                                break;
                            case 2: // DIGIT_COUNT_EIGHT
                                digits = 8;
                                break;
                            default:
                                entryError ??= $"Unsupported digit count enum value ({digitVal}).";
                                break;
                        }
                        break;

                    case 6: // enum OtpType
                        if (wireType != WireFormat.WireType.Varint)
                        {
                            entryError ??= "Invalid wire type for OTP type.";
                            input.SkipLastField();
                            break;
                        }
                        int typeVal = input.ReadInt32();
                        switch (typeVal)
                        {
                            case 0: // OTP_TYPE_UNSPECIFIED
                            case 2: // OTP_TYPE_TOTP
                                type = OTPType.Totp;
                                break;
                            case 1: // OTP_TYPE_HOTP
                                type = OTPType.Hotp;
                                break;
                            default:
                                entryError ??= $"Unsupported OTP type enum value ({typeVal}).";
                                break;
                        }
                        break;

                    case 7: // int64 counter
                        if (wireType != WireFormat.WireType.Varint)
                        {
                            entryError ??= "Invalid wire type for counter.";
                            input.SkipLastField();
                            break;
                        }
                        long rawCounter = input.ReadInt64();
                        if (rawCounter < 0)
                        {
                            entryError ??= "Negative HOTP counter is invalid.";
                            break;
                        }
                        counter = (ulong)rawCounter;
                        break;

                    default:
                        input.SkipLastField();
                        break;
                }
            }
        }
        catch (InvalidProtocolBufferException ex)
        {
            string display = BuildDisplayName(issuer, name);
            return new MigrationEntryResult(false, null, $"Malformed entry protobuf: {ex.Message}", display);
        }

        string displayName = BuildDisplayName(issuer, name);

        if (entryError is not null)
            return new MigrationEntryResult(false, null, entryError, displayName);

        if (secretBytes is null || secretBytes.Length == 0)
            return new MigrationEntryResult(false, null, "Entry is missing secret bytes.", displayName);

        if (secretBytes.Length > MaxSecretBytes)
            return new MigrationEntryResult(false, null, $"Secret exceeds maximum size of {MaxSecretBytes} bytes.", displayName);

        // Extract issuer from "Issuer:Label" in name if issuer field was empty
        string finalIssuer = issuer.Trim();
        string finalLabel = name.Trim();
        if (string.IsNullOrEmpty(finalIssuer) && finalLabel.Contains(':'))
        {
            int idx = finalLabel.IndexOf(':');
            finalIssuer = finalLabel[..idx].Trim();
            finalLabel = finalLabel[(idx + 1)..].Trim();
        }

        if (string.IsNullOrWhiteSpace(finalIssuer))
            finalIssuer = "Unknown";
        if (string.IsNullOrWhiteSpace(finalLabel))
            finalLabel = "Account";

        string base32Secret = Base32.Encode(secretBytes);

        return new MigrationEntryResult(
            IsSuccess: true,
            Account: new OTPAccountInput(
                Issuer: finalIssuer,
                Label: finalLabel,
                Base32Secret: base32Secret,
                Algorithm: algorithm,
                Digits: digits,
                Period: 30,
                Type: type,
                Counter: counter),
            ErrorMessage: null,
            DisplayName: $"{finalIssuer} ({finalLabel})");
    }

    private static string BuildDisplayName(string issuer, string name)
    {
        string i = issuer.Trim();
        string n = name.Trim();
        if (!string.IsNullOrEmpty(i) && !string.IsNullOrEmpty(n))
            return $"{i} ({n})";
        if (!string.IsNullOrEmpty(n))
            return n;
        if (!string.IsNullOrEmpty(i))
            return i;
        return "Unknown Account";
    }

    private static GoogleMigrationResult InvalidPayload(string error) =>
        new(IsPayloadValid: false, PayloadError: error, Entries: []);
}
