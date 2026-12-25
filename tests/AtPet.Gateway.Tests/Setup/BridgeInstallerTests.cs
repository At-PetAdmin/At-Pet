using System.Diagnostics;
using AtPet.Gateway.Setup;

namespace AtPet.Gateway.Tests.Setup;

public sealed class BridgeInstallerTests : IDisposable
{
    readonly TempDirectory files = new();
    readonly BridgeInstaller installer;

    public BridgeInstallerTests() => installer = new(files["app/atpet-bridge.exe"], files["bridge"]);

    public void Dispose() => files.Dispose();

    string[] Installed => [.. Directory.GetFiles(files["bridge"]).Select(file => Path.GetFileName(file)!)];

    [Fact]
    public void Installs_updates_and_skips_identical_files()
    {
        files.Write("app/atpet-bridge.exe", "one");
        installer.Install();
        Assert.Equal("one", File.ReadAllText(installer.Executable));
        var written = DateTime.UtcNow.AddDays(-1);
        File.SetLastWriteTimeUtc(installer.Executable, written);
        installer.Install();
        Assert.Equal(written, File.GetLastWriteTimeUtc(installer.Executable));
        files.Write("app/atpet-bridge.exe", "two");
        installer.Install();
        Assert.Equal("two", File.ReadAllText(installer.Executable));
        Assert.Equal(["atpet-bridge.exe"], Installed);
    }

    [Fact]
    public void Replaces_a_running_bridge_and_cleans_up_later()
    {
        // Waits for input, like a bridge that is relaying a permission.
        string program = Path.Combine(Environment.SystemDirectory, "sort.exe");
        Directory.CreateDirectory(files["app"]);
        File.Copy(program, files["app/atpet-bridge.exe"]);
        installer.Install();
        using var running = Process.Start(new ProcessStartInfo(installer.Executable)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true
        })!;
        try
        {
            files.Write("app/atpet-bridge.exe", "new");
            installer.Install();
            Assert.Equal("new", File.ReadAllText(installer.Executable));
            Assert.Equal(2, Installed.Length);
            Assert.False(running.HasExited);
        }
        finally
        {
            running.StandardInput.Close();
            running.WaitForExit();
        }
        installer.Install();
        Assert.Equal(["atpet-bridge.exe"], Installed);
    }

    [Fact]
    public void Write_protected_files_do_not_pile_up()
    {
        for (int version = 1; version <= 3; version++)
        {
            if (File.Exists(files["app/atpet-bridge.exe"])) File.SetAttributes(files["app/atpet-bridge.exe"], FileAttributes.Normal);
            File.SetAttributes(files.Write("app/atpet-bridge.exe", $"{version}"), FileAttributes.ReadOnly);
            installer.Install();
            Assert.Equal($"{version}", File.ReadAllText(installer.Executable));
            Assert.Equal(["atpet-bridge.exe"], Installed);
        }
        File.SetAttributes(files["app/atpet-bridge.exe"], FileAttributes.Normal);
        File.SetAttributes(installer.Executable, FileAttributes.Normal);
    }

    [Fact]
    public void A_missing_source_leaves_the_installed_bridge_alone()
    {
        files.Write("bridge/atpet-bridge.exe", "working");
        Assert.ThrowsAny<IOException>(installer.Install);
        Assert.Equal("working", File.ReadAllText(installer.Executable));
    }
}
