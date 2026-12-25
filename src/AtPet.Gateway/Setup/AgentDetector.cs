using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace AtPet.Gateway.Setup;

/// <summary>Finds installed Agents by looking at files only; nothing is started and no shortcut is resolved.</summary>
internal sealed class AgentDetector(string searchPath, IEnumerable<string> shortcutDirectories)
{
    public ImmutableDictionary<string, AgentPresence> Detect()
    {
        var found = ImmutableDictionary.CreateBuilder<string, AgentPresence>();
        string[] directories = [.. searchPath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(directory => directory.Trim('"')).Where(Path.IsPathFullyQualified).Distinct(StringComparer.OrdinalIgnoreCase)];
        foreach (var profile in AgentCatalog.Profiles)
            if (profile.Commands.Any(command => IsOnPath(command, directories))) found[profile.Key] = AgentPresence.Command;
        if (OperatingSystem.IsWindows())
            foreach (string key in FindDesktopApps()) found[key] = found.GetValueOrDefault(key) | AgentPresence.DesktopApp;
        return found.ToImmutable();
    }

    static bool IsOnPath(string command, string[] directories)
    {
        string[] extensions = OperatingSystem.IsWindows() ? [".exe", ".cmd", ".bat", ".ps1", ".com"] : [""];
        return directories.Any(directory => extensions.Any(extension => File.Exists(Path.Combine(directory, command + extension))));
    }

    [SupportedOSPlatform("windows")]
    List<string> FindDesktopApps()
    {
        List<string> keys = [];
        var thread = new Thread(() =>
        {
            foreach (string shortcut in shortcutDirectories.SelectMany(ShortcutsIn))
                if (AgentOf(shortcut) is { } key) keys.Add(key);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return keys;
    }

    static string[] ShortcutsIn(string directory)
    {
        // A redirected desktop can be a network folder that takes a long time to answer.
        if (directory == "" || directory.StartsWith('\\')) return [];
        try { return Directory.GetFiles(directory, "*.lnk"); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return []; }
    }

    [SupportedOSPlatform("windows")]
    static string? AgentOf(string shortcut)
    {
        try
        {
            if (ShellLink.ReadTarget(shortcut) is not { } target || !Path.IsPathFullyQualified(target) || target.StartsWith('\\')
                || !target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(target)) return null;
            string name = AgentCatalog.Token(Path.GetFileNameWithoutExtension(target));
            return AgentCatalog.Find(AgentCatalog.Normalize(name))?.Key
                ?? AgentCatalog.Profiles.FirstOrDefault(profile => profile.Commands.Contains(name))?.Key;
        }
        catch (Exception error) when (error is COMException or IOException or UnauthorizedAccessException) { return null; }
    }
}
