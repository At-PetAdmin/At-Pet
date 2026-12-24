using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.Versioning;
using System.Text;

namespace AtPet.Gateway;

public static class DesktopAgents
{
    // Only read the first IShellLinkW method. Never resolve or launch a shortcut.
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLink
    {
        [PreserveSig]
        int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size, IntPtr data, uint flags);
    }

    [SupportedOSPlatform("windows")]
    static string? Shortcut(string link)
    {
        object? item = null;
        try
        {
            var type = Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"), true)!;
            item = Activator.CreateInstance(type)!;
            ((IPersistFile)item).Load(link, 0);
            var path = new StringBuilder(32768);
            if (((IShellLink)item).GetPath(path, path.Capacity, IntPtr.Zero, 4) != 0) return null;
            var target = Environment.ExpandEnvironmentVariables(path.ToString());
            if (!Path.IsPathFullyQualified(target) || target.StartsWith('\\') || target.StartsWith('/') ||
                !target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(target)) return null;
            var name = Path.GetFileNameWithoutExtension(target);
            return name.Equals("dsh", StringComparison.OrdinalIgnoreCase) ? "deepseekharness" : Agent.Normalize(name);
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or IOException or ArgumentException)
        {
            return null;
        }
        finally { if (item != null) Marshal.ReleaseComObject(item); }
    }

    public static HashSet<string> Installed()
    {
        HashSet<string> found = [];
        if (OperatingSystem.IsWindows())
        {
            foreach (var folder in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory })
            {
                var dir = Environment.GetFolderPath(folder);
                if (dir.Length == 0 || dir.StartsWith('\\')) continue;
                try
                {
                    foreach (string path in Directory.EnumerateFiles(dir, "*.lnk"))
                        if (Shortcut(path) is { } key && Agent.All.Any(a => a.Key == key)) found.Add(key);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        if (OperatingSystem.IsMacOS())
        {
            foreach (var a in Agent.All)
                if (Directory.Exists("/Applications/" + a.DisplayName + ".app")) found.Add(a.Key);
        }
        return found;
    }
}
