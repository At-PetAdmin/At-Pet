using AtPet.Bridge.Hooks;
using AtPet.Bridge.Json;

namespace AtPet.Bridge.Tests.Hooks;

public sealed class AgentProfileTests
{
    public static TheoryData<string> Names => [.. typeof(AgentProfile).Assembly.GetManifestResourceNames()
        .Where(name => name.StartsWith("profiles/")).Select(name => name["profiles/".Length..^".json".Length])];

    [Theory, MemberData(nameof(Names))]
    public void Every_bundled_profile_maps_the_basic_hooks(string name)
    {
        var profile = AgentProfile.Load(name);
        Assert.Equal(name, profile.Id);
        Assert.NotEmpty(profile.Rules(name == "opencode-v2" ? "toolexecutebefore" : "pretooluse"));
        Assert.Equal(160, profile.Limit("toolName", 0));
        // Nobody has asked for anything yet when the Agent is opened.
        Assert.Equal("connected", Assert.Single(profile.Rules(name == "opencode-v2" ? "sessioncreated" : "sessionstart"))["event"].ToText());
    }

    [Theory]
    [InlineData("opencode-v2", "opencode")]
    [InlineData("qoder", "qoder")]
    [InlineData("qoder-cn", "qoder-cn")]
    [InlineData("Claude-Code", "claude-code")]
    public void Profiles_know_the_name_of_their_Agent(string name, string agentApp) =>
        Assert.Equal(agentApp, AgentProfile.Load(name).AgentApp);

    [Fact]
    public void Unknown_profiles_are_named_in_the_error() =>
        Assert.Contains("nope", Assert.Throws<FileNotFoundException>(() => AgentProfile.Load("nope")).Message);

    [Theory]
    [InlineData("claude-code", true, """{"hookSpecificOutput":{"hookEventName":"PermissionRequest","decision":{"behavior":"allow"}}}""")]
    [InlineData("zcode", false, """{"hookSpecificOutput":{"hookEventName":"PermissionRequest","decision":{"behavior":"deny","message":"Denied in At-Pet."}}}""")]
    [InlineData("qoder", true, """{"hookSpecificOutput":{"hookEventName":"PermissionRequest","decision":{"behavior":"allow"},"permissionDecision":"allow"}}""")]
    [InlineData("qoder-cn", false, """{"hookSpecificOutput":{"hookEventName":"PermissionRequest","decision":{"behavior":"deny","message":"Denied in At-Pet."},"permissionDecision":"deny"}}""")]
    [InlineData("trae", true, null)]
    [InlineData("kimi-code", true, null)]
    [InlineData("kimi-code", false, null)]
    public void Decisions_follow_the_contract_of_the_hook(string name, bool allow, string? expected) =>
        Assert.Equal(expected, PermissionRelay.Answer(AgentProfile.Load(name), allow) is { } answer ? JsonText.Write(answer) : null);

    [Fact]
    public void A_decision_can_be_silent_or_flat()
    {
        const string Response = """{ "style": "STYLE", "allow": null, "deny": { "permissionDecision": "deny" } }""";
        AgentProfile With(string style) => new(JsonText.Parse(
            $$"""{ "id": "x", "permission": { "response": {{Response.Replace("STYLE", style)}} } }""") is JsObject json ? json : []);

        Assert.Null(PermissionRelay.Answer(With("permissionDecision"), allow: true));
        Assert.Equal("""{"hookSpecificOutput":{"permissionDecision":"deny"}}""",
            JsonText.Write(PermissionRelay.Answer(With("permissionDecision"), allow: false)!));
        Assert.Equal("""{"permissionDecision":"deny"}""", JsonText.Write(PermissionRelay.Answer(With("plain"), allow: false)!));
    }
}
