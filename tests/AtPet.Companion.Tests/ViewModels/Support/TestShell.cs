using System.Collections.Immutable;
using System.Net.Http.Json;
using System.Text.Json;
using AtPet.Companion.ViewModels;
using AtPet.Core;
using AtPet.Core.Settings;
using AtPet.Gateway;

namespace AtPet.Companion.Tests.ViewModels.Support;

/// <summary>The settings window without a window, on top of a real host with a real gateway on a free port.</summary>
internal sealed class TestShell : IAsyncDisposable
{
    readonly TestProfile profile = new();
    HttpClient? http;

    TestShell(UiLoop ui, int? lockedPort, Func<ImmutableDictionary<string, AgentPresence>> detect, Action<TestProfile>? prepare)
    {
        prepare?.Invoke(profile);
        Host = new(profile.Paths, profile.Setup, new OneDisplay(), ui);
        // Port 0 picks a free one. It is never written to disk, where 0 is not valid.
        Host.Settings.Update(settings => settings with { Language = AppLanguage.English, ApiPort = 0 });
        Shell = new(Host, Dialogs, ui, lockedPort, detect);
    }

    public TestProfile Profile => profile;
    public CompanionHost Host { get; }
    public FakeDialogs Dialogs { get; } = new();
    public ShellViewModel Shell { get; }

    /// <param name="prepare">Leaves something behind for the start to find.</param>
    public static async Task<TestShell> OpenAsync(UiLoop ui, int? lockedPort = null,
        Func<ImmutableDictionary<string, AgentPresence>>? detect = null, Action<TestProfile>? prepare = null)
    {
        var test = new TestShell(ui, lockedPort, detect ?? (() => []), prepare);
        await test.Host.StartAsync();
        test.Shell.Open();
        return test;
    }

    /// <summary>Sends a request the way an Agent with administrator rights would.</summary>
    public async Task<JsonElement> PostAsync(string path, object body)
    {
        http ??= new() { BaseAddress = Host.Gateway.Gateway!.Address };
        using var store = JsonDocument.Parse(File.ReadAllText(Path.Combine(profile.Paths.CredentialsDirectory, "clients.json")));
        string token = store.RootElement.GetProperty("clients").EnumerateArray()
            .Single(client => client.GetProperty("id").GetString() == "admin").GetProperty("token").GetString()!;
        http.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var response = await http.PostAsJsonAsync(path, body);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Host.Tick();
        return result;
    }

    public async ValueTask DisposeAsync()
    {
        http?.Dispose();
        Shell.Dispose();
        await Host.DisposeAsync();
        profile.Dispose();
    }

    sealed class OneDisplay : IDisplayMap
    {
        public Display Primary { get; } = new(new(0, 0, 1920, 1040), 1);
        public Display Nearest(PixelPoint point) => Primary;
    }
}
