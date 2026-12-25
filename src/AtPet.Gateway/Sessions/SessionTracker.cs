using System.Collections.Immutable;

namespace AtPet.Gateway.Sessions;

/// <summary>
/// Turns events into the sessions the user sees. Pure state: the caller supplies the time and the locking.
/// </summary>
internal sealed class SessionTracker
{
    public const int Capacity = 4096;
    const int ResultCapacity = 50;
    /// <summary>Also how long a finished session keeps refusing late events.</summary>
    static readonly TimeSpan Memory = TimeSpan.FromMinutes(30);
    static readonly TimeSpan FinishedDisplay = TimeSpan.FromSeconds(5);
    static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(5);

    sealed class Session
    {
        public EventOrder Order { get; } = new();
        public DateTimeOffset LastActivity { get; set; }
        /// <summary>Unlike <see cref="LastActivity"/>, this does not count what the user decided.</summary>
        public DateTimeOffset? LastEvent { get; set; }
        public string ParentSessionId { get; set; } = "";
        public bool IsSubagent { get; set; }
        /// <summary>Null while there is nothing to show.</summary>
        public AgentSession? Display { get; set; }
    }

    readonly OrderedDictionary<SessionKey, Session> sessions = [];
    readonly List<TaskResult> results = [];
    DateTimeOffset latest;

    public ConnectionLog Connections { get; } = new();

    public ImmutableArray<AgentSession> Visible => [.. sessions.Values.Select(session => session.Display).OfType<AgentSession>()];

    /// <summary>Newest first.</summary>
    public ImmutableArray<TaskResult> Results => [.. results];

    /// <summary>Muted Agents are tracked but not shown, so that unmuting one resumes in the right order.</summary>
    public ImmutableHashSet<string> Muted
    {
        get;
        set
        {
            field = value;
            foreach (var (key, session) in sessions)
                if (value.Contains(key.AgentKey)) session.Display = null;
        }
    } = [];

    /// <returns>Null when the event was applied.</returns>
    public Refusal? Accept(string clientId, AgentEvent e, DateTimeOffset now)
    {
        FollowClock(now);
        if (e.OccurredAt > now + ClockTolerance) return Refusal.FromTheFuture;
        var key = new SessionKey(clientId, AgentCatalog.Normalize(e.AgentApp), e.SessionId);
        bool known = sessions.TryGetValue(key, out var session);
        if (!known && sessions.Count >= Capacity) return Refusal.TooManySessions;
        session ??= new();
        if (session.Order.Check(e) is { } refusal) return refusal;

        session.Order.Apply(e);
        session.LastActivity = now;
        session.LastEvent = now;
        if (e.ParentSessionId != "") session.ParentSessionId = e.ParentSessionId;
        session.IsSubagent |= e.IsSubagent || session.ParentSessionId != "";
        if (!known) sessions.Add(key, session);

        bool isClosed = e.Meaning.Phase == EventPhase.SessionEnd;
        if (session.ParentSessionId == "")
        {
            if (isClosed) Connections.Closed(key, now);
            else Connections.Seen(key, now);
        }
        // The end of a subagent can arrive after that of the Agent, which it must not open again.
        else if (!isClosed) Connections.Seen(key with { SessionId = session.ParentSessionId }, now);

        Show(key, session, e, now);
        if (isClosed || e.Meaning == EventMeaning.Cancelled) HideSubagents(key);
        return null;
    }

    /// <summary>
    /// Shows what the user decided. This is not an event of the sender, so it consumes no sequence number and
    /// shows nothing once the session has moved on. A refusal does not end the turn: the Agent learns of it and goes on.
    /// </summary>
    public void ApplyDecision(AgentPrompt prompt, bool allowed, DateTimeOffset now)
    {
        var key = SessionKey.Of(prompt);
        if (sessions.TryGetValue(key, out var session))
        {
            if (!allowed) session.Order.ForgetTools();
            if (session.Order.TurnFinished || session.LastEvent > prompt.CreatedAt) return;
        }
        else
        {
            if (sessions.Count >= Capacity) return;
            sessions.Add(key, session = new());
        }
        session.LastActivity = now;
        if (Muted.Contains(key.AgentKey)) return;

        var display = session.Display ?? new AgentSession(key.ClientId, prompt.AgentApp, key.SessionId, "", "", 0, now,
            "", "", session.IsSubagent, session.ParentSessionId);
        session.Display = display with
        {
            Animation = !allowed ? "cancelled" : session.Order.RunningTools > 0 ? "tool" : "thinking",
            ActiveToolCount = session.Order.RunningTools,
            UpdatedAt = now,
            IsRefused = !allowed,
            // A sender without events never says that it goes on.
            IsFinished = !allowed && session.LastEvent == null
        };
    }

    /// <returns>True when something visible changed.</returns>
    public bool Expire(DateTimeOffset now)
    {
        FollowClock(now);
        var cutoff = now - Memory;
        bool changed = Connections.Expire(cutoff);
        for (int i = sessions.Count - 1; i >= 0; i--)
        {
            var session = sessions.GetAt(i).Value;
            if (session.Display is { } display
                && display.UpdatedAt <= (display.IsFinished || display.IsRefused ? now - FinishedDisplay : cutoff))
            {
                session.Display = display.IsFinished || !display.IsRefused ? null
                    : display with { Animation = "thinking", IsRefused = false };
                changed = true;
            }
            if (session.LastActivity <= cutoff) sessions.RemoveAt(i);
        }
        return changed;
    }

    /// <summary>
    /// Windows sets a wrong clock back. Without this, sessions would refuse their next events and finished ones
    /// would stay until the old time is reached again.
    /// </summary>
    void FollowClock(DateTimeOffset now)
    {
        if (now < latest)
        {
            foreach (var session in sessions.Values)
            {
                session.Order.ForgetTime();
                if (session.LastActivity > now) session.LastActivity = now;
                if (session.LastEvent > now) session.LastEvent = now;
                if (session.Display is { } display && display.UpdatedAt > now) session.Display = display with { UpdatedAt = now };
            }
        }
        latest = now;
    }

    /// <summary>Nobody reports their end when the Agent is closed or stopped. One that does go on shows itself again.</summary>
    void HideSubagents(SessionKey parent)
    {
        foreach (var (key, session) in sessions)
            if (key with { SessionId = session.ParentSessionId } == parent) session.Display = null;
    }

    void Show(SessionKey key, Session session, AgentEvent e, DateTimeOffset now)
    {
        // What a subagent has finished is not the task, so it just leaves.
        if (Muted.Contains(key.AgentKey) || e.Meaning.Animation == "idle" || session.IsSubagent && e.EndsTurn)
        {
            session.Display = null;
            return;
        }
        if (e.Meaning.Animation == "") return;

        int running = session.Order.RunningTools;
        string animation = e.Meaning == EventMeaning.ToolEnded && running > 0 ? "tool" : e.Meaning.Animation;
        session.Display = new(key.ClientId, AgentCatalog.DisplayNameOf(e.AgentApp), key.SessionId, animation, e.Message,
            running, now, e.Model, e.Source, session.IsSubagent, session.ParentSessionId)
        {
            IsFinished = e.EndsTurn, IsRefused = e.Meaning == EventMeaning.Refused
        };
        if (!e.EndsTurn) return;

        results.Insert(0, new(key.SessionId, session.Display.AgentApp, animation, e.Message, now));
        if (results.Count > ResultCapacity) results.RemoveAt(ResultCapacity);
    }
}
