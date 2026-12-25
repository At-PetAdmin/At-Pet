using System.Diagnostics;
using System.Text;

namespace AtPet.Bridge.Tests;

/// <summary>What only the real executable can show: its command line, its standard streams and its exit code.</summary>
public sealed class ProcessTests
{
    static async Task<(int ExitCode, byte[] Output, string Error)> RunAsync(string payload, params string[] args)
    {
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "atpet-bridge.exe"), args)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
            Environment = { ["AT_PET_URL"] = "http://example.com", ["AT_PET_HOME"] = AppContext.BaseDirectory }
        })!;
        await process.StandardInput.BaseStream.WriteAsync(Encoding.UTF8.GetBytes(payload), TestContext.Current.CancellationToken);
        process.StandardInput.Close();
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        await process.StandardOutput.BaseStream.CopyToAsync(output, TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        return (process.ExitCode, output.ToArray(), await error);
    }

    [Fact]
    public async Task Output_is_plain_UTF8()
    {
        var (exitCode, output, _) = await RunAsync("""{"session_id":"會話 😀"}""", "hook", "--profile", "zcode", "--hook", "Stop", "--print");
        Assert.Equal(0, exitCode);
        Assert.Equal("""{"sessionId":"會話 😀","agentApp":"zcode","event":"completed","source":"zcode"}""" + "\n", Encoding.UTF8.GetString(output));
        Assert.Equal((byte)'{', output[0]);
    }

    [Fact]
    public async Task Each_command_has_its_exit_code()
    {
        var runs = await Task.WhenAll(RunAsync("{}", "hook", "zcode", "Stop"), RunAsync("{}", "hook", "zcode", "Stop", "--strict"),
            RunAsync("", "mcp"), RunAsync("", "pack-pet"), RunAsync(""));
        Assert.Equal([0, 1, 1, 2, 2], runs.Select(run => run.ExitCode));
        Assert.All(runs, run => Assert.Empty(run.Output));
        Assert.Equal("", runs[0].Error);
        Assert.All(runs[1..], run => Assert.NotEqual("", run.Error));
    }
}
