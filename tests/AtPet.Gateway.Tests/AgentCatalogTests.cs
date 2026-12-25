namespace AtPet.Gateway.Tests;

public sealed class AgentCatalogTests
{
    [Theory]
    [InlineData("claudecode", "claudecode")]
    [InlineData("Claude-Code", "claudecode")]
    [InlineData("claude", "claudecode")]
    [InlineData("OpenAI Codex", "openaicodex")]
    [InlineData("codex_cli", "openaicodex")]
    [InlineData("Lingma", "qodercn")]
    [InlineData("My Agent 2", "myagent2")]
    [InlineData("", "external")]
    [InlineData(" - ", "external")]
    public void Maps_spellings_and_aliases_to_one_key(string name, string key) => Assert.Equal(key, AgentCatalog.Normalize(name));

    [Theory]
    [InlineData("claude", "Claude Code")]
    [InlineData("My Agent", "My Agent")]
    [InlineData("  ", "external")]
    public void Names_known_agents_and_keeps_unknown_names(string name, string displayName) =>
        Assert.Equal(displayName, AgentCatalog.DisplayNameOf(name));

    [Fact]
    public void Shortens_unknown_names() => Assert.Equal(64, AgentCatalog.DisplayNameOf(new('x', 100)).Length);

    [Fact]
    public void Every_agent_is_its_own_normal_form()
    {
        Assert.Equal(20, AgentCatalog.All.Length);
        Assert.All(AgentCatalog.All, agent =>
        {
            Assert.Equal(agent.Key, AgentCatalog.Normalize(agent.Key));
            Assert.Equal(agent.Key, AgentCatalog.Normalize(agent.DisplayName));
        });
    }
}
