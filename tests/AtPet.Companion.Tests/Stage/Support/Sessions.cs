using System.Collections.Immutable;
using AtPet.Gateway;

namespace AtPet.Companion.Tests.Stage.Support;

/// <summary>Short ways to write down what a gateway would report.</summary>
internal static class Sessions
{
    static int events;

    /// <summary>Every call is another event, like in a real gateway.</summary>
    public static AgentSession Session(string id, string animation, string message = "", string agent = "OpenAI Codex", bool isSubagent = false) =>
        new("client", agent, id, animation, message, 0, DateTimeOffset.UnixEpoch.AddSeconds(++events), "", "", isSubagent, "");

    public static AgentPrompt Prompt(string id, PromptKind kind = PromptKind.Permission) =>
        new(id, kind, "client", "OpenAI Codex", "asking", "Bash", "", "ls", "", "", [], DateTimeOffset.UnixEpoch, IsDangerous: false);

    public static GatewaySnapshot Snapshot(ImmutableArray<AgentSession> sessions, params ImmutableArray<AgentPrompt> prompts) =>
        new(sessions, prompts, [], []);
}
