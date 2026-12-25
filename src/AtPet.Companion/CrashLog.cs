using System.Reflection;
using System.Runtime.InteropServices;

namespace AtPet.Companion;

/// <summary>Keeps the last few problems as text files for bug reports. Never throws. Thread safe.</summary>
public sealed class CrashLog(string directory, TimeProvider time)
{
    const int Kept = 10;

    static readonly string Program = $"At-Pet {typeof(CrashLog).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion}"
        + $", {RuntimeInformation.ProcessArchitecture}, {RuntimeInformation.OSDescription}";

    readonly Lock gate = new();
    Exception? lastError;
    string lastProblem = "";
    string? lastFile;

    /// <param name="source">Where the problem was noticed.</param>
    /// <returns>The file that describes the problem, or null when it cannot be written.</returns>
    public string? Write(string source, Exception error)
    {
        string problem = $"{source}\n{error}\n";
        lock (gate)
        {
            // What fails again every second must not push out everything else, and an error that ends the process is
            // noticed in several places on its way out.
            if (error == lastError || problem == lastProblem) return lastFile;
            (lastError, lastProblem, lastFile) = (error, problem, null);
            var now = time.GetUtcNow();
            string file = Path.Combine(directory, $"crash-{now:yyyyMMdd-HHmmss-fffffff}.log");
            try
            {
                Directory.CreateDirectory(directory);
                File.WriteAllText(file, $"{now:O}\n{Program}\n{problem}");
                lastFile = file;
                foreach (string old in Directory.GetFiles(directory, "crash-*.log").OrderDescending(StringComparer.Ordinal).Skip(Kept)) File.Delete(old);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
            return lastFile;
        }
    }
}
