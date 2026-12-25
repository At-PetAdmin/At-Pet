using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using AtPet.Bridge.Client;
using AtPet.Bridge.Json;

namespace AtPet.Bridge.Launch;

/// <summary>
/// Runs MiMoAgent, which has no hooks, and reports the start and the end of the run. MiMoAgent keeps this
/// console, its input and its output, and its exit code becomes ours.
/// </summary>
internal static class MimoAgentCommand
{
    const string AgentApp = "xiaomimimoagent";
    const int NotStarted = 127, Interrupted = 130;
    public const string Usage = "run-mimoagent [--url http://127.0.0.1:8765] [mimoagent arguments...]";

    public static async Task<int> RunAsync(string[] args, CommandHost host, string program = "mimoagent")
    {
        // Only in first place. Anything later belongs to MiMoAgent.
        string? url = null;
        if (args is ["--url", var given, ..]) (url, args) = (given, args[2..]);
        var run = new RunReporter(host, url ?? host.Setting("AT_PET_URL") ?? AtPetClient.DefaultOrigin);
        var started = run.ReportAsync("session_start");

        // Windows sends Ctrl+C to every process in the console, so MiMoAgent already has it. This process only
        // has to outlive MiMoAgent to report how the run ended.
        bool interrupted = false;
        void KeepRunning(PosixSignalContext signal) => signal.Cancel = interrupted = true;
        using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, KeepRunning);
        using var quit = PosixSignalRegistration.Create(PosixSignal.SIGQUIT, KeepRunning);
        // Closing the window is different: Windows ends this process as soon as the handler returns.
        var reported = new TaskCompletionSource();
        using var hangUp = PosixSignalRegistration.Create(PosixSignal.SIGHUP, signal =>
        {
            KeepRunning(signal);
            reported.Task.Wait();
        });

        int? exitCode = null;
        try
        {
            using var agent = Process.Start(new ProcessStartInfo(Locate(program, host), args) { UseShellExecute = false })!;
            await agent.WaitForExitAsync();
            exitCode = agent.ExitCode;
        }
        catch (Exception problem) when (problem is Win32Exception or FileNotFoundException)
        {
            host.WriteError($"Could not run {program}: {problem.Message}");
        }

        await started;
        await run.ReportAsync(interrupted ? "cancelled" : exitCode == 0 ? "done" : "error");
        reported.SetResult();
        return exitCode is not { } code ? NotStarted : interrupted ? Interrupted : code;
    }

    // Windows would try the current directory first, which may be a repository nobody has reviewed yet.
    static string Locate(string program, CommandHost host)
    {
        string file = OperatingSystem.IsWindows() ? program + ".exe" : program;
        return (host.Setting("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(folder => folder.Trim('"')).Where(Path.IsPathFullyQualified)
            .Select(folder => Path.Combine(folder, file)).FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException($"{file} is not on the PATH.");
    }

    sealed class RunReporter(CommandHost host, string url)
    {
        readonly string sessionId = Guid.NewGuid().ToString();
        int sequence;

        public async Task ReportAsync(string name)
        {
            sequence++;
            try
            {
                using var client = new AtPetClient(AtPetClient.ParseOrigin(url),
                    AgentApp, TimeSpan.FromSeconds(1), host);
                await client.SendAsync(HttpMethod.Post, "/agent/event", new()
                {
                    ["agentApp"] = AgentApp,
                    ["sessionId"] = sessionId,
                    ["event"] = name,
                    ["runId"] = sessionId,
                    ["sequence"] = sequence,
                    ["eventId"] = Guid.NewGuid().ToString(),
                    ["turnStart"] = sequence == 1
                });
            }
            catch (AtPetException)
            {
                // The user came to run MiMoAgent, with or without a pet.
            }
        }
    }
}
