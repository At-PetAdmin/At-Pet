using System.Text;

namespace AtPet.Bridge;

/// <summary>What a command takes from the process around it, so that tests can run commands in-process.</summary>
internal sealed record CommandHost
{
    public required Stream Input { get; init; }
    public required Stream Output { get; init; }
    public required Stream Error { get; init; }
    public required string WorkingDirectory { get; init; }
    public required Func<string, string?> Variable { private get; init; }
    public TimeProvider Time { get; init; } = TimeProvider.System;

    public static CommandHost ForProcess() => new()
    {
        Input = Console.IsInputRedirected ? Console.OpenStandardInput() : Stream.Null,
        Output = Console.OpenStandardOutput(),
        Error = Console.OpenStandardError(),
        WorkingDirectory = Environment.CurrentDirectory,
        Variable = Environment.GetEnvironmentVariable
    };

    /// <summary>An environment variable, or null when it is missing or empty.</summary>
    public string? Setting(string name) => Variable(name) is { Length: > 0 } value ? value : null;

    // Raw streams: Console.Out may add a byte order mark and uses the console's code page.
    public void Write(string text) => Output.Write(Encoding.UTF8.GetBytes(text));
    public void WriteError(string message) => Error.Write(Encoding.UTF8.GetBytes(message + "\n"));
}
