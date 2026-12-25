using System.Collections.Immutable;
using AtPet.Gateway.Http;
using AtPet.Gateway.Prompts;
using AtPet.Gateway.Sessions;

namespace AtPet.Gateway;

/// <summary>
/// Everything the running gateway knows. Guards the parts below with one lock and announces changes after
/// releasing it, so a handler may call back in.
/// </summary>
internal sealed class GatewayState(GatewayPolicy initialPolicy, TimeProvider time)
{
    const int CommandCapacity = 128;

    readonly Lock gate = new();
    readonly SessionTracker sessions = new() { Muted = initialPolicy.MutedAgents };
    readonly PromptQueue prompts = new();
    readonly Queue<PetCommand> commands = [];
    ImmutableArray<PetPresence> pets = [];
    volatile GatewayPolicy policy = initialPolicy;
    TaskCompletionSource stateChanged = NewSignal();

    /// <summary>Raised on any thread, outside the lock.</summary>
    public event Action? Changed;

    public GatewayPolicy Policy
    {
        get => policy;
        set
        {
            lock (gate)
            {
                if (policy == value) return;
                policy = value;
                sessions.Muted = value.MutedAgents;
            }
            Publish();
        }
    }

    public GatewaySnapshot Read()
    {
        GatewaySnapshot snapshot;
        bool expired;
        lock (gate)
        {
            expired = Expire();
            snapshot = new(sessions.Visible, [.. prompts.Undecided], sessions.Results, sessions.Connections.ConnectedAgents)
            {
                LastMessages = sessions.Connections.LastMessages
            };
        }
        if (expired) Publish();
        return snapshot;
    }

    /// <summary>What administrators see over HTTP, and a task that completes when it is out of date.</summary>
    public (StateBody Body, Task Outdated) ReadForAdministrator()
    {
        bool expired;
        lock (gate) expired = Expire();
        if (expired) Publish();
        // Taken before the state: a change in between then causes one more message instead of a lost one.
        var outdated = Volatile.Read(ref stateChanged).Task;
        lock (gate)
        {
            return (new(pets, policy.Enabled, policy.AcceptsPermissions, sessions.Visible, sessions.Results,
                [.. prompts.Undecided.Select(PromptBody.From)],
                [.. AgentCatalog.Profiles.Select(profile => AgentSourceBody.From(profile, sessions.Connections.StatusOf(profile.Key)))]),
                outdated);
        }
    }

    public void ReportPets(ImmutableArray<PetPresence> current)
    {
        lock (gate)
        {
            if (pets.SequenceEqual(current)) return;
            pets = current;
        }
        AnnounceState();
    }

    /// <returns>False when the client does not collect its commands.</returns>
    public bool Enqueue(PetCommand command)
    {
        lock (gate)
        {
            if (commands.Count >= CommandCapacity) return false;
            commands.Enqueue(command);
        }
        Changed?.Invoke();
        return true;
    }

    public ImmutableArray<PetCommand> TakeCommands()
    {
        lock (gate)
        {
            ImmutableArray<PetCommand> taken = [.. commands];
            commands.Clear();
            return taken;
        }
    }

    public void Accept(string clientId, AgentEvent e)
    {
        lock (gate)
        {
            if (sessions.Accept(clientId, e, time.GetUtcNow()) is not null) return;
            // Not at the end of a turn: subagents in the background ask under the id of the session and may still wait.
            var session = new SessionKey(clientId, AgentCatalog.Normalize(e.AgentApp), e.SessionId);
            if (e.Meaning.Phase == EventPhase.SessionEnd) prompts.RemoveAll(entry => SessionKey.Of(entry.Prompt) == session);
        }
        Publish();
    }

    /// <returns>Null when too many requests are open.</returns>
    public PendingPrompt? Submit(AgentPrompt prompt, bool heldByHook)
    {
        PendingPrompt? entry;
        bool changed;
        lock (gate)
        {
            changed = Expire();
            entry = prompts.Add(prompt, heldByHook);
            if (entry is not null)
            {
                sessions.Connections.Seen(SessionKey.Of(prompt), prompt.CreatedAt);
                changed = true;
            }
        }
        if (changed) Publish();
        return entry;
    }

    public bool Decide(string requestId, PromptAnswer answer)
    {
        AgentPrompt? decided;
        bool changed;
        lock (gate)
        {
            changed = Expire();
            decided = prompts.Decide(requestId, answer);
            if (decided is { Kind: PromptKind.Permission }) sessions.ApplyDecision(decided, answer is AllowOnce, time.GetUtcNow());
        }
        if (changed || decided is not null) Publish();
        return decided is not null;
    }

    /// <summary>Reads a prompt for its sender. A decision is handed out once.</summary>
    /// <returns>Null when the client has no such prompt.</returns>
    public PendingPrompt? Collect(string clientId, Func<AgentPrompt, bool> mayRead, string requestId) =>
        Take(requestId, mayRead, entry => entry.Status != PromptStatus.Pending, clientId);

    /// <summary>Withdraws a prompt, unless a hook is waiting for it.</summary>
    /// <returns>Null when the client has no such prompt.</returns>
    public PendingPrompt? Cancel(Func<AgentPrompt, bool> mayRead, string requestId) =>
        Take(requestId, mayRead, entry => !entry.HeldByHook);

    /// <summary>The hook that was waiting has its answer or is gone.</summary>
    public void Release(string requestId) => Take(requestId, _ => true, _ => true);

    PendingPrompt? Take(string requestId, Func<AgentPrompt, bool> mayRead, Func<PendingPrompt, bool> removes, string? pollingClient = null)
    {
        PendingPrompt? entry;
        bool changed;
        lock (gate)
        {
            changed = Expire();
            entry = prompts.Find(requestId) is { } found && mayRead(found.Prompt) ? found : null;
            // An administrator may look as well, but that says nothing about the sender.
            if (entry is { HeldByHook: false } && entry.Prompt.ClientId == pollingClient) entry.Silence = TimeSpan.Zero;
            if (entry is not null && removes(entry)) changed |= prompts.Remove(requestId);
        }
        if (changed) Publish();
        return entry;
    }

    bool Expire()
    {
        var now = time.GetUtcNow();
        return prompts.Expire(now) | sessions.Expire(now);
    }

    void Publish()
    {
        AnnounceState();
        Changed?.Invoke();
    }

    void AnnounceState() => Interlocked.Exchange(ref stateChanged, NewSignal()).SetResult();

    static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
