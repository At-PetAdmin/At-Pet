using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace AtPet.Companion;

public enum UsageAction { SignIn, Preview, Upload }

public static class TokensCli
{
    public static string? Find()
    {
        var pathDirs = (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(Path.IsPathFullyQualified)
            .ToArray();

        if (OperatingSystem.IsWindows())
        {
            foreach (var dir in pathDirs)
            {
                string exe = Path.Combine(dir, "tokens.exe");
                if (File.Exists(exe)) return exe;
            }
            var prefixes = new List<string>();
            foreach (var dir in pathDirs)
            {
                if (File.Exists(Path.Combine(dir, "tokens.cmd"))) prefixes.Add(dir);
            }
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (Path.IsPathFullyQualified(roaming)) prefixes.Add(Path.Combine(roaming, "npm"));

            string[] archs = RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                ? ["arm64", "x64"] : ["x64"];
            foreach (var prefix in prefixes)
            {
                string modules = Path.Combine(prefix, "node_modules");
                foreach (var arch in archs)
                {
                    string rel = Path.Combine($"tokens-cli-win32-{arch}-msvc", "bin", "tokens.exe");
                    string direct = Path.Combine(modules, rel);
                    if (File.Exists(direct)) return direct;
                    string nested = Path.Combine(modules, "tokens-cli", "node_modules", rel);
                    if (File.Exists(nested)) return nested;
                }
            }
            return null;
        }

        foreach (var dir in pathDirs)
        {
            string bin = Path.Combine(dir, "tokens");
            if (File.Exists(bin)) return bin;
        }
        return null;
    }

    internal static ProcessStartInfo Command(string executable, UsageAction action)
    {
        var info = new ProcessStartInfo(executable)
        {
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        info.Environment["NO_COLOR"] = "1";
        string[] args = action switch
        {
            UsageAction.SignIn => ["login"],
            UsageAction.Preview => ["submit", "--dry-run"],
            UsageAction.Upload => ["submit"],
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        return info;
    }

    public static async Task<int> RunAsync(string executable, UsageAction action, Action<string> show, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        using var process = Process.Start(Command(executable, action)) ?? throw new InvalidOperationException();
        process.StandardInput.Close();
        using var registration = stop.Register(() =>
        {
            try { process.Kill(entireProcessTree: true); }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException) { }
        });
        var output = new StringBuilder();
        // Both readers resume on the caller's UI context. Keep only a bounded tail.
        async Task Drain(StreamReader reader)
        {
            char[] buffer = new char[4096];
            while (await reader.ReadAsync(buffer.AsMemory()) is > 0 and var n)
            {
                output.Append(buffer, 0, n);
                if (output.Length > 65536) output.Remove(0, output.Length - 65536);
                show(output.ToString());
            }
        }
        await Task.WhenAll(Drain(process.StandardOutput), Drain(process.StandardError), process.WaitForExitAsync());
        stop.ThrowIfCancellationRequested();
        return process.ExitCode;
    }
}
