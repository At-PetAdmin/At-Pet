using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Time.Testing;

namespace AtPet.Gateway.Tests;

/// <summary>A real gateway on a free port with its own credentials and a clock the test controls.</summary>
internal sealed class TestGateway : IAsyncDisposable
{
    readonly TempDirectory files = new();
    readonly List<HttpClient> clients = [];
    HttpClient shared = null!;

    TestGateway() { }

    public FakeTimeProvider Time { get; } = new();
    public LocalGateway Gateway { get; private set; } = null!;

    static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public static async Task<TestGateway> StartAsync(GatewayPolicy? policy = null, bool requireKey = true)
    {
        var test = new TestGateway();
        var started = await LocalGateway.StartAsync(new(test.files.Root, 0, requireKey), policy ?? new(), test.Time, Cancel);
        test.Gateway = Assert.IsType<LocalGateway>(started.Value);
        test.shared = test.Client();
        return test;
    }

    /// <param name="credentialId">Null sends no key.</param>
    public HttpClient Client(string? credentialId = null)
    {
        // Without draining, disposing the response of an endless stream closes its connection at once.
        var handler = new SocketsHttpHandler { ResponseDrainTimeout = TimeSpan.Zero };
        var client = new HttpClient(handler) { BaseAddress = Gateway.Address, Timeout = TimeSpan.FromSeconds(10) };
        if (credentialId is not null) client.DefaultRequestHeaders.Authorization = new("Bearer", TokenOf(credentialId));
        clients.Add(client);
        return client;
    }

    public string TokenOf(string credentialId) => JsonNode.Parse(File.ReadAllText(files["clients.json"]))!["clients"]!.AsArray()
        .Single(row => (string?)row!["id"] == credentialId)!["token"]!.GetValue<string>();

    public async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(string credentialId, HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(Gateway.Address, path));
        request.Headers.Authorization = new("Bearer", TokenOf(credentialId));
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await shared.SendAsync(request, Cancel);
        string text = await response.Content.ReadAsStringAsync(Cancel);
        return (response.StatusCode, text == "" ? default : JsonSerializer.Deserialize<JsonElement>(text));
    }

    public Task<(HttpStatusCode Status, JsonElement Body)> PostAsync(string credentialId, string path, object body) =>
        SendAsync(credentialId, HttpMethod.Post, path, body);

    public Task<(HttpStatusCode Status, JsonElement Body)> GetAsync(string credentialId, string path) =>
        SendAsync(credentialId, HttpMethod.Get, path);

    /// <summary>Waits until a change makes the condition true.</summary>
    public async Task<GatewaySnapshot> WaitForAsync(Func<GatewaySnapshot, bool> condition)
    {
        var changed = new SemaphoreSlim(0);
        void Signal() => changed.Release();
        Gateway.Changed += Signal;
        try
        {
            while (true)
            {
                var snapshot = Gateway.Read();
                if (condition(snapshot)) return snapshot;
                Assert.True(await changed.WaitAsync(TimeSpan.FromSeconds(10), Cancel), "The expected change did not happen.");
            }
        }
        finally { Gateway.Changed -= Signal; }
    }

    /// <summary>Stops the gateway and lets the time pass that it gives to connections before it cuts them off.</summary>
    public async Task StopAsync()
    {
        var stopped = Gateway.DisposeAsync().AsTask();
        // Counted, so that a busy PC gets more time. It has to be less than the ten seconds after which half a request ends by itself.
        for (int i = 0; i < 250 && !stopped.IsCompleted; i++)
        {
            Time.Advance(TimeSpan.FromSeconds(1));
            await Task.WhenAny(stopped, Task.Delay(20));
        }
        Assert.True(stopped.IsCompleted, "The gateway did not stop.");
        await stopped;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var client in clients) client.Dispose();
        if (Gateway is not null) await StopAsync();
        files.Dispose();
    }
}
