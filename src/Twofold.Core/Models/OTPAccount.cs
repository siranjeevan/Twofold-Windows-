namespace Twofold.Core.Models;

/// <summary>
/// Represents a 2FA account's non-sensitive metadata.
/// Secret material is stored separately via DPAPI and referenced by <see cref="SecretRef"/>.
/// </summary>
public sealed record OTPAccount
{
    public required Guid Id { get; init; }
    public required string Issuer { get; init; }
    public required string Label { get; init; }
    public required string SecretRef { get; init; }
    public OTPAlgorithm Algorithm { get; init; } = OTPAlgorithm.Sha1;
    public int Digits { get; init; } = 6;
    public int Period { get; init; } = 30;
    public OTPType Type { get; init; } = OTPType.Totp;
    public ulong Counter { get; init; } = 0;
    public int SortOrder { get; init; } = 0;
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; init; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Represents a validated account specification ready to be persisted.
/// </summary>
public sealed record OTPAccountInput(
    string Issuer,
    string Label,
    string Base32Secret,
    OTPAlgorithm Algorithm = OTPAlgorithm.Sha1,
    int Digits = 6,
    int Period = 30,
    OTPType Type = OTPType.Totp,
    ulong Counter = 0);
