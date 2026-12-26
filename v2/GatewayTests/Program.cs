using AtPet.Gateway;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

var root = Directory.CreateTempSubdirectory("atpet-http-");
try { await Verify(root.FullName); }
finally { root.Delete(true); }

static void Check(bool ok, string message)
{
    if (!ok) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}

static async Task Expect(Task<HttpResponseMessage> pending, int expected)
{
    using var response = await pending;
    if ((int)response.StatusCode != expected || response.Headers.Contains("Access-Control-Allow-Origin"))
        throw new Exception($"{response.RequestMessage?.RequestUri} expected {expected}, received {response.StatusCode}");
}

static async Task Verify(string directory)
{
    string file = Path.Combine(directory, "clients.json");
    var clock = new Clock();
    await using var api = await LocalApi.Start(new(0), directory, clock);
    var original = File.ReadAllBytes(file);
    var rows = JsonNode.Parse(original)!["clients"]!.AsArray();
    HttpClient Connect(string? id = null)
    {
        var http = new HttpClient { BaseAddress = api.Address, Timeout = TimeSpan.FromSeconds(10) };
        if (id != null) http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            rows.Single(row => (string?)row!["id"] == id)!["token"]!.GetValue<string>());
        return http;
    }
    using var anonymous = Connect();
    using var admin = Connect("admin");
    using var codex = Connect("openaicodex");
    using var claude = Connect("claudecode");
    using var openCode = Connect("opencode");
    Check(rows.Count == 22 && api.Address.Host == "127.0.0.1", "20 agents, external, admin and loopback");
    Check(Agent.All.All(agent => Agent.Normalize(Agent.Display(agent.Key)) == agent.Key),
        "session display names preserve every agent binding key");
    Check((await anonymous.GetFromJsonAsync<JsonElement>("health")).GetProperty("authenticationRequired").GetBoolean(), "health");
    await Expect(anonymous.GetAsync("state"), 401);
    await Expect(codex.GetAsync("agent"), 200);
    await Expect(codex.GetAsync("state"), 403);
    await Expect(codex.GetAsync("events"), 403);
    await Expect(codex.PostAsJsonAsync("say", new { text = "test" }), 403);
    await Expect(admin.PostAsJsonAsync("summon", new { petId = "../escape" }), 400);
    await Expect(admin.PostAsJsonAsync("animation", new { name = "sleep" }), 202);
    Check(api.State.ReadDesktop().Commands.Single().Value == "sleep", "admin commands and restricted state");
    using (var browser = Connect("admin"))
    {
        browser.DefaultRequestHeaders.Host = "example.invalid";
        await Expect(browser.GetAsync("health"), 403);
        browser.DefaultRequestHeaders.Host = "localhost:" + api.Address.Port;
        await Expect(browser.GetAsync("health"), 200);
        browser.DefaultRequestHeaders.Add("Origin", "null");
        await Expect(browser.GetAsync("state"), 403);
        await Expect(browser.PostAsJsonAsync("agent/event", new { }), 403);
    }
    await Expect(admin.PostAsync("event", new StringContent("{}")), 415);
    await Expect(admin.PostAsJsonAsync("event", new { x = new string('a', 1048576) }), 413);
    await Expect(codex.PostAsJsonAsync("event", new { agentApp = "claude", sessionId = "x", @event = "work" }), 403);
    await Expect(codex.PostAsJsonAsync("agent/native/claude-code", new { }), 403);
    Console.WriteLine("PASS origin, host, content type, size and agent binding");

    using var stream = await admin.GetAsync("events", HttpCompletionOption.ResponseHeadersRead);
    using var reader = new StreamReader(await stream.Content.ReadAsStreamAsync());
    async Task<JsonElement> Next()
    {
        string line;
        do { line = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(4)) ?? throw new Exception("SSE closed"); }
        while (line == "");
        return JsonSerializer.Deserialize<JsonElement>(line[6..]);
    }
    Check((await Next()).GetProperty("sessions").GetArrayLength() == 0, "SSE initial state");
    Task Send(string name, int sequence, string tool = "", string run = "r") =>
        Expect(codex.PostAsJsonAsync("agent/event", new { @event = name, agentApp = "codex", clientId = "fake",
            sequence, sessionId = "A", runId = run, toolCallId = tool, eventId = run + "-" + sequence }), 202);
    await Send("started", 1);
    Check((await Next()).GetProperty("sessions")[0].GetProperty("clientId").GetString() == "openaicodex", "SSE authenticated identity");
    Session Current() => api.State.ReadDesktop().Sessions.Single(x => x.SessionId == "A");
    await Send("tool_start", 3, "b");
    await Send("tool_start", 2, "a");
    Check(Current().ActiveToolCount == 2, "concurrent tools");
    await Send("tool_end", 4, "a");
    await Send("tool_start", 5, "a");
    await Send("done", 3);
    Check(Current() is { ActiveToolCount: 1, Animation: "tool" }, "late and duplicate events");
    await Send("completed", 6);
    clock.Advance(6);
    await Send("work", 7);
    Check(api.State.ReadDesktop().Sessions.Length == 0, "terminal tombstone");
    await Send("started", 1, run: "next");
    await Send("started", 8);
    await Send("review", 2, run: "next");
    Check(Current().Animation == "review", "retired run ignored");

    var question = new { agentApp = "codex", question = "Pick", choices = new[] { "a", "b" } };
    var accepted = await codex.PostAsJsonAsync("agent/question", question);
    var id = (await accepted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("requestId").GetString()!;
    await Expect(claude.GetAsync("question/" + id), 404);
    await Expect(claude.DeleteAsync("agent/question/" + id), 404);
    await Expect(admin.PostAsJsonAsync("question/" + id, new { answer = "a" }), 404);
    Check(api.State.ReadDesktop().Prompt?.Choices.Length == 2 && api.State.Decide(id, true, "b"), "local question decision");
    var answer = await codex.GetFromJsonAsync<JsonElement>("question/" + id);
    Check(answer.GetProperty("answer").GetString() == "b", "question response");
    await Expect(codex.GetAsync("agent/question/" + id), 404);

    var permission = new { sessionId = "B", agentApp = "codex", toolName = "Read" };
    await Expect(codex.PostAsJsonAsync("permission", permission), 202);
    var pid = api.State.ReadDesktop().Prompt!.RequestId;
    await Expect(codex.DeleteAsync("agent/permission/" + pid), 202);
    Check(!api.State.Decide(pid, true), "cancel closes pending decision");
    await Expect(codex.PostAsJsonAsync("agent/permission", permission), 202);
    pid = api.State.ReadDesktop().Prompt!.RequestId;
    api.State.Decide(pid, false);
    Check((await codex.GetFromJsonAsync<JsonElement>("permission/" + pid)).GetProperty("status").GetString() == "denied", "deny once");
    await Expect(codex.PostAsJsonAsync("event", new { sessionId = "B", @event = "completed" }), 202);
    Check(api.State.ReadDashboard().Recent.Single(r => r.SessionId == "B").Animation == "done",
        "refusing a Codex tool leaves the turn open for Stop");
    foreach (var reason in new[] { "tool_failed", "permission_denied", "approval_denied" })
    {
        await Expect(codex.PostAsJsonAsync("event", new { sessionId = reason, @event = "tool_start", toolCallId = "x" }), 202);
        await Expect(codex.PostAsJsonAsync("event", new { sessionId = reason, @event = reason, toolCallId = "x" }), 202);
        Check(api.State.ReadDesktop().Sessions.Single(s => s.SessionId == reason) is { ActiveToolCount: 0, Terminal: false },
            $"Codex {reason} ends only the tool");
        await Expect(codex.PostAsJsonAsync("event", new { sessionId = reason, @event = "completed" }), 202);
        Check(api.State.ReadDashboard().Recent.Single(r => r.SessionId == reason).Animation == "done", "Codex Stop after " + reason);
    }
    for (int i = 0; i < 16; i++) await Expect(codex.PostAsJsonAsync("question", question), 202);
    await Expect(codex.PostAsJsonAsync("permission", permission), 429);
    clock.Advance(601);
    Check(api.State.ReadDesktop().Prompt == null, "quota and expiry");
    await Expect(openCode.PostAsJsonAsync("agent-event/opencode", new { sessionID = "op", sourceEvent = "tool.execute.before", tool = "Read" }), 202);
    await Expect(claude.PostAsJsonAsync("agent/native/claude-code", new { session_id = "cl", hook_event_name = "UserPromptSubmit", prompt_id = "p" }), 200);
    Check(api.State.ReadDesktop().Sessions.Any(s => s.SessionId == "op" && s.Animation == "tool") &&
        api.State.ReadDesktop().Sessions.Any(s => s.SessionId == "cl" && s.Animation == "thinking"), "native adapters");
    var hook = new { session_id = "cl", hook_event_name = "PermissionRequest", tool_name = "Read" };
    var pending = claude.PostAsJsonAsync("agent-event/claudecode", hook);
    await ResolveNext();
    var result = await (await pending).Content.ReadFromJsonAsync<JsonElement>();
    Check(result.GetProperty("hookSpecificOutput").GetProperty("decision").GetProperty("behavior").GetString() == "allow",
        "native Claude response");

    async Task ResolveNext()
    {
        for (int i = 0; i < 100; i++)
        {
            if (api.State.ReadDesktop().Prompt is { } request)
            {
                if (request.ToolName != "Read" || !api.State.Decide(request.RequestId, true)) throw new Exception("prompt");
                return;
            }
            await Task.Delay(30);
        }
        throw new Exception("No pending prompt");
    }

    async Task<string> Bridge(string script, string hookName, bool standalone = false, string? turnId = null)
    {
        var node = new ProcessStartInfo("node") { RedirectStandardInput = true, RedirectStandardOutput = true,
            RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        node.ArgumentList.Add(Path.GetFullPath(Path.Combine("integrations", script)));
        if (!standalone) { node.ArgumentList.Add("--profile"); node.ArgumentList.Add("openai-codex"); node.ArgumentList.Add("--strict"); }
        foreach (var key in node.Environment.Keys.Where(k => k.StartsWith("AT_PET_API_TOKEN")).ToArray())
            node.Environment.Remove(key);
        node.Environment["AT_PET_CREDENTIALS"] = file;
        node.Environment["AT_PET_URL"] = api.Address.GetLeftPart(UriPartial.Authority);
        using var child = Process.Start(node)!;
        await child.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new
            { session_id = script, hook_event_name = hookName, tool_name = "Read", turn_id = turnId }));
        child.StandardInput.Close();
        try
        {
            if (hookName == "PermissionRequest") await ResolveNext();
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8));
            if (child.ExitCode != 0) throw new Exception(await child.StandardError.ReadToEndAsync());
            return await child.StandardOutput.ReadToEndAsync();
        }
        finally { if (!child.HasExited) child.Kill(); }
    }
    foreach (var script in new[] { "agent-bridge/bridge.mjs", "agent-plugins/openai-codex/bridge.mjs" })
    {
        await Bridge(script, "PreToolUse", script.StartsWith("agent-plugins"));
        Check(api.State.ReadDesktop().Sessions.Any(s => s.SessionId == script && s.Animation == "tool"), script);
    }
    Check((await Bridge("agent-bridge/bridge.mjs", "PermissionRequest")).Contains("\"allow\""), "existing permission bridge");
    await Bridge(Path.GetFullPath("v2/GatewayTests/mcp.mjs"), "test", true);
    Check(api.State.ReadDesktop().Sessions.Any(s => s.SessionId == "mcp-real" && s.ClientId == "external" &&
        s.Animation == "tool"), "MCP SDK and existing stdio server");

    var setup = new AgentSetup(directory, Path.Combine(directory, "runtime"));
    string codexFile = setup.Target("openaicodex")!;
    Directory.CreateDirectory(Path.GetDirectoryName(codexFile)!);
    string existing = """{"other":9,"hooks":{"Stop":[{"matcher":"test","hooks":[]}]}}""";
    File.WriteAllText(codexFile, existing);
    var backups = setup.Configure("openaicodex", api.Address.Port);
    var merged = JsonNode.Parse(File.ReadAllText(codexFile))!;
    Check(backups.Count == 1 && File.ReadAllText(backups[0]) == existing &&
        merged["hooks"]!["Stop"]!.AsArray().Count == 2 && merged["other"]!.GetValue<int>() == 9,
        "backup and merge without overwriting third-party hooks");
    Check((int?)merged["hooks"]!["Interrupt"]?[0]?["hooks"]?[0]?["timeout"] == 3, "Codex Interrupt hook timeout");
    Check(setup.Configure("openaicodex", api.Address.Port).Count == 0, "idempotent setup");
    foreach (var key in new[] { "claudecode", "qwencode", "workbuddy", "commandcode", "mimocode", "opencode", "xiaomimimoagent" })
    {
        setup.Configure(key, api.Address.Port);
        Check(File.Exists(setup.Target(key)), "isolated setup " + key);
    }
    Check(File.Exists(Path.Combine(directory, ".workbuddy", "settings.json")) &&
        !File.Exists(Path.Combine(directory, ".codebuddy", "settings.json")), "WorkBuddy desktop settings");
    var workBuddy = new AgentSetup(directory, Path.Combine(directory, "runtime"), workBuddyConfigDir: Path.Combine(directory, "custom"));
    workBuddy.Configure("workbuddy", api.Address.Port);
    Check(File.Exists(Path.Combine(directory, "custom", "settings.json")), "WorkBuddy custom config directory");
    File.WriteAllText(codexFile, """{"hooks":{"Stop":1}}""");
    try { setup.Configure("openaicodex", api.Address.Port); throw new Exception("invalid config was replaced"); }
    catch (InvalidDataException) { Check(File.ReadAllText(codexFile) == """{"hooks":{"Stop":1}}""", "invalid hooks preserved"); }
    var generated = Path.Combine(directory, "runtime", "agent-bridge", "at-pet-openai-codex.mjs");
    await Bridge(generated, "PreToolUse", true);
    Check(api.State.ReadDesktop().Sessions.Any(s => s.SessionId == generated && s.Animation == "tool"), "installed bridge");
    await Bridge(generated, "UserPromptSubmit", true, "a");
    await Bridge(generated, "Stop", true, "a");
    await Bridge(generated, "UserPromptSubmit", true, "b");
    await Bridge(generated, "Interrupt", true, "a");
    Check(api.State.ReadDesktop().Sessions.Single(s => s.SessionId == generated).Animation == "thinking",
        "a late Codex Interrupt cannot cancel the next turn after Stop");
    await Bridge(generated, "Interrupt", true, "b");
    Check(api.State.ReadDashboard().Recent.Where(r => r.SessionId == generated).Select(r => r.Animation)
        .SequenceEqual(["cancelled", "done"]), "one result per Codex turn");
    await Expect(codex.PostAsJsonAsync("agent/permission", permission), 202);
    var queued = api.State.ReadDesktop().Prompt!.RequestId;
    api.State.SetForwarding(false, false);
    await Expect(codex.PostAsJsonAsync("agent/event", permission), 409);
    await Expect(claude.PostAsJsonAsync("agent/native/claude-code", hook), 200);
    Check(api.State.Decide(queued, true), "gateway switch preserves pending prompt");
    await Expect(codex.GetAsync("permission/" + queued), 200);
    api.State.SetForwarding(true, true);

    await using var disabled = await LocalApi.Start(new(0, false, false), directory);
    using var local = new HttpClient { BaseAddress = disabled.Address };
    await Expect(local.GetAsync("state"), 200);
    await Expect(local.PostAsJsonAsync("event", permission), 409);
    await Expect(local.PostAsJsonAsync("agent/permission", permission), 409);
    await Expect(local.PostAsJsonAsync("agent/native/claudecode", hook), 200);
    await using var noPrompts = await LocalApi.Start(new(0, true, true, false), directory);
    Check(File.ReadAllBytes(file).SequenceEqual(original), "reuse credentials byte for byte");
    await Expect(codex.PostAsJsonAsync(new Uri(noPrompts.Address, "permission"), permission), 409);
    var legacy = JsonNode.Parse(original)!;
    legacy["bundledAgentsRevision"] = 0;
    var clients = legacy["clients"]!.AsArray();
    var custom = clients.Single(c => (string?)c!["id"] == "openaicodex")!;
    custom["id"] = " openaicodex ";
    custom["agentKey"] = " openaicodex ";
    clients.Remove(clients.Single(c => (string?)c!["id"] == "grokbuild"));
    File.WriteAllText(file, legacy.ToJsonString());
    await using (var upgrade = await LocalApi.Start(new(0), directory))
    {
        await Expect(codex.PostAsJsonAsync(new Uri(upgrade.Address, "permission"),
            new { agentApp = "codex", sessionId = "legacy", tool = "PowerShell", command = "Get-Date" }), 202);
        Check(upgrade.State.ReadDesktop().Prompt is { ClientId: "openaicodex", Dangerous: true, Message: "Get-Date" },
            "Qt client normalization and shell warning");
    }
    var upgraded = JsonNode.Parse(File.ReadAllText(file))!;
    clients = upgraded["clients"]!.AsArray();
    Check(clients.Count == 22 && (int?)upgraded["bundledAgentsRevision"] == 1, "one-time credential upgrade");
    clients.Remove(clients.Single(c => (string?)c!["id"] == "grokbuild"));
    File.WriteAllText(file, upgraded.ToJsonString());
    await using (var reopened = await LocalApi.Start(new(0), directory))
        Check(File.ReadAllText(file) == upgraded.ToJsonString(), "revoked client stays revoked");
    File.WriteAllText(file, "{");
    try { await using var bad = await LocalApi.Start(new(0), directory); throw new Exception("Bad credentials accepted"); }
    catch (JsonException) { Check(File.ReadAllText(file) == "{", "corruption disables server without replacing keys"); }
}

sealed class Clock : TimeProvider
{
    DateTimeOffset now = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => now;
    public void Advance(int seconds) => now = now.AddSeconds(seconds);
}
