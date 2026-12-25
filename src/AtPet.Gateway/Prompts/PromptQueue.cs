using System.Text.Json.Serialization;

namespace AtPet.Gateway.Prompts;

[JsonConverter(typeof(JsonStringEnumConverter<PromptStatus>))]
internal enum PromptStatus
{
    [JsonStringEnumMemberName("pending")] Pending,
    [JsonStringEnumMemberName("allowed_once")] AllowedOnce,
    [JsonStringEnumMemberName("denied")] Denied,
    [JsonStringEnumMemberName("answered")] Answered,
    [JsonStringEnumMemberName("cancelled")] Cancelled,
    /// <summary>Withdrawn without a decision; never seen by a poller because the prompt is gone.</summary>
    [JsonStringEnumMemberName("expired")] Expired
}

/// <param name="heldByHook">The Agent waits on an open request instead of polling.</param>
internal sealed class PendingPrompt(AgentPrompt prompt, bool heldByHook)
{
    readonly TaskCompletionSource<PromptStatus> outcome = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public AgentPrompt Prompt => prompt;
    public bool HeldByHook => heldByHook;
    public PromptStatus Status { get; private set; } = PromptStatus.Pending;
    /// <summary>Null unless a question was answered.</summary>
    public string? Reply { get; private set; }
    /// <summary>Since the sender last asked for the decision. Null when it never has, or waits as a hook.</summary>
    public TimeSpan? Silence { get; set; }
    public Task<PromptStatus> Outcome => outcome.Task;

    public void Settle(PromptStatus status, string? reply = null)
    {
        if (Status != PromptStatus.Pending) return;
        (Status, Reply) = (status, reply);
        outcome.SetResult(status);
    }
}

/// <summary>Requests waiting for the user, oldest first. The caller supplies the time and the locking.</summary>
internal sealed class PromptQueue
{
    public const int Capacity = 128, CapacityPerClient = 16;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    /// <summary>A sender that used to ask and stays silent for this long is gone. See docs/local-api.md.</summary>
    public static readonly TimeSpan LongestSilence = TimeSpan.FromSeconds(10);
    /// <summary>The queue is looked at several times a second. A longer pause means that this PC was asleep.</summary>
    static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(1);
    const int ReplyLength = 4000;

    // Also holds decided prompts until their sender has collected the decision.
    readonly OrderedDictionary<string, PendingPrompt> prompts = [];
    DateTimeOffset lastLook;

    public IEnumerable<AgentPrompt> Undecided =>
        prompts.Values.Where(entry => entry.Status == PromptStatus.Pending).Select(entry => entry.Prompt);

    /// <returns>Null when the client or the queue has too many open requests.</returns>
    public PendingPrompt? Add(AgentPrompt prompt, bool heldByHook)
    {
        if (prompts.Count >= Capacity
            || prompts.Values.Count(entry => entry.Prompt.ClientId == prompt.ClientId) >= CapacityPerClient) return null;
        var entry = new PendingPrompt(prompt, heldByHook);
        prompts.Add(prompt.RequestId, entry);
        return entry;
    }

    public PendingPrompt? Find(string requestId) => prompts.GetValueOrDefault(requestId);

    /// <returns>The prompt, or null when it is gone or already decided.</returns>
    public AgentPrompt? Decide(string requestId, PromptAnswer answer)
    {
        if (Find(requestId) is not { Status: PromptStatus.Pending, Prompt: var prompt } entry) return null;
        switch (prompt.Kind, answer)
        {
            case (PromptKind.Permission, AllowOnce): entry.Settle(PromptStatus.AllowedOnce); break;
            case (PromptKind.Permission, Refuse): entry.Settle(PromptStatus.Denied); break;
            case (PromptKind.Question, Reply reply): entry.Settle(PromptStatus.Answered, reply.Text.Truncate(ReplyLength)); break;
            case (PromptKind.Question, Refuse): entry.Settle(PromptStatus.Cancelled); break;
            default: throw new ArgumentException($"This answer does not fit a {prompt.Kind}.", nameof(answer));
        }
        if (entry.HeldByHook) prompts.Remove(requestId);
        return prompt;
    }

    /// <returns>True when an undecided prompt disappeared.</returns>
    public bool Remove(string requestId)
    {
        if (!prompts.Remove(requestId, out var entry)) return false;
        bool undecided = entry.Status == PromptStatus.Pending;
        entry.Settle(PromptStatus.Expired);
        return undecided;
    }

    public bool Expire(DateTimeOffset now)
    {
        // While this PC was asleep, senders could not ask either.
        var passed = TimeSpan.FromTicks(Math.Clamp((now - lastLook).Ticks, 0, LongestPause.Ticks));
        lastLook = now;
        foreach (var entry in prompts.Values) entry.Silence += passed;
        return RemoveAll(entry => entry.Prompt.CreatedAt <= now - Lifetime || entry.Silence >= LongestSilence);
    }

    /// <returns>True when an undecided prompt disappeared.</returns>
    public bool RemoveAll(Func<PendingPrompt, bool> condition)
    {
        bool changed = false;
        foreach (string requestId in prompts.Where(entry => condition(entry.Value)).Select(entry => entry.Key).ToArray())
            changed |= Remove(requestId);
        return changed;
    }
}
