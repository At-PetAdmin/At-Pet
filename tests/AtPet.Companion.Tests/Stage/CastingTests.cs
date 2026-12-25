using System.Collections.Immutable;
using AtPet.Companion.Stage;
using AtPet.Core.Settings;
using AtPet.Gateway;
using static AtPet.Companion.Tests.Stage.Support.Sessions;

namespace AtPet.Companion.Tests.Stage;

public sealed class CastingTests
{
    static readonly AppSettings Plain = new();
    static readonly AppSettings WithSubagents = Plain with { ShowSubagents = true };
    static readonly AppSettings WithClaude = Plain with { AgentPets = Plain.AgentPets.Add("claudecode", "claude-pet") };

    static Cast Assign(AppSettings settings, GatewaySnapshot snapshot, string[]? onStage = null, params Part[] unavailable) =>
        Casting.Assign(snapshot, settings, "main-pet", onStage ?? [], unavailable.ToHashSet());

    static Cast Assign(AppSettings settings, params ImmutableArray<AgentSession> sessions) => Assign(settings, Snapshot(sessions));

    static string[] Ids(IEnumerable<AgentSession> sessions) => [.. sessions.Select(session => session.SessionId)];

    [Fact]
    public void The_main_pet_shows_everything_by_default()
    {
        var cast = Assign(Plain, Session("a", "tool"), Session("b", "work", agent: "Claude Code"));
        Assert.Equal(["a", "b"], Ids(cast.Main));
        Assert.Empty(cast.Agents);
    }

    [Theory]
    [InlineData("Claude Code")]
    [InlineData("claude")]
    [InlineData("CLAUDE-CODE")]
    public void A_bound_agent_has_one_pet_for_all_its_sessions(string name)
    {
        var cast = Assign(WithClaude, Session("a", "tool"), Session("b", "work", agent: name), Session("c", "error", agent: name));
        Assert.Equal(["a"], Ids(cast.Main));
        var (part, sessions) = Assert.Single(cast.Agents);
        Assert.Equal(new("bound/claudecode", "claude-pet"), part);
        Assert.Equal(["b", "c"], Ids(sessions));
    }

    [Fact]
    public void Working_subagents_stay_off_the_main_pet_while_their_agent_is_visible()
    {
        Assert.Equal(["a"], Ids(Assign(Plain, Session("sub", "tool", isSubagent: true), Session("a", "thinking")).Main));
        Assert.Equal(["sub"], Ids(Assign(Plain, Session("sub", "tool", isSubagent: true)).Main));
        // Its Agent works on a pet of its own, so the main pet has nothing to do with it either.
        Assert.Empty(Assign(WithClaude, Session("sub", "tool", agent: "Claude Code", isSubagent: true), Session("a", "thinking", agent: "Claude Code")).Main);
        Assert.Equal(["sub"], Ids(Assign(WithClaude, Session("sub", "tool", isSubagent: true), Session("a", "thinking", agent: "Claude Code")).Main));
    }

    [Theory]
    [InlineData("permission")]
    [InlineData("error")]
    [InlineData("done")]
    [InlineData("cancelled")]
    public void Results_and_problems_of_a_subagent_do_reach_the_main_pet(string animation) =>
        Assert.Equal(["sub", "a"], Ids(Assign(Plain, Session("sub", animation, isSubagent: true), Session("a", "thinking")).Main));

    [Fact]
    public void Each_subagent_can_have_a_pet_that_looks_like_the_main_one()
    {
        var cast = Assign(WithSubagents, Session("a", "tool"), Session("s1", "tool", isSubagent: true), Session("s2", "work", isSubagent: true));
        Assert.Equal(["a"], Ids(cast.Main));
        Assert.Equal([new("sub/client/openaicodex/s1", "main-pet"), new("sub/client/openaicodex/s2", "main-pet")], cast.Agents.Select(entry => entry.Part));
    }

    [Fact]
    public void A_subagent_does_not_use_the_pet_of_its_agent()
    {
        var cast = Assign(WithClaude with { ShowSubagents = true }, Session("s1", "tool", agent: "Claude Code", isSubagent: true));
        Assert.Equal("main-pet", Assert.Single(cast.Agents).Part.PetId);
    }

    [Fact]
    public void There_is_room_for_sixteen_agent_pets_and_nobody_is_pushed_out()
    {
        ImmutableArray<AgentSession> sessions = [.. Enumerable.Range(1, 20).Select(i => Session($"s{i}", "done", isSubagent: true))];
        var cast = Assign(WithSubagents, sessions);
        Assert.Equal(sessions[..16], cast.Agents.SelectMany(entry => entry.Sessions));
        Assert.Equal(sessions[16..], cast.Main);

        string[] onStage = [.. sessions[4..].Select(session => "sub/client/openaicodex/" + session.SessionId)];
        cast = Assign(WithSubagents, Snapshot(sessions), onStage);
        Assert.Equal(sessions[4..], cast.Agents.SelectMany(entry => entry.Sessions));
        Assert.Equal(sessions[..4], cast.Main);
    }

    [Fact]
    public void The_main_pet_stands_in_for_a_pet_that_cannot_be_loaded()
    {
        var snapshot = Snapshot([Session("a", "tool", agent: "Claude Code")]);
        var cast = Assign(WithClaude, snapshot, unavailable: new Part("bound/claudecode", "claude-pet"));
        Assert.Equal(["a"], Ids(cast.Main));
        Assert.Empty(cast.Agents);
        // Another pet for the same Agent is worth a try.
        cast = Assign(WithClaude, snapshot, unavailable: new Part("bound/claudecode", "older-pet"));
        Assert.Single(cast.Agents);
    }

    [Fact]
    public void The_main_pet_asks_for_every_permission()
    {
        var working = Session("asking", "tool", "Read");
        var cast = Assign(Plain, Snapshot([working], Prompt("q", PromptKind.Question), Prompt("p1"), Prompt("p2")));
        Assert.Equal(2, cast.Main.Length);
        Assert.Equal(working, cast.Main[0]);
        Assert.Equal(("p1", "permission", ""), (cast.Main[1].SessionId, cast.Main[1].Animation, cast.Main[1].Message));
        Assert.Empty(Assign(Plain, Snapshot([], Prompt("q", PromptKind.Question))).Main);
    }
}
