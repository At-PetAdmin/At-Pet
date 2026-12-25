using System.Net.Http.Json;
using System.Text.Json;
using AtPet.Companion.Tests.ViewModels.Support;
using AtPet.Core;
using AtPet.Core.Settings;
using AtPet.Gateway;
using Microsoft.Extensions.Time.Testing;

namespace AtPet.Companion.Tests.Host;

public sealed class CompanionHostTests
{
    /// <summary>
    /// Nobody calls <see cref="CompanionHost.Tick"/> here unless a test does, because news from the gateway
    /// must arrive without it.
    /// </summary>
    sealed class TestHost : IAsyncDisposable, IDisplayMap
    {
        readonly TestProfile profile = new();
        readonly HttpClient http = new();
        readonly UiLoop ui;

        public TestHost(UiLoop ui, Action<TestProfile>? prepare)
        {
            this.ui = ui;
            prepare?.Invoke(profile);
            Host = new(profile.Paths, profile.Setup, this, ui, Time);
            Host.Settings.Update(s => s with { Language = AppLanguage.English, ApiPort = 0 });
            Host.CurrentPromptChanged += () => Prompts.Add(Host.CurrentPrompt?.Question);
        }

        public FakeTimeProvider Time { get; } = new();
        public CompanionHost Host { get; }
        /// <summary>The questions on display one after the other, null for none.</summary>
        public List<string?> Prompts { get; } = [];
        public string? Speech => Host.Stage.Main.Actor.Frame.Speech;
        public string SettingsFile => profile.Paths.SettingsFile;
        public string Credentials => Path.Combine(profile.Paths.CredentialsDirectory, "clients.json");
        public string InstalledBridge => profile.InstalledBridge;
        public void InstallBridge(string content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(InstalledBridge)!);
            File.WriteAllText(InstalledBridge, content);
        }

        public Display Primary { get; } = new(new(0, 0, 1920, 1040), 1);
        public Display Nearest(PixelPoint point) => Primary;

        public Task Until(Func<bool> condition) => ui.Until(condition);

        public void Tick(double seconds = 0)
        {
            Time.Advance(TimeSpan.FromSeconds(seconds));
            foreach (var pet in Host.Stage.Pets) pet.Actor.Tick();
            Host.Tick();
        }

        public async Task<JsonElement> SendAsync(HttpMethod method, string path, object? body = null)
        {
            using var store = JsonDocument.Parse(File.ReadAllText(Credentials));
            string token = store.RootElement.GetProperty("clients").EnumerateArray()
                .Single(client => client.GetProperty("id").GetString() == "admin").GetProperty("token").GetString()!;
            using var request = new HttpRequestMessage(method, new Uri(Host.Gateway.Gateway!.Address, path));
            request.Headers.Authorization = new("Bearer", token);
            if (body != null) request.Content = JsonContent.Create(body);
            using var response = await http.SendAsync(request);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<JsonElement>();
        }

        public Task<JsonElement> PostAsync(string path, object body) => SendAsync(HttpMethod.Post, path, body);

        public async Task<string> AskAsync(string question) =>
            (await PostAsync("agent/question", new { agentApp = "codex", question })).GetProperty("requestId").GetString()!;

        public async Task<string?> StatusOfAsync(string requestId) =>
            (await SendAsync(HttpMethod.Get, "agent/question/" + requestId)).GetProperty("status").GetString();

        public async ValueTask DisposeAsync()
        {
            http.Dispose();
            await Host.DisposeAsync();
            profile.Dispose();
        }
    }

    static void Run(Func<TestHost, Task> test, bool starts = true, Action<TestProfile>? prepare = null) => UiLoop.Run(async ui =>
    {
        await using var host = new TestHost(ui, prepare);
        if (starts) await host.Host.StartAsync();
        await test(host);
    });

    [Fact]
    public void News_from_the_gateway_reaches_the_stage_and_goes_back_as_state() => Run(async test =>
    {
        int snapshots = 0;
        test.Host.SnapshotChanged += () => snapshots++;
        await test.PostAsync("agent/event", new { sessionId = "s", agentApp = "codex", @event = "tool_start", message = "Read" });
        await test.Until(() => test.Host.Stage.Main.Actor.Frame.Clip.Name == "tool");
        Assert.Equal("Read", test.Host.Snapshot.Sessions.Single().Message);
        Assert.Equal(1, snapshots);
        test.Tick();
        Assert.Equal(1, snapshots);

        var pet = (await test.SendAsync(HttpMethod.Get, "state")).GetProperty("pets").EnumerateArray().Single();
        Assert.Equal(("tool", "Read"), (pet.GetProperty("animation").GetString(), pet.GetProperty("speech").GetString()));

        await test.PostAsync("say", new { text = "Hello" });
        await test.Until(() => test.Speech == "Hello");
        await test.PostAsync("summon", new { all = true });
        await test.Until(() => test.Host.Stage.Pets.Count == 5);
    });

    [Fact]
    public void Finished_sessions_disappear_with_time() => Run(async test =>
    {
        await test.PostAsync("agent/event", new { sessionId = "s", agentApp = "codex", @event = "completed" });
        await test.Until(() => test.Host.Snapshot.Sessions.Length == 1);
        test.Tick(5);
        Assert.Empty(test.Host.Snapshot.Sessions);
        Assert.Equal("idle", test.Host.Stage.Main.Actor.Frame.Clip.Name);
        Assert.Single(test.Host.Snapshot.Results);
    });

    [Fact]
    public void Prompts_come_one_at_a_time_oldest_first() => Run(async test =>
    {
        string first = await test.AskAsync("one"), second = await test.AskAsync("two");
        await test.Until(() => test.Host.Snapshot.Prompts.Length == 2);
        Assert.Equal(["one"], test.Prompts);

        // The window that answers is still closing while this returns, so nothing may happen yet.
        Assert.True(test.Host.Decide(first, new Reply("yes")));
        Assert.Equal(["one"], test.Prompts);
        await test.Until(() => test.Prompts.Count == 2);
        Assert.Equal("answered", await test.StatusOfAsync(first));

        Assert.True(test.Host.Decide(second, new Refuse()));
        Assert.False(test.Host.Decide(second, new Refuse()));
        await test.Until(() => test.Prompts.Count == 3);
        Assert.Equal("cancelled", await test.StatusOfAsync(second));
        Assert.Equal(["one", "two", null], test.Prompts);
    });

    [Fact]
    public void A_prompt_that_its_sender_withdraws_makes_room_for_the_next() => Run(async test =>
    {
        string first = await test.AskAsync("one"), second = await test.AskAsync("two");
        await test.SendAsync(HttpMethod.Delete, "agent/question/" + first);
        await test.Until(() => test.Host.CurrentPrompt?.RequestId == second);
        Assert.Equal("pending", await test.StatusOfAsync(second));
        Assert.False(test.Host.Decide(first, new Refuse()));
    });

    [Fact]
    public void A_prompt_expires_and_does_not_survive_the_gateway() => Run(async test =>
    {
        await test.AskAsync("one");
        await test.Until(() => test.Host.CurrentPrompt != null);
        test.Tick(600);
        Assert.Null(test.Host.CurrentPrompt);

        string id = await test.AskAsync("two");
        await test.Until(() => test.Host.CurrentPrompt != null);
        await test.Host.Gateway.RestartAsync();
        Assert.Null(test.Host.CurrentPrompt);
        Assert.False(test.Host.Decide(id, new Refuse()));
        Assert.Equal(["one", null, "two", null], test.Prompts);
    });

    [Fact]
    public void The_pet_mentions_once_that_the_api_is_offline() => Run(async test =>
    {
        const string Offline = "The local API is offline. Open Agent connections to fix it.";
        test.Tick();
        Assert.Null(test.Speech);
        Directory.CreateDirectory(Path.GetDirectoryName(test.Credentials)!);
        File.WriteAllText(test.Credentials, "damaged");
        test.Host.Stage.ToggleHidden();
        await test.Host.StartAsync();
        test.Tick();
        Assert.Null(test.Speech);
        // Somebody is there to read it now.
        test.Host.Stage.ToggleHidden();
        test.Tick();
        Assert.Equal(Offline, test.Speech);

        test.Tick(6);
        await test.Host.Gateway.RestartAsync();
        test.Tick();
        Assert.Null(test.Speech);

        File.Delete(test.Credentials);
        await test.Host.Gateway.RestartAsync();
        Assert.Null(test.Speech);
        File.WriteAllText(test.Credentials, "damaged");
        await test.Host.Gateway.RestartAsync();
        Assert.Equal(Offline, test.Speech);
    }, starts: false);

    [Fact]
    public void The_pet_mentions_once_that_settings_cannot_be_saved() => Run(async test =>
    {
        const string Unsaved = "I can't save your settings. I'll keep trying.";
        // A folder in place of the file makes every attempt fail at once.
        await test.Host.Settings.FlushAsync();
        File.Delete(test.SettingsFile);
        Directory.CreateDirectory(test.SettingsFile);
        test.Host.Settings.Update(s => s with { Gravity = true });
        await test.Host.Settings.FlushAsync();
        test.Host.Stage.Main.Actor.Say("Something else");
        test.Tick();
        Assert.Equal("Something else", test.Speech);
        test.Tick(5);
        Assert.Equal(Unsaved, test.Speech);
        test.Tick(5);
        Assert.Null(test.Speech);

        Directory.Delete(test.SettingsFile);
        test.Host.Settings.Update(s => s with { Gravity = false });
        await test.Host.Settings.FlushAsync();
        test.Tick();
        Assert.Null(test.Speech);
    });

    [Fact]
    public void The_pet_mentions_once_that_settings_could_not_be_read() => Run(test =>
    {
        test.Tick();
        Assert.Equal("I couldn't read your settings. Open Settings to learn more.", test.Speech);
        test.Tick(10);
        Assert.Null(test.Speech);
        return Task.CompletedTask;
    }, starts: false, prepare: profile => profile.DamageSettings());

    [Fact]
    public void An_installed_bridge_is_updated_at_the_start() => Run(async test =>
    {
        test.InstallBridge("the last version");
        await test.Host.StartAsync();
        await test.Host.DisposeAsync();
        Assert.Equal("the bridge", File.ReadAllText(test.InstalledBridge));
    }, starts: false);

    [Fact]
    public void A_bridge_that_cannot_be_replaced_does_not_disturb_the_start() => Run(async test =>
    {
        test.InstallBridge("the last version");
        using (File.OpenRead(test.InstalledBridge))
        {
            await test.Host.StartAsync();
            Assert.IsType<GatewayOnline>(test.Host.Gateway.Status.Value);
            await test.Host.DisposeAsync();
        }
        Assert.Equal("the last version", File.ReadAllText(test.InstalledBridge));
    }, starts: false);

    [Fact]
    public void Nobody_gets_a_bridge_without_connecting_an_agent() => Run(async test =>
    {
        await test.Host.DisposeAsync();
        Assert.False(File.Exists(test.InstalledBridge));
    });

    [Fact]
    public void Everything_is_saved_on_the_way_out_even_with_a_blocked_ui_thread() => Run(test =>
    {
        test.Host.Settings.Update(s => s with { SelectedPet = "builtin-gemini" });
        Assert.True(Task.Run(() => test.Host.DisposeAsync().AsTask()).Wait(TimeSpan.FromSeconds(5)));
        Assert.Contains("builtin-gemini", File.ReadAllText(test.SettingsFile));
        // The timer of the client may still be on its way.
        test.Host.Tick();
        return Task.CompletedTask;
    });
}
