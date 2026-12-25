using AtPet.Bridge.Hooks;
using AtPet.Bridge.Json;

namespace AtPet.Bridge.Tests.Hooks;

public sealed class EventMapperTests
{
    const string Here = @"C:\work\項目";

    static string? Map(string profile, string payload, string hook = "") => Map(AgentProfile.Load(profile), payload, hook);

    static string? Map(AgentProfile profile, string payload, string hook)
    {
        var parsed = HookPayload.Parse(payload);
        return EventMapper.Map(profile, parsed, EventMapper.ResolveHook(profile, parsed, hook), Here) is { } body ? JsonText.Write(body) : null;
    }

    static string? EventOf(string profile, string payload, string hook = "") =>
        Map(profile, payload, hook) is { } json && JsonText.Parse(json) is JsObject body ? body["event"].ToText() : null;

    static AgentProfile Custom(string json) => new(JsonText.Parse(json) is JsObject profile ? profile : []);

    [Fact]
    public void A_tool_start_carries_the_tool_as_its_message() => Assert.Equal(
        """{"sessionId":"abc","agentApp":"claude-code","event":"tool_start","source":"claude-code","toolName":"Read","message":"Read"}""",
        Map("claude-code", """{"session_id":"abc","hook_event_name":"PreToolUse","tool_name":"Read"}"""));

    [Fact]
    public void Subagent_hooks_get_their_own_session_and_a_parent() => Assert.Equal(
        """{"sessionId":"abc:def","agentApp":"claude-code","event":"thinking","source":"claude-code","isSubagent":true,"parentSessionId":"abc"}""",
        Map("claude-code", """{"session_id":"abc","hook_event_name":"SubagentStart","agent_id":"def"}"""));

    [Fact]
    public void A_flagged_subagent_keeps_its_session() => Assert.Equal(
        """{"sessionId":"abc","agentApp":"zcode","event":"completed","source":"zcode","isSubagent":true,"parentSessionId":"abc"}""",
        Map("zcode", """{"sessionId":"abc","isSubagent":true,"agent_id":"def"}""", "Stop"));

    [Fact]
    public void A_declared_parent_makes_an_OpenCode_session_a_subagent() => Assert.Equal(
        """{"sessionId":"child","agentApp":"opencode","event":"tool_start","source":"opencode-v2","isSubagent":true,"parentSessionId":"root","toolName":"bash","message":"bash"}""",
        Map("opencode-v2", """{"sourceEvent":"tool.execute.before","sessionID":"child","parentID":"root","toolName":"bash"}"""));

    [Theory]
    [InlineData("busy", "thinking")]
    [InlineData("retry", "thinking")]
    [InlineData("idle", "completed")]
    [InlineData("other", null)]
    public void The_first_rule_whose_condition_holds_wins(string status, string? expected) => Assert.Equal(expected,
        EventOf("opencode-v2", $$"""{"sourceEvent":"session.status","sessionID":"s","statusType":"{{status}}"}"""));

    [Theory]
    [InlineData("openai-codex", "Stop", "completed")]
    [InlineData("openai-codex", "Interrupt", "cancelled")]
    [InlineData("openai-codex", "SessionEnd", "session_end")]
    [InlineData("openai-codex", "SomethingElse", null)]
    [InlineData("openai-codex", "Notification", null)]
    [InlineData("opencode-v2", "session.deleted", "session_end")]
    [InlineData("opencode-v2", "session.idle", "completed")]
    [InlineData("opencode-v2", "session.execution.succeeded", "completed")]
    [InlineData("opencode-v2", "session.execution.failed", "error")]
    [InlineData("opencode-v2", "session.execution.interrupted", "cancelled")]
    [InlineData("qwen-code", "PreToolUse", "tool_start")]
    [InlineData("qwen-code", "PermissionRequest", "permission")]
    [InlineData("kimi-code", "Stop", "completed")]
    [InlineData("kimi-code", "SessionEnd", "session_end")]
    [InlineData("kimi-code", "Interrupt", "cancelled")]
    [InlineData("kimi-code", "PostToolUseFailure", "tool_failed")]
    [InlineData("claude-code", "PostToolUseFailure", "tool_failed")]
    [InlineData("claude-code", "StopFailure", "error")]
    [InlineData("claude-code", "Interrupt", "cancelled")]
    [InlineData("claude-code", "SubagentStart", null)]
    [InlineData("claude-code", "SubagentStop", null)]
    [InlineData("github-copilot", "postToolUseFailure", "tool_failed")]
    [InlineData("github-copilot", "errorOccurred", null)]
    public void Hooks_map_to_events(string profile, string hook, string? expected) => Assert.Equal(expected,
        EventOf(profile, """{"session_id":"s","sessionID":"s","notification_type":"idle_prompt"}""", hook));

    [Fact]
    public void A_finished_subagent_leaves_and_is_not_a_finished_task() => Assert.Equal(
        """{"sessionId":"abc:def","agentApp":"claude-code","event":"session_end","source":"claude-code","isSubagent":true,"parentSessionId":"abc"}""",
        Map("claude-code", """{"session_id":"abc","hook_event_name":"SubagentStop","agent_id":"def"}"""));

    [Theory]
    [InlineData("claude-code", "PostToolUseFailure", """{"is_interrupt":true,"error":"aborted"}""", "tool_end")]
    [InlineData("openai-codex", "PostToolUseFailure", """{"is_interrupt":true}""", "tool_end")]
    [InlineData("openai-codex", "PostModelRequest", """{"status":"cancelled"}""", null)]
    [InlineData("qwen-code", "PostToolUseFailure", """{"is_interrupt":true,"error":"aborted"}""", "cancelled")]
    [InlineData("claude-code", "PostToolUseFailure", """{"is_interrupt":false,"error":"Exit code 1"}""", "tool_failed")]
    [InlineData("github-copilot", "errorOccurred", """{"recoverable":true,"error":{"message":"busy"}}""", null)]
    [InlineData("github-copilot", "errorOccurred", """{"recoverable":false,"error":{"message":"busy"}}""", "error")]
    [InlineData("kimi-code", "Stop", """{"agent_id":"main"}""", "completed")]
    [InlineData("kimi-code", "Stop", """{"agent_id":"a1"}""", null)]
    [InlineData("kimi-code", "StopFailure", """{"agent_id":"main"}""", "error")]
    [InlineData("kimi-code", "StopFailure", """{"agent_id":"a1"}""", null)]
    [InlineData("kimi-code", "Interrupt", """{"agent_id":"a1"}""", null)]
    [InlineData("opencode-v2", "tool.execute.after", """{"statusType":"error"}""", "tool_failed")]
    [InlineData("opencode-v2", "tool.execute.after", """{"statusType":"completed"}""", "tool_end")]
    public void Only_what_ends_a_turn_is_reported_as_its_end(string profile, string hook, string payload, string? expected) =>
        Assert.Equal(expected, EventOf(profile, payload, hook));

    [Fact]
    public void Copilot_errors_carry_only_their_message() => Assert.EndsWith(""" ,"message":"no network"}""".TrimStart(),
        Map("github-copilot", """{"sessionId":"s","recoverable":false,"error":{"message":"no network","stack":"at x"}}""", "errorOccurred"));

    [Fact]
    public void Without_a_session_the_folder_identifies_the_conversation()
    {
        Assert.Contains("\"sessionId\":\"zcode-caf117ce0691\"", Map("zcode", """{"cwd":"C:\\work\\项目"}""", "Stop"));
        string? elsewhere = Map("zcode", "{}", "Stop");
        Assert.Equal(elsewhere, Map("zcode", $$"""{"workspace":{{JsonText.Write(Here)}}}""", "Stop"));
        Assert.NotEqual(elsewhere, Map("zcode", """{"cwd":"C:\\other"}""", "Stop"));
    }

    [Fact]
    public void Fields_are_limited_in_length()
    {
        string text = new('x', 400);
        var body = JsonText.Parse(Map("claude-code", $$"""{"session_id":"{{text}}","model":"{{text}}","tool_name":"{{text}}","message":"{{text}}"}""", "PostToolUseFailure")!)
            is JsObject json ? json : [];
        Assert.Equal([256, 120, 160, 180], new[] { "sessionId", "model", "toolName", "message" }.Select(key => body[key].ToText().Length));
    }

    [Theory]
    [InlineData("""{"kind":"a"}""", "first")]
    [InlineData("""{"kind":"b2"}""", "second")]
    [InlineData("""{"kind":"zebra"}""", "third")]
    [InlineData("""{"kind":"q","flag":1}""", "fourth")]
    [InlineData("""{"kind":"q"}""", "fifth")]
    [InlineData("""{}""", "sixth")]
    public void Conditions_can_compare_list_search_and_test_for_presence(string payload, string expected)
    {
        var profile = Custom("""
            { "id": "x", "session": ["s"], "events": { "h": [
              { "event": "off", "enabled": false },
              { "event": "first", "when": { "path": "kind", "equals": "a" } },
              { "event": "second", "when": { "path": "kind", "in": ["b1", "b2"] } },
              { "event": "third", "when": { "path": "kind", "includes": "ebr" } },
              { "event": "fourth", "when": { "path": "flag", "exists": true } },
              { "event": "fifth", "when": { "path": "kind", "exists": true } },
              { "event": "sixth", "when": { "path": "kind", "exists": false } } ] } }
            """);
        Assert.Contains($"\"event\":\"{expected}\"", Map(profile, payload, "h"));
    }

    [Fact]
    public void A_rule_can_name_its_own_message_fields()
    {
        var profile = Custom("""
            { "id": "x", "title": ["t"], "message": ["m"], "events": {
              "own": { "event": "work", "messagePaths": ["a[1].b"] },
              "both": { "event": "work", "messageFrom": "title", "messagePaths": ["m"] },
              "usual": { "event": "work" } } }
            """);
        const string Payload = """{"session_id":"s","m":"usual","a":[0,{"b":"nested"}]}""";
        Assert.EndsWith("""  "message":"nested"}""".Trim(), Map(profile, Payload, "own"));
        Assert.EndsWith("""  "message":"usual"}""".Trim(), Map(profile, Payload, "both"));
        Assert.EndsWith("""  "message":"usual"}""".Trim(), Map(profile, Payload, "usual"));
    }

    [Theory]
    [InlineData("a.b[0].c", "x")]
    [InlineData("list[1][0]", "y")]
    [InlineData("a.b[9].c", "")]
    [InlineData("a.b.c", "")]
    [InlineData("a[0]", "")]
    [InlineData("missing.c", "")]
    [InlineData("constructor.name", "")]
    public void Paths_lead_through_objects_and_arrays(string path, string expected) => Assert.Equal(expected,
        HookPayload.Parse("""{"a":{"b":[{"c":"x"}]},"list":[0,["y"]]}""").First(path));
}
