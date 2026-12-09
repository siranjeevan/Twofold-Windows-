namespace Twofold.Infrastructure.Security;

public enum SecretLoadStatus
{
    Found,
    NotFound,
    DecryptionFailed
}

public sealed record SecretLoadResult(
    SecretLoadStatus Status,
    byte[]? SecretBytes,
    string? ErrorMessage)
{
    public static SecretLoadResult Success(byte[] bytes) =>
        new(SecretLoadStatus.Found, bytes, null);

    public static SecretLoadResult Missing() =>
        new(SecretLoadStatus.NotFound, null, "Secret file was not found.");

    public static SecretLoadResult Failed(string error) =>
        new(SecretLoadStatus.DecryptionFailed, null, error);
}

/// <summary>
/// Abstraction for encrypted per-account secret storage.
/// </summary>
public interface ISecretStore
{
    void Save(string secretRef, ReadOnlySpan<byte> secretBytes);
    SecretLoadResult Load(string secretRef);
    bool Delete(string secretRef);
    bool Exists(string secretRef);
}
