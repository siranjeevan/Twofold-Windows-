using System.Security.AccessControl;
using System.Security.Principal;

namespace Twofold.Infrastructure.Security;

/// <summary>
/// Applies restrictive NTFS access control lists so only the current Windows user and SYSTEM
/// can access Twofold's database and DPAPI secret files.
/// </summary>
public static class StoragePermissions
{
    public static void EnsureSecureDirectory(string directoryPath)
    {
        Directory.CreateDirectory(directoryPath);
        ApplyUserOnlyAcl(directoryPath, isDirectory: true);
    }

    public static void ApplyUserOnlyAcl(string path, bool isDirectory)
    {
        try
        {
            var currentUser = WindowsIdentity.GetCurrent().User;
            if (currentUser is null)
                return;

            var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);

            if (isDirectory)
            {
                var dirInfo = new DirectoryInfo(path);
                var security = dirInfo.GetAccessControl();
                security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
                foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
                {
                    security.RemoveAccessRule(rule);
                }

                security.AddAccessRule(new FileSystemAccessRule(
                    currentUser,
                    FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,
                    AccessControlType.Allow));

                security.AddAccessRule(new FileSystemAccessRule(
                    systemSid,
                    FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,
                    AccessControlType.Allow));

                dirInfo.SetAccessControl(security);
            }
            else if (File.Exists(path))
            {
                var fileInfo = new FileInfo(path);
                var security = fileInfo.GetAccessControl();
                security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
                foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
                {
                    security.RemoveAccessRule(rule);
                }

                security.AddAccessRule(new FileSystemAccessRule(
                    currentUser,
                    FileSystemRights.FullControl,
                    AccessControlType.Allow));

                security.AddAccessRule(new FileSystemAccessRule(
                    systemSid,
                    FileSystemRights.FullControl,
                    AccessControlType.Allow));

                fileInfo.SetAccessControl(security);
            }
        }
        catch
        {
            // Non-NTFS volumes or restricted environments may not support ACL updates.
        }
    }
}
