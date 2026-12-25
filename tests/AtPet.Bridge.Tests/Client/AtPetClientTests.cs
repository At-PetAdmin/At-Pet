using System.Net;
using System.Net.Sockets;
using AtPet.Bridge.Client;
using AtPet.Bridge.Tests.Support;

namespace AtPet.Bridge.Tests.Client;

public sealed class AtPetClientTests : IDisposable
{
    readonly TemporaryFolder folder = new();
    readonly TestHost host = new();

    public AtPetClientTests()
    {
        host.Variables.Clear();
        host.Variables["AT_PET_CREDENTIALS"] = folder["clients.json"];
    }

    public void Dispose() => folder.Dispose();

    void Store(string json) => File.WriteAllText(folder["clients.json"], json);

    void StoreToken(string token) => Store($$"""
        { "version": 1, "clients": [
          { "id": "admin", "agentKey": "admin", "administrator": true, "token": "administrator-fixture" },
          { "id": "openaicodex", "agentKey": "openaicodex", "administrator": false, "token": "{{token}}" } ] }
        """);

    async Task<ApiReply> SendAsync(FakeAtPet fake, string agentApp = "openai-codex", string path = "/event")
    {
        using var client = new AtPetClient(new Uri(fake.Url), agentApp, TimeSpan.FromSeconds(10), host.Host);
        return await client.SendAsync(HttpMethod.Post, path, new() { ["a"] = "漢" });
    }

    [Fact]
    public async Task A_replaced_credential_is_used_at_once()
    {
        await using var fake = await FakeAtPet.StartAsync();
        using var client = new AtPetClient(new Uri(fake.Url), "openai-codex", TimeSpan.FromSeconds(10), host.Host);
        foreach (string token in (string[])["first-fixture", "second-fixture"])
        {
            StoreToken(token);
            await client.SendAsync(HttpMethod.Get, "/event");
        }
        Assert.Equal(["Bearer first-fixture", "Bearer second-fixture"], fake.Requests.Select(request => request.Authorization));
    }

    [Fact]
    public void Environment_variables_come_before_the_store()
    {
        StoreToken("stored");
        Assert.Equal("stored", ClientCredentials.Find("OpenAI Codex", host.Host));
        host.Variables["AT_PET_API_TOKEN"] = "any";
        Assert.Equal("any", ClientCredentials.Find("openai-codex", host.Host));
        host.Variables["AT_PET_API_TOKEN_OPENAICODEX"] = "scoped";
        Assert.Equal("scoped", ClientCredentials.Find("openai-codex", host.Host));
        Assert.Equal("any", ClientCredentials.Find("zcode", host.Host));
    }

    [Fact]
    public void A_disposable_profile_has_its_own_store()
    {
        string location = Path.Combine(folder.Path, "Local", "Ni-ShuWu", "At-Pet", "api-security");
        Directory.CreateDirectory(location);
        StoreToken("isolated");
        File.Move(folder["clients.json"], Path.Combine(location, "clients.json"));
        host.Variables.Remove("AT_PET_CREDENTIALS");
        Assert.Null(ClientCredentials.Find("openai-codex", host.Host));
        host.Variables["AT_PET_HOME"] = folder.Path;
        Assert.Equal("isolated", ClientCredentials.Find("openai-codex", host.Host));
    }

    [Theory]
    [InlineData("""{ "version": 1, "clients": [ { "id": "openaicodex", "agentKey": "openaicodex", "administrator": true, "token": "administrator-fixture" } ] }""")]
    [InlineData("""{ "version": 1, "clients": [ { "id": "openaicodex", "agentKey": "other", "token": "t" } ] }""")]
    [InlineData("""{ "version": 1, "clients": [ { "id": "openaicodex", "agentKey": "openaicodex", "token": "" } ] }""")]
    [InlineData("""{ "version": 2, "clients": [ { "id": "openaicodex", "agentKey": "openaicodex", "token": "t" } ] }""")]
    [InlineData("""{ "version": 1 }""")]
    [InlineData("invalid")]
    public async Task Without_a_usable_credential_nothing_is_sent_to_a_protected_At_Pet(string store)
    {
        Store(store);
        foreach (string health in (string[])["""{"ok":true,"authenticationRequired":true}""", """{"ok":true}""", """{"authenticationRequired":false}""", "oops"])
        {
            await using var fake = await FakeAtPet.StartAsync(_ => new(health));
            var problem = await Assert.ThrowsAsync<AtPetException>(() => SendAsync(fake));
            Assert.Equal("At-Pet client credential unavailable", problem.Message);
            Assert.Equal(("/health", null), (Assert.Single(fake.Requests).Path, fake.Requests[0].Authorization));
        }
    }

    [Fact]
    public async Task An_open_At_Pet_needs_no_credential()
    {
        await using var fake = await FakeAtPet.StartAsync(_ => new("""{"ok":true,"authenticationRequired":false}"""));
        Assert.True((await SendAsync(fake)).IsSuccess);
        Assert.Equal([("/health", null, ""), ("/event", null, """{"a":"漢"}""")],
            fake.Requests.Select(request => (request.Path, request.Authorization, request.Body)));
    }

    [Theory]
    [InlineData(301)]
    [InlineData(302)]
    [InlineData(307)]
    [InlineData(308)]
    public async Task Redirects_are_refused_and_never_followed(int status)
    {
        StoreToken("fixture");
        await using var fake = await FakeAtPet.StartAsync(request => new(Status: status, Location: "/target"));
        await Assert.ThrowsAsync<AtPetException>(() => SendAsync(fake));
        Assert.Equal("/event", Assert.Single(fake.Requests).Path);
    }

    [Fact]
    public async Task A_malformed_token_is_neither_sent_nor_shown()
    {
        host.Variables["AT_PET_API_TOKEN"] = "secret\r\nX-Injected: 1";
        await using var fake = await FakeAtPet.StartAsync();
        var problem = await Assert.ThrowsAsync<AtPetException>(() => SendAsync(fake));
        Assert.DoesNotContain("secret", problem.ToString());
        Assert.Empty(fake.Requests);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("localhost")]
    [InlineData("[::1]")]
    public async Task A_closed_At_Pet_is_noticed_before_the_timeout(string name)
    {
        // Windows takes two seconds to give up on a refused connection unless told otherwise.
        string port = (await FakeAtPet.UnusedUrlAsync()).Split(':')[^1];
        using var client = new AtPetClient(AtPetClient.ParseOrigin($"http://{name}:{port}"), "zcode", TimeSpan.FromSeconds(1.5), host.Host);
        Assert.Equal("fetch failed", (await Assert.ThrowsAsync<AtPetException>(client.GetHealthAsync)).Message);
    }

    [Fact]
    public async Task An_At_Pet_that_does_not_answer_is_not_waited_for()
    {
        using var silent = new TcpListener(IPAddress.Loopback, 0);
        silent.Start();
        host.Variables["AT_PET_TIMEOUT_MS"] = "50";
        using var client = new AtPetClient(new Uri($"http://{silent.LocalEndpoint}"), "zcode", TimeSpan.FromMinutes(1), host.Host);
        Assert.Contains("timeout", (await Assert.ThrowsAsync<AtPetException>(client.GetHealthAsync)).Message);
    }

    [Fact]
    public async Task Localhost_reaches_an_IPv4_listener()
    {
        await using var fake = await FakeAtPet.StartAsync();
        using var client = new AtPetClient(AtPetClient.ParseOrigin(fake.Url.Replace("127.0.0.1", "localhost")), "zcode", TimeSpan.FromSeconds(10), host.Host);
        Assert.True((await client.GetHealthAsync()).IsSuccess);
    }

    [Theory]
    [InlineData("http://127.0.0.1:8765")]
    [InlineData("http://127.0.0.1:8765//")]
    [InlineData("http://LOCALHOST")]
    [InlineData("http://[::1]:80")]
    public void Loopback_origins_are_accepted(string address) => Assert.Equal("/", AtPetClient.ParseOrigin(address).AbsolutePath);

    [Theory]
    [InlineData("http://example.com")]
    [InlineData("http://127.0.0.1.example.com")]
    [InlineData("http://127.0.0.1@example.com")]
    [InlineData("http://user@127.0.0.1")]
    [InlineData("http://user:pass@localhost")]
    [InlineData("https://127.0.0.1")]
    [InlineData("http://127.0.0.2")]
    [InlineData("http://0.0.0.0")]
    [InlineData("http://127.0.0.1/api")]
    [InlineData("http://127.0.0.1/?a=1")]
    [InlineData("http://127.0.0.1/#a")]
    [InlineData("file://localhost/c")]
    [InlineData("127.0.0.1:8765")]
    [InlineData("")]
    public void Other_addresses_never_get_a_credential(string address) =>
        Assert.Contains("loopback", Assert.Throws<AtPetException>(() => AtPetClient.ParseOrigin(address)).Message);
}
