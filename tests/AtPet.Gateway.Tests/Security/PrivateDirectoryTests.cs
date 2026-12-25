using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using AtPet.Gateway.Security;

namespace AtPet.Gateway.Tests.Security;

[SupportedOSPlatform("windows")]
public sealed class PrivateDirectoryTests : IDisposable
{
    readonly TempDirectory files = new();

    public void Dispose() => files.Dispose();

    [Theory, InlineData(false), InlineData(true)]
    public void Only_the_user_and_SYSTEM_get_in(bool exists)
    {
        string path = files["a/b/private"];
        if (exists) Directory.CreateDirectory(path);
        PrivateDirectory.Prepare(path);
        var security = new DirectoryInfo(path).GetAccessControl();
        Assert.True(security.AreAccessRulesProtected);
        using var user = WindowsIdentity.GetCurrent();
        Assert.Equal([user.User!.Value, "S-1-5-18"], security.GetAccessRules(true, true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>().Select(rule => rule.IdentityReference.Value).Distinct().OrderDescending());
        File.WriteAllText(Path.Combine(path, "still usable"), "");
        PrivateDirectory.Prepare(path);
    }

    /// <summary>What comes with Windows is owned by TrustedInstaller, so it stands in for what another user prepared.</summary>
    [Fact]
    public void A_folder_of_somebody_else_is_refused_and_not_touched() => Assert.Throws<UnauthorizedAccessException>(
        () => PrivateDirectory.Prepare(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Cursors")));

    [Fact]
    public void A_link_is_refused()
    {
        Directory.CreateDirectory(files["target"]);
        // Unlike a symbolic link, a junction needs no special rights.
        using var made = Process.Start(new ProcessStartInfo("cmd.exe",
            $"/d /c mklink /J \"{files["link"]}\" \"{files["target"]}\"") { CreateNoWindow = true, RedirectStandardOutput = true })!;
        made.WaitForExit();
        Assert.Throws<InvalidDataException>(() => PrivateDirectory.Prepare(files["link"]));
        Directory.Delete(files["link"]);
    }
}
