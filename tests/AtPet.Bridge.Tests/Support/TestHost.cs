using System.Text;
using Microsoft.Extensions.Time.Testing;

namespace AtPet.Bridge.Tests.Support;

/// <summary>Runs commands in-process with their own environment, so tests never see the user's credentials.</summary>
internal sealed class TestHost
{
    readonly MemoryStream output = new(), error = new();

    public Dictionary<string, string> Variables { get; } = new()
    {
        ["AT_PET_API_TOKEN"] = "fixture-token",
        // An Agent must not wait for us, but a busy build server may take longer than that.
        ["AT_PET_TIMEOUT_MS"] = "60000"
    };
    public Stream Input { get; init; } = Stream.Null;
    public TimeProvider Time { get; init; } = TimeProvider.System;
    public string WorkingDirectory { get; init; } = @"C:\work\project";

    public string Output => Encoding.UTF8.GetString(output.ToArray());
    public string Error => Encoding.UTF8.GetString(error.ToArray());
    public byte[] OutputBytes => output.ToArray();

    public CommandHost Host => new()
    {
        Input = Input, Output = output, Error = error, WorkingDirectory = WorkingDirectory, Time = Time,
        Variable = name => Variables.TryGetValue(name, out string? value) ? value
            : name == "LOCALAPPDATA" ? @"C:\does-not-exist" : null
    };

    /// <param name="time">Stands still by default.</param>
    public static TestHost WithInput(string payload, string? url = null, TimeProvider? time = null)
    {
        var host = new TestHost { Input = new MemoryStream(Encoding.UTF8.GetBytes(payload)), Time = time ?? new FakeTimeProvider(DateTimeOffset.UtcNow) };
        if (url != null) host.Variables["AT_PET_URL"] = url;
        return host;
    }
}
