using System.Runtime.Versioning;
using AtPet.Gateway.Setup;

namespace AtPet.Gateway.Tests.Setup;

[SupportedOSPlatform("windows")]
public sealed class AgentDetectorTests : IDisposable
{
    readonly TempDirectory files = new();

    public void Dispose() => files.Dispose();

    [Fact]
    public void Finds_commands_and_shortcuts()
    {
        files.Write("bin/claude.cmd", "");
        files.Write("bin/dsh.exe", "");
        files.Write("bin/readme.txt", "");
        CreateShortcut("Claude", files["bin/claude.cmd"]);
        CreateShortcut("My assistant", files.Write("apps/DSH.exe", ""));
        CreateShortcut("Trae", files.Write("apps/Trae.exe", ""));
        CreateShortcut("Gone", files["apps/windsurf.exe"]);
        CreateShortcut("Other", files.Write("apps/notepad.exe", ""));
        files.Write("desktop/broken.lnk", "not a shortcut");

        var found = new AgentDetector($"relative;;\"{files["bin"]}\";{files["missing"]}", [files["desktop"], files["missing"], ""]).Detect();

        Assert.Equal(3, found.Count);
        Assert.Equal(AgentPresence.Command, found["claudecode"]);
        Assert.Equal(AgentPresence.Command | AgentPresence.DesktopApp, found["deepseekharness"]);
        Assert.Equal(AgentPresence.DesktopApp, found["trae"]);
    }

    void CreateShortcut(string name, string target)
    {
        Directory.CreateDirectory(files["desktop"]);
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        dynamic shortcut = shell.CreateShortcut(files[$"desktop/{name}.lnk"]);
        shortcut.TargetPath = target;
        shortcut.Save();
    }
}
