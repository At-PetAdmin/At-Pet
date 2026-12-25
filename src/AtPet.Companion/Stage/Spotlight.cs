using System.Collections.Immutable;
using AtPet.Core.Pets;
using AtPet.Gateway;

namespace AtPet.Companion.Stage;

/// <summary>What a pet does next. It says the message, or a line of its own when there is only a quote category.</summary>
/// <param name="Animation">Null returns to normal life.</param>
internal sealed record Cue(string? Animation, string? Message = null, QuoteCategory? Quote = null);

/// <summary>
/// Decides which of its sessions a pet shows. The most urgent ones interrupt; equally urgent ones take turns.
/// </summary>
internal sealed class Spotlight(TimeProvider time)
{
    static readonly TimeSpan Turn = TimeSpan.FromSeconds(1.8);
    /// <summary>Least time between two pictures of the same session, because tools can start many times a second.</summary>
    static readonly TimeSpan Pace = TimeSpan.FromSeconds(.8);

    readonly record struct SessionId(string Client, string Agent, string Session)
    {
        public static SessionId Of(AgentSession session) => new(session.ClientId, session.AgentKey, session.SessionId);
    }

    /// <summary>The last picture shown of each session, so that nothing is said again when its next turn comes.</summary>
    readonly Dictionary<SessionId, AgentSession> shown = [];
    long turnStart, pictureStart;

    public AgentSession? Current { get; private set; }

    /// <returns>Null while the pet goes on with what it is doing.</returns>
    public Cue? Advance(ImmutableArray<AgentSession> sessions)
    {
        var next = Choose(sessions);
        foreach (var gone in shown.Keys.Except(sessions.Select(SessionId.Of)).ToArray()) shown.Remove(gone);
        if (next == Current) return null;

        pictureStart = time.GetTimestamp();
        Current = next;
        if (next == null) return new(null);
        var id = SessionId.Of(next);
        var before = shown.GetValueOrDefault(id);
        shown[id] = next;
        var quote = QuoteFor(next);
        return new(next.Animation, next.Message != "" && next.Message != before?.Message ? next.Message : null,
            quote != QuoteFor(before) ? quote : null);
    }

    /// <summary>Shows the current session again, for pets that were just told to do something else.</summary>
    public void Restart() => Current = null;

    AgentSession? Choose(ImmutableArray<AgentSession> sessions)
    {
        if (sessions.IsEmpty) return null;
        int urgency = sessions.Max(Casting.UrgencyOf);
        var candidates = sessions.RemoveAll(session => Casting.UrgencyOf(session) < urgency);
        int index = Current == null ? -1 : candidates.Select(SessionId.Of).ToList().IndexOf(SessionId.Of(Current));
        if (index < 0 || time.GetElapsedTime(turnStart) >= Turn)
        {
            turnStart = time.GetTimestamp();
            int following = (index + 1) % candidates.Length;
            if (following != index) return candidates[following];
        }
        bool isEarly = time.GetElapsedTime(pictureStart) < Pace;
        return isEarly && urgency <= Casting.UrgencyOf(Current!) ? Current : candidates[index];
    }

    static QuoteCategory? QuoteFor(AgentSession? session) => session?.Animation switch
    {
        "done" => QuoteCategory.Done,
        "error" => QuoteCategory.Error,
        // A denied Codex tool uses the cancellation animation, but the turn can still finish or be interrupted.
        "cancelled" when session.IsRefused && session.AgentKey == "openaicodex" => null,
        "cancelled" => QuoteCategory.Cancel,
        _ => null
    };
}
