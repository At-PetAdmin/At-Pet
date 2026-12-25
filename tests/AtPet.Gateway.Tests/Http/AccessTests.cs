using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using AtPet.Gateway.Http;

namespace AtPet.Gateway.Tests.Http;

/// <summary>Who may send what, and in which order that is checked.</summary>
public sealed class AccessTests : IAsyncLifetime
{
    TestGateway test = null!;
    static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => test = await TestGateway.StartAsync();
    public ValueTask DisposeAsync() => test.DisposeAsync();

    async Task<HttpStatusCode> SendAsync(HttpMethod method, string path, Action<HttpRequestMessage>? prepare = null, string? client = "admin")
    {
        using var request = new HttpRequestMessage(method, path);
        prepare?.Invoke(request);
        using var response = await test.Client(client).SendAsync(request, Cancel);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.False(response.Headers.Contains("Server"));
        return response.StatusCode;
    }

    [Fact]
    public async Task Health_is_public()
    {
        Assert.Equal("""{"ok":true,"authenticationRequired":true}""", await test.Client().GetStringAsync("health", Cancel));
        Assert.Equal(IPAddress.Loopback, IPAddress.Parse(test.Gateway.Address.Host));
    }

    [Fact]
    public async Task Everything_else_needs_a_key()
    {
        foreach (string path in new[] { "agent", "state", "events", "nothing", "agent/nothing", "permission/1" })
            Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(HttpMethod.Get, path, client: null));
        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(HttpMethod.Post, "event", client: null));
        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(HttpMethod.Get, "agent", r => r.Headers.Authorization = new("Bearer", "wrong")));
    }

    [Fact]
    public async Task Agents_cannot_reach_what_belongs_to_the_administrator()
    {
        foreach (string path in new[] { "state", "events" })
            Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Get, path, client: "openaicodex"));
        foreach (string path in new[] { "animation", "say", "summon" })
            Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Post, path, client: "openaicodex"));
        Assert.Equal(HttpStatusCode.OK, await SendAsync(HttpMethod.Get, "agent", client: "openaicodex"));
    }

    [Theory]
    [InlineData("localhost", true)]
    [InlineData("LOCALHOST:{port}", true)]
    [InlineData("127.0.0.1:{port}", true)]
    [InlineData("[::1]:{port}", true)]
    [InlineData("localhost:1", false)]
    [InlineData("localhost.example.com", false)]
    [InlineData("example.com:{port}", false)]
    public async Task Only_loopback_hosts_are_served(string host, bool trusted) => Assert.Equal(
        trusted ? HttpStatusCode.OK : HttpStatusCode.Forbidden,
        await SendAsync(HttpMethod.Get, "health", r => r.Headers.Host = host.Replace("{port}", $"{test.Gateway.Address.Port}")));

    [Fact]
    public async Task Browsers_are_refused_even_with_a_key()
    {
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Get, "health", r => r.Headers.Add("Origin", "null")));
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Post, "event", r => r.Headers.Add("Origin", "http://localhost")));
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Options, "event", r => r.Headers.Add("Origin", "http://localhost")));
    }

    [Fact]
    public async Task Repeated_headers_are_refused()
    {
        string head = $"GET /state HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\nAuthorization: Bearer {test.TokenOf("admin")}\r\n";
        Assert.StartsWith("HTTP/1.1 200", await SendRawAsync(head + "\r\n"));
        Assert.StartsWith("HTTP/1.1 403", await SendRawAsync(head + "Authorization: Bearer other\r\n\r\n"));
        Assert.StartsWith("HTTP/1.1 403", await SendRawAsync(head + "Content-Type: a/b\r\nContent-Type: application/json\r\n\r\n"));
    }

    [Fact]
    public async Task Posts_must_be_json_if_they_say_what_they_are()
    {
        Task<HttpStatusCode> Post(HttpContent content) => SendAsync(HttpMethod.Post, "say", r => r.Content = content);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, await Post(new StringContent("""{"text":"a"}""")));
        Assert.Equal(HttpStatusCode.Accepted, await Post(new StringContent("""{"text":"a"}""", Encoding.UTF8, "Application/JSON")));
        Assert.Equal(HttpStatusCode.Accepted, await Post(new ByteArrayContent("""{"text":"a"}"""u8.ToArray())));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("null")]
    public async Task Bodies_must_be_json_objects(string body) => Assert.Equal(HttpStatusCode.BadRequest,
        await SendAsync(HttpMethod.Post, "event", r => r.Content = new StringContent(body, Encoding.UTF8, "application/json")));

    [Fact]
    public async Task Bodies_are_limited_to_one_megabyte()
    {
        string head = $"POST /say HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\nAuthorization: Bearer {test.TokenOf("admin")}\r\n";
        Assert.StartsWith("HTTP/1.1 413", await SendRawAsync(head + $"Content-Length: {BodyReader.MaxBytes + 1}\r\n\r\n"));
        // The chunk is not finished, so the gateway has read everything when it refuses and closes the connection.
        Assert.StartsWith("HTTP/1.1 413", await SendRawAsync(head + $"Transfer-Encoding: chunked\r\n\r\n{BodyReader.MaxBytes + 1:x}\r\n{new string(' ', BodyReader.MaxBytes + 1)}"));
    }

    [Fact]
    public async Task An_unfinished_body_times_out()
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, test.Gateway.Address.Port, Cancel);
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(
            $"POST /say HTTP/1.1\r\nHost: localhost\r\nExpect: 100-continue\r\nAuthorization: Bearer {test.TokenOf("admin")}\r\nContent-Length: 20\r\n\r\n"), Cancel);
        using var reader = new StreamReader(stream);
        // Sent when the gateway starts to read the body, so its timeout is running.
        Assert.Equal("HTTP/1.1 100 Continue", await reader.ReadLineAsync(Cancel));
        await reader.ReadLineAsync(Cancel);
        test.Time.Advance(TimeSpan.FromSeconds(10));
        Assert.StartsWith("HTTP/1.1 408", await reader.ReadLineAsync(Cancel));
    }

    [Fact]
    public async Task Methods_are_checked_after_authorization()
    {
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(HttpMethod.Options, "event"));
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Options, "state", client: "openaicodex"));
        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(HttpMethod.Put, "event", client: null));
    }

    [Theory]
    [InlineData("GET, OPTIONS", "health", "agent", "state", "events")]
    [InlineData("POST, OPTIONS", "event", "permission", "agent/question", "agent/native/claude-code", "animation", "say", "summon")]
    [InlineData("GET, DELETE, OPTIONS", "permission/1", "agent/question/1")]
    public async Task A_known_route_names_the_methods_it_takes(string allowed, params string[] paths)
    {
        using var client = test.Client("admin");
        foreach (string path in paths)
        {
            foreach (string method in (string[])["GET", "POST", "PUT", "DELETE"])
            {
                if (allowed.Contains(method)) continue;
                using var response = await client.SendAsync(new(new(method), path), Cancel);
                Assert.Equal((HttpStatusCode.MethodNotAllowed, allowed), (response.StatusCode, string.Join(", ", response.Content.Headers.Allow)));
            }
        }
    }

    [Fact]
    public async Task An_unknown_route_is_not_found_whatever_the_method()
    {
        foreach (string path in new[] { "nothing", "agent/nothing", "permission/1/2" })
        {
            foreach (string method in new[] { "GET", "POST", "PUT", "DELETE", "OPTIONS" })
                Assert.Equal(HttpStatusCode.NotFound, await SendAsync(new(method), path));
        }
    }

    [Fact]
    public async Task Without_a_key_requirement_everybody_is_the_same_client()
    {
        await using var open = await TestGateway.StartAsync(requireKey: false);
        using var client = open.Client();
        Assert.Equal("""{"ok":true,"authenticationRequired":false}""", await client.GetStringAsync("health", Cancel));
        using var accepted = await client.PostAsJsonAsync("event", new { agentApp = "codex", sessionId = "s", @event = "work" }, Cancel);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        Assert.Equal("local", Assert.Single(open.Gateway.Read().Sessions).ClientId);
        using var state = await client.GetAsync("state", Cancel);
        Assert.Equal(HttpStatusCode.OK, state.StatusCode);
    }

    async Task<string?> SendRawAsync(string request)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, test.Gateway.Address.Port, Cancel);
        await client.GetStream().WriteAsync(Encoding.ASCII.GetBytes(request), Cancel);
        using var reader = new StreamReader(client.GetStream());
        return await reader.ReadLineAsync(Cancel);
    }
}
