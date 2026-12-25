using System.Text.Json.Nodes;
using AtPet.Gateway.Setup;

namespace AtPet.Gateway.Tests.Setup;

public sealed class HookConfigurationTests
{
    const string Command = "C:/Users/me/AppData/Local/Ni-ShuWu/At-Pet/bridge/atpet-bridge.exe hook --profile openai-codex --url http://127.0.0.1:8765";
    static readonly string[] Events = ["PreToolUse", "Stop"];

    static JsonNode Merge(string? content) => JsonNode.Parse(HookConfiguration.Merge(content, Command, Events)!)!;

    static string?[] CommandsFor(JsonNode configuration, string eventName) => [.. configuration["hooks"]![eventName]!.AsArray()
        .SelectMany(group => group!["hooks"]!.AsArray()).Select(handler => (string?)handler!["command"])];

    static string Handler(string command) => $$"""{"type":"command","command":{{JsonValue.Create(command).ToJsonString()}},"timeout":10}""";
    static string Configuration(string eventName, params string[] groups) => "{\"hooks\":{\"" + eventName + "\":[" + string.Join(',', groups) + "]}}";
    static string Group(params string[] handlers) => $$"""{"hooks":[{{string.Join(',', handlers)}}]}""";

    [Fact]
    public void Starts_a_configuration_when_there_is_none()
    {
        var merged = HookConfiguration.Merge(null, Command, ["PermissionRequest", "SessionEnd", "Stop"])!;
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse($$"""
            {
              "hooks": {
                "PermissionRequest": [{ "hooks": [{ "type": "command", "command": "{{Command}}", "timeout": 600 }] }],
                "SessionEnd": [{ "hooks": [{ "type": "command", "command": "{{Command}}", "timeout": 3 }] }],
                "Stop": [{ "hooks": [{ "type": "command", "command": "{{Command}}", "timeout": 10 }] }]
              }
            }
            """), JsonNode.Parse(merged)));
        Assert.EndsWith("}\n", merged);
    }

    [Fact]
    public void Keeps_everything_that_is_not_ours()
    {
        var merged = Merge("""
            {"模型":"<a>","n":1.50,"hooks":{"Stop":[{"matcher":"test","hooks":[]},{"hooks":[{"type":"command","command":"node other.mjs"}]}],"Other":7}}
            """);
        Assert.Equal("""{"matcher":"test","hooks":[]}""", merged["hooks"]!["Stop"]![0]!.ToJsonString());
        Assert.Equal(["node other.mjs", Command], CommandsFor(merged, "Stop"));
        Assert.Equal(("<a>", "1.50", "7"), ((string?)merged["模型"], merged["n"]!.ToJsonString(), merged["hooks"]!["Other"]!.ToJsonString()));
    }

    [Fact]
    public void Writes_text_as_the_user_would_and_keeps_the_line_ends()
    {
        string merged = HookConfiguration.Merge("{\r\n  \"模型\": \"it's <a>\"\r\n}", Command, Events)!;
        Assert.Contains("\"模型\": \"it's <a>\"", merged);
        Assert.DoesNotContain('\n', merged.Replace("\r\n", ""));
    }

    [Theory]
    [InlineData("node \"C:/Users/me/AppData/Local/Ni-ShuWu/At-Pet/integrations/agent-bridge/at-pet-openai-codex.mjs\"")]
    [InlineData("node \"D:\\At-Pet\\integrations\\agent-bridge\\bridge.mjs\" --profile openai-codex")]
    [InlineData("node \"D:/At-Pet/integrations/agent-bridge/bridge.mjs\" qwen-code PreToolUse")]
    [InlineData("node \"D:\\code\\At-Pet_Agent-plugin\\Agent-plugin\\openai-codex\\bridge.mjs\" openai-codex")]
    [InlineData("node \"D:/code/At-Pet_Agent-plugin/Agent-plugin/workbuddy/bridge.mjs\" workbuddy")]
    [InlineData("node \"D:/code/At-Pet_Agent-plugin/Agent-plugin/command-code/bridge.mjs\" command-code")]
    [InlineData("\"C:/old place/atpet-bridge.exe\" hook --profile openai-codex --url http://127.0.0.1:9000")]
    [InlineData("C:/bridge/atpet-bridge.exe hook --profile openai-codex --url http://127.0.0.1:9000")]
    public void Replaces_every_earlier_sender(string earlier)
    {
        var merged = Merge(Configuration("Stop", Group(Handler("first")), Group(Handler(earlier)), Group(Handler("last")), Group(Handler(earlier))));
        Assert.Equal(["first", Command, "last"], CommandsFor(merged, "Stop"));
    }

    [Fact]
    public void Replaces_the_http_hooks_of_the_claude_plugin()
    {
        const string http = """{"type":"http","url":"http://127.0.0.1:8765/agent-event/claudecode","timeout":600}""";
        var merged = Merge(Configuration("SubagentStop", Group(http)));
        Assert.Empty(merged["hooks"]!["SubagentStop"]!.AsArray());
        Assert.Equal([Command], CommandsFor(merged, "Stop"));
    }

    [Theory]
    [InlineData("node C:/agent-bridge/bridge.mjs --config x")]
    [InlineData("node C:/openai-codex/bridge.mjs --port 1")]
    [InlineData("node C:/my-agent-bridge/at-pet-openai-codex.mjs")]
    [InlineData("C:/bridge/atpet-bridge.exe mcp")]
    [InlineData("echo atpet-bridge hook ")]
    public void Leaves_similar_commands_alone(string similar) =>
        Assert.Equal([similar, Command], CommandsFor(Merge(Configuration("Stop", Group(Handler(similar)))), "Stop"));

    [Fact]
    public void Takes_only_our_handler_out_of_a_shared_group()
    {
        var merged = Merge(Configuration("Stop", """{"matcher":"x",""" + Group(Handler("theirs"), Handler(Command))[1..]));
        Assert.Equal(["theirs", Command], CommandsFor(merged, "Stop"));
        Assert.Equal("x", (string?)merged["hooks"]!["Stop"]![0]!["matcher"]);
        Assert.Null(merged["hooks"]!["Stop"]![1]!["matcher"]);
    }

    [Fact]
    public void Repeating_changes_nothing_even_if_other_hooks_follow()
    {
        var merged = Merge(null);
        merged["hooks"]!["Stop"]!.AsArray().Add(JsonNode.Parse(Group(Handler("later"))));
        Assert.Null(HookConfiguration.Merge(merged.ToJsonString(), Command, Events));
    }

    [Theory]
    [InlineData("", SetupProblem.InvalidConfiguration)]
    [InlineData("{", SetupProblem.InvalidConfiguration)]
    [InlineData("[]", SetupProblem.InvalidConfiguration)]
    [InlineData("null", SetupProblem.InvalidConfiguration)]
    [InlineData("{} // comment", SetupProblem.InvalidConfiguration)]
    [InlineData("""{"a":1,"a":2}""", SetupProblem.InvalidConfiguration)]
    [InlineData("""{"hooks":null}""", SetupProblem.UnexpectedHooks)]
    [InlineData("""{"hooks":[]}""", SetupProblem.UnexpectedHooks)]
    [InlineData("""{"hooks":{"Stop":1}}""", SetupProblem.UnexpectedHooks)]
    public void Refuses_what_it_does_not_understand(string content, SetupProblem problem) =>
        Assert.Equal(problem, Assert.Throws<SetupException>(() => HookConfiguration.Merge(content, Command, Events)).Problem);
}
