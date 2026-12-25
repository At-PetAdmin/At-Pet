using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace AtPet.Gateway.Security;

/// <summary>A folder only the current user and SYSTEM can open.</summary>
internal static class PrivateDirectory
{
    /// <summary>Creates it, or closes it to everybody else if it exists.</summary>
    /// <exception cref="UnauthorizedAccessException">It belongs to another user, who could have put anything there.</exception>
    /// <exception cref="InvalidDataException">It is a link to some other place.</exception>
    public static void Prepare(string path)
    {
        var info = new DirectoryInfo(path);
        RejectLink(info);
        if (OperatingSystem.IsWindows())
        {
            // With its permissions from the start, so that there is no moment in which others get in.
            if (!info.Exists)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(info.FullName))!);
                info.Create(OnlyCurrentUser());
                info.Refresh();
                RejectLink(info);
            }
            RejectOtherOwner(info);
            info.SetAccessControl(OnlyCurrentUser());
        }
        else
        {
            info.Create();
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    public static void RejectLink(FileSystemInfo entry)
    {
        if (entry.LinkTarget is not null || entry.Exists && entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException($"{entry.FullName} must not be a link.");
    }

    [SupportedOSPlatform("windows")]
    static DirectorySecurity OnlyCurrentUser()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var sid in new[] { identity.User!, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null) })
        {
            security.AddAccessRule(new(sid, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        }
        return security;
    }

    [SupportedOSPlatform("windows")]
    static void RejectOtherOwner(DirectoryInfo info)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var owner = (SecurityIdentifier?)info.GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier));
        // Windows can be set up so that what an administrator creates belongs to the group.
        if (owner is null || owner != identity.User && !owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)
            && !owner.IsWellKnown(WellKnownSidType.LocalSystemSid))
            throw new UnauthorizedAccessException($"{info.FullName} belongs to another user.");
    }
}
