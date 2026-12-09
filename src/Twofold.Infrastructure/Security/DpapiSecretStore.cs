using System.Security.Cryptography;
using System.Text;

namespace Twofold.Infrastructure.Security;

/// <summary>
/// User-bound DPAPI secret store. Each account's raw secret bytes are encrypted with
/// <see cref="DataProtectionScope.CurrentUser"/> and stored in an isolated file under
/// <c>secrets/&lt;secretRef&gt;.bin</c> with restrictive NTFS ACLs.
/// </summary>
public sealed class DpapiSecretStore : ISecretStore
{
    private static readonly byte[] AppEntropy = Encoding.UTF8.GetBytes("Twofold.Windows.DPAPI.v1");
    private readonly string _secretsDirectory;

    public DpapiSecretStore(string? baseDirectory = null)
    {
        string root = baseDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Twofold");

        StoragePermissions.EnsureSecureDirectory(root);
        _secretsDirectory = Path.Combine(root, "secrets");
        StoragePermissions.EnsureSecureDirectory(_secretsDirectory);
    }

    public void Save(string secretRef, ReadOnlySpan<byte> secretBytes)
    {
        ValidateSecretRef(secretRef);
        if (secretBytes.IsEmpty)
            throw new ArgumentException("Secret bytes cannot be empty.", nameof(secretBytes));

        byte[] plainCopy = secretBytes.ToArray();
        byte[] protectedBytes;
        try
        {
            protectedBytes = ProtectedData.Protect(plainCopy, AppEntropy, DataProtectionScope.CurrentUser);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plainCopy);
        }

        string targetPath = GetSecretPath(secretRef);
        string tempPath = targetPath + ".tmp";

        File.WriteAllBytes(tempPath, protectedBytes);
        StoragePermissions.ApplyUserOnlyAcl(tempPath, isDirectory: false);
        File.Move(tempPath, targetPath, overwrite: true);
        StoragePermissions.ApplyUserOnlyAcl(targetPath, isDirectory: false);
    }

    public SecretLoadResult Load(string secretRef)
    {
        ValidateSecretRef(secretRef);
        string path = GetSecretPath(secretRef);
        if (!File.Exists(path))
            return SecretLoadResult.Missing();

        try
        {
            byte[] protectedBytes = File.ReadAllBytes(path);
            if (protectedBytes.Length == 0)
                return SecretLoadResult.Failed("Encrypted secret file is empty or corrupted.");

            byte[] plain = ProtectedData.Unprotect(protectedBytes, AppEntropy, DataProtectionScope.CurrentUser);
            return SecretLoadResult.Success(plain);
        }
        catch (CryptographicException ex)
        {
            return SecretLoadResult.Failed($"DPAPI decryption failed: {ex.Message}");
        }
        catch (IOException ex)
        {
            return SecretLoadResult.Failed($"Unable to read secret file: {ex.Message}");
        }
    }

    public bool Delete(string secretRef)
    {
        ValidateSecretRef(secretRef);
        string path = GetSecretPath(secretRef);
        if (!File.Exists(path))
            return true;

        try
        {
            // Best-effort overwrite before unlinking
            long len = new FileInfo(path).Length;
            if (len > 0 && len <= 1024 * 1024)
            {
                byte[] zeros = new byte[len];
                File.WriteAllBytes(path, zeros);
            }
            File.Delete(path);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool Exists(string secretRef)
    {
        ValidateSecretRef(secretRef);
        return File.Exists(GetSecretPath(secretRef));
    }

    public string GetSecretPath(string secretRef)
    {
        ValidateSecretRef(secretRef);
        return Path.Combine(_secretsDirectory, $"{secretRef}.bin");
    }

    private static void ValidateSecretRef(string secretRef)
    {
        if (string.IsNullOrWhiteSpace(secretRef) ||
            secretRef.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            secretRef.Contains("..", StringComparison.Ordinal))
        {
            throw new ArgumentException("Invalid secret reference identifier.", nameof(secretRef));
        }
    }
}
