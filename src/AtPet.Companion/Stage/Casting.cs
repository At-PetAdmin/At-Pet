using System.Collections.Immutable;
using AtPet.Core.Settings;
using AtPet.Gateway;

namespace AtPet.Companion.Stage;

/// <summary>A place on the stage and the pet that is to fill it.</summary>
internal readonly record struct Part(string Key, string PetId);

/// <summary>Which sessions each pet stands for.</summary>
/// <param name="Main">For the main pet and everyone summoned.</param>
/// <param name="Agents">In the order the sessions came, each with at least one.</param>
internal sealed record Cast(ImmutableArray<AgentSession> Main, ImmutableArray<(Part Part, ImmutableArray<AgentSession> Sessions)> Agents);

/// <summary>Decides who is on stage, and for whom. Has no state and changes nothing.</summary>
internal static class Casting
{
    /// <param name="mainPet">Also plays subagents.</param>
    /// <param name="onStage">Keys of the Agent pets that are already there. They are not replaced by newcomers.</param>
    /// <param name="unavailable">Parts whose pet cannot be loaded.</param>
    public static Cast Assign(GatewaySnapshot snapshot, AppSettings settings, string mainPet,
        IReadOnlyCollection<string> onStage, IReadOnlySet<Part> unavailable)
    {
        var admitted = Wanted(snapshot, settings, mainPet).Except(unavailable)
            .OrderByDescending(part => onStage.Contains(part.Key)).Take(StageDirector.MaxAgentPets).ToHashSet();
        var groups = snapshot.Sessions.ToLookup(session =>
            PartOf(session, settings, mainPet) is { } part && admitted.Contains(part) ? part : (Part?)null);
        return new(ForMain([.. groups[null]], snapshot),
            [.. groups.Where(group => group.Key != null).Select(group => (group.Key!.Value, group.ToImmutableArray()))]);
    }

    /// <summary>Every part a session asks for, whether or not there is room and a pet for it.</summary>
    public static IEnumerable<Part> Wanted(GatewaySnapshot snapshot, AppSettings settings, string mainPet) =>
        snapshot.Sessions.Select(session => PartOf(session, settings, mainPet)).OfType<Part>().Distinct();

    /// <summary>How much a session wants to be seen: a permission, then an error, then a result, then work.</summary>
    public static int UrgencyOf(AgentSession session) => session.Animation switch
    {
        "permission" => 3,
        "error" => 2,
        "done" or "cancelled" => 1,
        _ => 0
    };

    static Part? PartOf(AgentSession session, AppSettings settings, string mainPet)
    {
        if (session.IsSubagent)
            return settings.ShowSubagents ? new($"sub/{session.ClientId}/{session.AgentKey}/{session.SessionId}", mainPet) : null;
        return settings.AgentPets.TryGetValue(session.AgentKey, out string? pet) ? new("bound/" + session.AgentKey, pet) : null;
    }

    static ImmutableArray<AgentSession> ForMain(ImmutableArray<AgentSession> sessions, GatewaySnapshot snapshot)
    {
        bool hasOwnWork = sessions.Any(session => !session.IsSubagent);
        // The work of a subagent is part of what its Agent does, which some pet shows already.
        sessions = sessions.RemoveAll(session => session.IsSubagent && UrgencyOf(session) == 0
            && (hasOwnWork || snapshot.Sessions.Any(other => !other.IsSubagent && other.AgentKey == session.AgentKey)));

        // Whoever asks, it is the user's own pet that wants an answer. The id of the request keeps this apart
        // from the session it belongs to, which has its own things to say.
        return snapshot.Prompts.FirstOrDefault(prompt => prompt.Kind == PromptKind.Permission) is not { } request ? sessions
            : sessions.Add(new(request.ClientId, request.AgentApp, request.RequestId, "permission", "", 0, request.CreatedAt, "", "", false, ""));
    }
}
