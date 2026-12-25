using System.Collections.Immutable;

namespace AtPet.Gateway.Sessions;

internal readonly record struct SessionKey(string ClientId, string AgentKey, string SessionId)
{
    public static SessionKey Of(AgentPrompt prompt) => new(prompt.ClientId, AgentCatalog.Normalize(prompt.AgentApp), prompt.SessionId);
}

internal sealed record AgentConnection(string Status, bool Connected, int SessionCount, DateTimeOffset? LastSeen);

/// <summary>Which Agents were heard from recently. Subagents count as their parent.</summary>
internal sealed class ConnectionLog
{
    readonly Dictionary<SessionKey, DateTimeOffset> open = [];
    readonly Dictionary<string, (DateTimeOffset At, string StatusWhenGone)> lastSeen = [];

    public ImmutableHashSet<string> ConnectedAgents => [.. open.Keys.Select(key => key.AgentKey)];
    public ImmutableDictionary<string, DateTimeOffset> LastMessages => lastSeen.ToImmutableDictionary(entry => entry.Key, entry => entry.Value.At);

    public void Seen(SessionKey key, DateTimeOffset now)
    {
        if (open.Count < SessionTracker.Capacity || open.ContainsKey(key)) open[key] = now;
        Remember(key, now, "inactive");
    }

    public void Closed(SessionKey key, DateTimeOffset now)
    {
        open.Remove(key);
        Remember(key, now, "disconnected");
    }

    /// <returns>True when a session was forgotten.</returns>
    public bool Expire(DateTimeOffset cutoff)
    {
        int before = open.Count;
        foreach (var (key, seen) in open)
            if (seen <= cutoff) open.Remove(key);
        return open.Count != before;
    }

    public AgentConnection StatusOf(string agentKey)
    {
        int count = open.Keys.Count(key => key.AgentKey == agentKey);
        return lastSeen.TryGetValue(agentKey, out var last)
            ? new(count > 0 ? "connected" : last.StatusWhenGone, count > 0, count, last.At)
            : new("not_connected", false, 0, null);
    }

    /// <summary>Custom Agents are not listed in GET /state, and remembering them would grow without bound.</summary>
    void Remember(SessionKey key, DateTimeOffset now, string statusWhenGone)
    {
        if (AgentCatalog.Find(key.AgentKey) is not null) lastSeen[key.AgentKey] = (now, statusWhenGone);
    }
}
