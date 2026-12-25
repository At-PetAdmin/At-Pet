using System.Diagnostics;
using System.Text.Json.Nodes;
using AtPet.Gateway.Setup;

namespace AtPet.Gateway.Tests.Setup;

public sealed class ShellCommandTests : IDisposable
{
    readonly TempDirectory files = new();

    public void Dispose() => files.Dispose();

    [Theory]
    [InlineData(@"C:\Users\me\At-Pet\atpet-bridge.exe", "C:/Users/me/At-Pet/atpet-bridge.exe")]
    [InlineData(@"C:\Users\李\a_b\x.exe", "C:/Users/李/a_b/x.exe")]
    [InlineData(@"Q:\no such\place\x.exe", "\"Q:/no such/place/x.exe\"")]
    [InlineData(@"Q:\a&b\x.exe", "\"Q:/a&b/x.exe\"")]
    public void Quotes_only_what_needs_it(string path, string command) => Assert.Equal(command, ShellCommand.Program(path));

    [Theory]
    [InlineData("C:/a$b/x.exe")]
    [InlineData("C:/a%b/x.exe")]
    [InlineData("C:/a`b/x.exe")]
    [InlineData("C:/a!b/x.exe")]
    [InlineData("C:/a\"b/x.exe")]
    public void Refuses_what_a_shell_would_change(string path) =>
        Assert.Equal(SetupProblem.UnusablePath, Assert.Throws<SetupException>(() => ShellCommand.Program(path)).Problem);

    [Theory]
    [InlineData("plain", "cmd.exe", "/d /s /c \"{0}\"")]
    [InlineData("plain", "powershell.exe", "-NoProfile -Command {0}")]
    [InlineData("with (a) space & more", "cmd.exe", "/d /s /c \"{0}\"")]
    [InlineData("Jo Doe", @"C:\Program Files\Git\bin\bash.exe", "-c '{0}'")]
    [InlineData("plain", @"C:\Program Files\Git\bin\bash.exe", "-c '{0}'")]
    public void Shells_start_the_program(string folder, string shell, string arguments)
    {
        Assert.SkipUnless(!shell.StartsWith("C:") || File.Exists(shell), "Git Bash is not installed.");
        Directory.CreateDirectory(files[folder]);
        File.Copy(Path.Combine(Environment.SystemDirectory, "hostname.exe"), files[$"{folder}/program.exe"]);
        string command = string.Format(arguments, ShellCommand.Program(files[$"{folder}/program.exe"]));
        using var process = Process.Start(new ProcessStartInfo(shell, command) { RedirectStandardOutput = true, CreateNoWindow = true })!;
        Assert.Equal(Environment.MachineName, process.StandardOutput.ReadToEnd().Trim(), ignoreCase: true);
        process.WaitForExit();
    }

    /// <summary>GitHub Copilot refuses a tool when a preToolUse hook fails.</summary>
    [Theory]
    [InlineData("hostname.exe")]
    [InlineData("missing.exe")]
    public void A_copilot_hook_succeeds_even_if_the_program_does_not(string program)
    {
        // hostname fails when it is given an argument.
        File.Copy(Path.Combine(Environment.SystemDirectory, "hostname.exe"), files["hostname.exe"]);
        var hooks = JsonNode.Parse(CopilotHooks.Create(ShellCommand.Program(files[program]), ["preToolUse"]))!["hooks"]!;
        using var process = Process.Start(new ProcessStartInfo("powershell.exe", ["-NoProfile", "-Command", (string)hooks["preToolUse"]![0]!["powershell"]!])
        {
            RedirectStandardError = true, CreateNoWindow = true
        })!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }
}
