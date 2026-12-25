using System.Security.Cryptography;
using AtPet.Gateway.Security;

namespace AtPet.Gateway.Setup;

/// <summary>Keeps a copy of atpet-bridge.exe at a place that survives moving or updating the app.</summary>
internal sealed class BridgeInstaller(string source, string directory)
{
    const string FileName = "atpet-bridge.exe";
    /// <summary>The update after the start and a setup by the user may meet.</summary>
    readonly Lock gate = new();

    public string Executable { get; } = Path.Combine(directory, FileName);

    /// <summary>Works while a hook is running the installed copy.</summary>
    public void Install()
    {
        lock (gate) Update();
    }

    void Update()
    {
        PrivateDirectory.Prepare(directory);
        DeleteLeftovers();
        if (IsCurrent()) return;
        string unique = Guid.NewGuid().ToString("N");
        string next = $"{Executable}.{unique}.new", previous = $"{Executable}.{unique}.old";
        try
        {
            File.Copy(source, next);
            if (!File.Exists(Executable))
            {
                File.Move(next, Executable);
                return;
            }
            // Windows does not overwrite a running program, but lets it be renamed.
            File.Move(Executable, previous);
            try { File.Move(next, Executable); }
            catch
            {
                File.Move(previous, Executable);
                throw;
            }
        }
        finally
        {
            TryDelete(next);
            TryDelete(previous);
        }
    }

    bool IsCurrent()
    {
        if (!File.Exists(Executable)) return false;
        using FileStream installed = File.OpenRead(Executable), shipped = File.OpenRead(source);
        return installed.Length == shipped.Length && SHA256.HashData(installed).AsSpan().SequenceEqual(SHA256.HashData(shipped));
    }

    /// <summary>Copies that were still running during an earlier update.</summary>
    void DeleteLeftovers()
    {
        // By default Windows rules apply, where "name.*" also matches "name" itself.
        var options = new EnumerationOptions { MatchType = MatchType.Simple };
        foreach (string file in Directory.GetFiles(directory, FileName + ".*", options)) TryDelete(file);
    }

    static void TryDelete(string file)
    {
        try
        {
            // A copy of a write-protected file is write-protected as well, and Windows does not delete those.
            if (File.Exists(file)) File.SetAttributes(file, FileAttributes.Normal);
            File.Delete(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
