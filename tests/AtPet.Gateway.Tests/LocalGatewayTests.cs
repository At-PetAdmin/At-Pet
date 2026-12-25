using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace AtPet.Gateway.Tests;

public sealed class LocalGatewayTests : IDisposable
{
    readonly TempDirectory files = new();
    static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public void Dispose() => files.Dispose();

    async Task<GatewayFailure> FailAsync(GatewayOptions options) =>
        Assert.IsType<GatewayFailure>((await LocalGateway.StartAsync(options, new(), cancel: Cancel)).Value);

    [Fact]
    public async Task A_busy_port_is_an_expected_failure()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var failure = await FailAsync(new(files.Root, port));
        Assert.Equal((GatewayFailureReason.PortUnavailable, port), (failure.Reason, failure.Port));
        listener.Stop();
        var retry = Assert.IsType<LocalGateway>((await LocalGateway.StartAsync(new(files.Root, port), new(), cancel: Cancel)).Value);
        await retry.DisposeAsync();
    }

    [Fact]
    public async Task A_port_reserved_by_windows_is_an_expected_failure()
    {
        // Exclusive use on all addresses makes Windows answer "access denied", as it does for excluded port ranges.
        using var other = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { ExclusiveAddressUse = true };
        other.Bind(new IPEndPoint(IPAddress.Any, 0));
        var failure = await FailAsync(new(files.Root, ((IPEndPoint)other.LocalEndPoint!).Port));
        Assert.Equal(GatewayFailureReason.PortUnavailable, failure.Reason);
    }

    [Fact]
    public async Task Damaged_credentials_are_an_expected_failure_unless_no_key_is_required()
    {
        files.Write("clients.json", "{");
        Assert.Equal(GatewayFailureReason.CredentialsUnusable, (await FailAsync(new(files.Root, 0))).Reason);
        Assert.Equal("{", File.ReadAllText(files["clients.json"]));
        var open = Assert.IsType<LocalGateway>((await LocalGateway.StartAsync(new(files.Root, 0, RequireKey: false), new(), cancel: Cancel)).Value);
        await open.DisposeAsync();
    }

    [Fact]
    public async Task An_unusable_directory_is_an_expected_failure() =>
        Assert.Equal(GatewayFailureReason.CredentialsUnusable, (await FailAsync(new(files.Write("file", ""), 0))).Reason);

    [Fact]
    public async Task An_impossible_port_is_a_failure_and_not_an_exception() =>
        Assert.Equal(GatewayFailureReason.Unexpected, (await FailAsync(new(files.Root, 70000))).Reason);

    [Fact]
    public async Task Stops_at_once_and_frees_the_port()
    {
        var test = await TestGateway.StartAsync();
        var gateway = test.Gateway;
        using var stream = await test.Client("admin").GetAsync("events", HttpCompletionOption.ResponseHeadersRead, Cancel);
        using var reader = new StreamReader(await stream.Content.ReadAsStreamAsync(Cancel));
        await NextAsync(reader);
        var hook = test.PostAsync("claudecode", "agent-event/claudecode", new { session_id = "s", hook_event_name = "PermissionRequest", tool_name = "Bash" });
        await test.WaitForAsync(snapshot => snapshot.Prompts.Length > 0);

        // The clock stands still. So this only ends if nobody has to be cut off, however busy the PC is.
        await gateway.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10), Cancel);
        await gateway.DisposeAsync();
        Assert.Equal((HttpStatusCode.OK, "{}"), ((await hook).Status, (await hook).Body.GetRawText()));
        while (await reader.ReadLineAsync(Cancel) is { } line) Assert.True(line is "" || line.StartsWith("data: "));

        var next = Assert.IsType<LocalGateway>((await LocalGateway.StartAsync(new(files.Root, gateway.Address.Port), new(), cancel: Cancel)).Value);
        Assert.Equal(gateway.Address, next.Address);
        await next.DisposeAsync();
        await test.DisposeAsync();
    }

    [Fact]
    public async Task Half_a_request_does_not_hold_up_the_end()
    {
        await using var test = await TestGateway.StartAsync();
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, test.Gateway.Address.Port, Cancel);
        await client.GetStream().WriteAsync("GET /health HTTP/1.1\r\n"u8.ToArray(), Cancel);
        // Nothing tells when it has arrived. Before that, there would be nothing to wait for.
        await Task.Delay(100, Cancel);
        await test.StopAsync();
    }

    [Fact]
    public async Task The_event_stream_follows_every_kind_of_change()
    {
        await using var test = await TestGateway.StartAsync();
        using var stream = await test.Client("admin").GetAsync("events", HttpCompletionOption.ResponseHeadersRead, Cancel);
        Assert.Equal("text/event-stream", stream.Content.Headers.ContentType?.MediaType);
        using var reader = new StreamReader(await stream.Content.ReadAsStreamAsync(Cancel));
        Assert.Equal(0, (await NextAsync(reader)).GetProperty("sessions").GetArrayLength());

        await test.PostAsync("openaicodex", "event", new { sessionId = "s", @event = "done" });
        Assert.Equal("done", (await NextAsync(reader)).GetProperty("sessions")[0].GetProperty("animation").GetString());
        test.Gateway.ReportPets([new("default", "Pet", "idle", "hi")]);
        Assert.Equal("hi", (await NextAsync(reader)).GetProperty("pets")[0].GetProperty("speech").GetString());
        test.Gateway.Policy = new(Enabled: false);
        Assert.False((await NextAsync(reader)).GetProperty("agentGatewayEnabled").GetBoolean());
        test.Time.Advance(TimeSpan.FromSeconds(5));
        test.Gateway.Read();
        Assert.Equal(0, (await NextAsync(reader)).GetProperty("sessions").GetArrayLength());
    }

    [Fact]
    public async Task There_are_at_most_eight_event_streams()
    {
        await using var test = await TestGateway.StartAsync();
        var streams = await OpenStreamsAsync(test, 8);
        await WaitForFreeStreamAsync(test, () => streams[0].Dispose());
    }

    [Fact]
    public async Task A_reader_that_stops_reading_is_disconnected()
    {
        await using var test = await TestGateway.StartAsync();
        var streams = await OpenStreamsAsync(test, 8);
        // Windows buffers one message of any size, so only the second one has to wait for the reader.
        test.Gateway.ReportPets([new("default", "Pet", "idle", new('x', 1_000_000))]);
        await WaitForFreeStreamAsync(test, () =>
        {
            test.Gateway.ReportPets([new("default", "Pet", $"{test.Time.GetUtcNow()}", new('x', 1_000_000))]);
            test.Time.Advance(TimeSpan.FromSeconds(10));
        });
        GC.KeepAlive(streams); // or the client would close its connections itself
    }

    static async Task<HttpResponseMessage[]> OpenStreamsAsync(TestGateway test, int count)
    {
        var client = test.Client("admin");
        var streams = new HttpResponseMessage[count];
        for (int i = 0; i < count; i++) streams[i] = await client.GetAsync("events", HttpCompletionOption.ResponseHeadersRead, Cancel);
        Assert.All(streams, stream => Assert.Equal(HttpStatusCode.OK, stream.StatusCode));
        return streams;
    }

    /// <summary>The server notices a lost connection in its own time and has no way to tell, so this has to ask.</summary>
    static async Task WaitForFreeStreamAsync(TestGateway test, Action provoke)
    {
        var client = test.Client("admin");
        for (int i = 0; i < 200; i++)
        {
            using var response = await client.GetAsync("events", HttpCompletionOption.ResponseHeadersRead, Cancel);
            if (response.StatusCode == HttpStatusCode.OK && i > 0) return;
            Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
            provoke();
            await Task.Delay(10, Cancel);
        }
        Assert.Fail("No event stream became free.");
    }

    [Fact]
    public async Task Changed_is_raised_outside_the_lock_for_what_the_client_shows()
    {
        await using var test = await TestGateway.StartAsync();
        var gateway = test.Gateway;
        int changes = 0;
        gateway.Changed += () =>
        {
            // Another thread would wait forever if the lock were still held.
            Assert.True(Task.Run(gateway.Read).Wait(TimeSpan.FromSeconds(10)));
            Interlocked.Increment(ref changes);
        };

        await test.PostAsync("openaicodex", "event", new { sessionId = "s", @event = "done", eventId = "1" });
        Assert.Equal(1, changes);
        await test.PostAsync("openaicodex", "event", new { sessionId = "s", @event = "done", eventId = "1" });
        Assert.Equal(1, changes);
        await test.PostAsync("admin", "say", new { text = "hi" });
        Assert.Equal(2, changes);
        gateway.Policy = gateway.Policy with { MutedAgents = ["openaicodex"] };
        Assert.Equal(3, changes);
        gateway.ReportPets([new("default", "Pet", "idle", "")]);
        gateway.TakeCommands();
        gateway.Read();
        Assert.Equal(3, changes);
    }

    [Fact]
    public async Task Expiry_is_a_change()
    {
        await using var test = await TestGateway.StartAsync();
        await test.PostAsync("openaicodex", "event", new { sessionId = "s", @event = "done" });
        int changes = 0;
        test.Gateway.Changed += () => changes++;
        test.Time.Advance(TimeSpan.FromSeconds(5));
        Assert.Empty(test.Gateway.Read().Sessions);
        test.Gateway.Read();
        Assert.Equal(1, changes);
    }

    static async Task<JsonElement> NextAsync(StreamReader reader)
    {
        string? line;
        do line = await reader.ReadLineAsync(Cancel); while (line == "");
        return JsonSerializer.Deserialize<JsonElement>(line![6..]);
    }
}
