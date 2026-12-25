using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json.Nodes;
using AtPet.Gateway.Security;

namespace AtPet.Gateway.Tests.Security;

public sealed class CredentialStoreTests : IDisposable
{
    readonly TempDirectory files = new();
    string StorePath => files["api-security/clients.json"];
    static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public void Dispose() => files.Dispose();

    async Task<Credential[]> OpenAsync() => [.. await new CredentialStore(files["api-security"]).OpenAsync(Cancel)];

    async Task<JsonObject> CreateAsync()
    {
        await OpenAsync();
        return JsonNode.Parse(File.ReadAllText(StorePath))!.AsObject();
    }

    static JsonObject Row(JsonObject store, string id) => store["clients"]!.AsArray().Single(row => (string?)row!["id"] == id)!.AsObject();

    [Fact]
    public async Task Creates_a_store_in_the_format_senders_read()
    {
        var store = await CreateAsync();
        Assert.Equal(1, (int?)store["version"]);
        Assert.Equal(1, (int?)store["bundledAgentsRevision"]);
        Assert.Equal(["admin", "external", .. AgentCatalog.All.Select(agent => agent.Key)],
            store["clients"]!.AsArray().Select(row => (string)row!["id"]!));
        var admin = Row(store, "admin");
        Assert.Equal((null, true), ((string?)admin["agentKey"], (bool)admin["administrator"]!));
        var codex = Row(store, "openaicodex");
        Assert.Equal(("openaicodex", false), ((string?)codex["agentKey"], (bool)codex["administrator"]!));
        Assert.Matches("^[0-9a-f]{64}$", (string?)codex["token"]);
        Assert.Equal(["clients.json"], Directory.GetFiles(files["api-security"]).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Keeps_an_existing_store_byte_for_byte()
    {
        var first = await OpenAsync();
        byte[] content = File.ReadAllBytes(StorePath);
        Assert.Equal(first, await OpenAsync());
        Assert.Equal(content, File.ReadAllBytes(StorePath));
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public async Task Only_the_user_and_the_system_have_access()
    {
        await OpenAsync();
        using var user = WindowsIdentity.GetCurrent();
        foreach (var security in new FileSystemSecurity[] { new DirectoryInfo(files["api-security"]).GetAccessControl(), new FileInfo(StorePath).GetAccessControl() })
        {
            var owners = security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Select(rule => rule.IdentityReference.Value);
            Assert.Equal(new[] { user.User!.Value, "S-1-5-18" }.Order(), owners.Order());
        }
        Assert.True(new DirectoryInfo(files["api-security"]).GetAccessControl().AreAccessRulesProtected);
    }

    [Fact]
    public async Task Adds_bundled_agents_to_an_old_store_exactly_once()
    {
        var old = await CreateAsync();
        old.Remove("bundledAgentsRevision");
        old["note"] = "kept";
        old["clients"]!.AsArray().Remove(Row(old, "grokbuild"));
        string codexToken = (string)Row(old, "openaicodex")["token"]!;
        Row(old, "openaicodex")["id"] = " openaicodex ";
        File.WriteAllText(StorePath, old.ToJsonString());

        var upgraded = await OpenAsync();
        Assert.Contains(upgraded, entry => entry.Client.Id == "grokbuild");
        Assert.Equal(codexToken, upgraded.Single(entry => entry.Client.Id == "openaicodex").Token);
        var saved = JsonNode.Parse(File.ReadAllText(StorePath))!.AsObject();
        Assert.Equal((1, "kept"), ((int)saved["bundledAgentsRevision"]!, (string?)saved["note"]));

        saved["clients"]!.AsArray().Remove(Row(saved, "grokbuild"));
        File.WriteAllText(StorePath, saved.ToJsonString());
        Assert.DoesNotContain(await OpenAsync(), entry => entry.Client.Id == "grokbuild");
        Assert.Equal(saved.ToJsonString(), File.ReadAllText(StorePath));
    }

    public static TheoryData<string> DamagedStores => new(
        "", "{", "[]", "null", "{}",
        """{"version":2,"clients":[{"id":"a","agentKey":"a","token":"0123456789012345678901234567890123456789"}]}""",
        """{"version":"1","clients":[{"id":"a","agentKey":"a","token":"0123456789012345678901234567890123456789"}]}""",
        """{"version":1,"clients":[]}""",
        """{"version":1,"clients":[{"id":"a b","agentKey":"a","token":"0123456789012345678901234567890123456789"}]}""",
        """{"version":1,"clients":[{"id":"a","agentKey":"","token":"0123456789012345678901234567890123456789"}]}""",
        """{"version":1,"clients":[{"id":"a","agentKey":"Claude","token":"0123456789012345678901234567890123456789"}]}""",
        """{"version":1,"clients":[{"id":"a","agentKey":"a","token":"short"}]}""",
        """{"version":1,"clients":[{"id":"a","agentKey":"a","token":"0123456789 012345678901234567890123456789"}]}""",
        """{"version":1,"clients":[{"id":"a","agentKey":"a","administrator":"yes","token":"0123456789012345678901234567890123456789"}]}""",
        """{"version":1,"clients":[{"id":"a","agentKey":"a","token":"0123456789012345678901234567890123456789"},{"id":"a","agentKey":"a","token":"9123456789012345678901234567890123456789"}]}""",
        """{"version":1,"clients":[{"id":"a","agentKey":"a","token":"0123456789012345678901234567890123456789"},{"id":"b","agentKey":"b","token":"0123456789012345678901234567890123456789"}]}""");

    [Theory]
    [MemberData(nameof(DamagedStores))]
    public async Task A_damaged_store_is_reported_and_left_alone(string content)
    {
        files.Write("api-security/clients.json", content);
        await Assert.ThrowsAsync<InvalidDataException>(OpenAsync);
        Assert.Equal(content, File.ReadAllText(StorePath));
    }

    [Fact]
    public async Task Several_starting_instances_agree_on_one_store()
    {
        var stores = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(OpenAsync)));
        Assert.All(stores, store => Assert.Equal(stores[0], store));
    }

    [Fact]
    public async Task A_lock_file_left_by_a_crash_does_not_matter()
    {
        files.Write("api-security/clients.lock", "");
        Assert.NotEmpty(await OpenAsync());
    }

    [Fact]
    public void Only_the_exact_token_authenticates()
    {
        var client = new ApiClient("a", "a", false);
        var authenticator = new Authenticator([new(client, "token-a"), new(ApiClient.Anonymous, "token-b")]);
        Assert.Same(client, authenticator.Authenticate("Bearer token-a"));
        Assert.All(["", "token-a", "Bearer ", "Bearer token-", "Bearer token-aa", "bearer token-a", "Basic token-a"],
            header => Assert.Null(authenticator.Authenticate(header)));
    }
}
