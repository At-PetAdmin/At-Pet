using System.Collections.Immutable;
using AtPet.Companion.Stage;
using AtPet.Core.Pets;
using AtPet.Gateway;
using Microsoft.Extensions.Time.Testing;
using static AtPet.Companion.Tests.Stage.Support.Sessions;

namespace AtPet.Companion.Tests.Stage;

public sealed class SpotlightTests
{
    readonly FakeTimeProvider time = new();
    readonly Spotlight spotlight;

    public SpotlightTests() => spotlight = new(time);

    Cue? Show(params ImmutableArray<AgentSession> sessions) => spotlight.Advance(sessions);

    Cue? ShowAfter(double seconds, params ImmutableArray<AgentSession> sessions)
    {
        time.Advance(TimeSpan.FromSeconds(seconds));
        return Show(sessions);
    }

    [Fact]
    public void Shows_a_session_until_it_is_gone()
    {
        Assert.Null(Show());
        var session = Session("a", "tool", "Read");
        Assert.Equal(new("tool", "Read"), Show(session));
        Assert.Null(ShowAfter(5, session));
        Assert.Equal(new(null), Show());
        Assert.Null(ShowAfter(5));
    }

    [Fact]
    public void Equal_sessions_take_turns_and_say_things_once()
    {
        AgentSession a = Session("a", "tool", "Read"), b = Session("b", "work", "Build"), c = Session("c", "thinking");
        Assert.Equal(new("tool", "Read"), Show(a, b, c));
        Assert.Null(ShowAfter(1.79, a, b, c));
        Assert.Equal(new("work", "Build"), ShowAfter(.01, a, b, c));
        Assert.Null(ShowAfter(1.79, a, b, c));
        Assert.Equal(new("thinking"), ShowAfter(.01, a, b, c));
        Assert.Equal(new("tool"), ShowAfter(1.8, a, b, c));
        Assert.Equal(new("work"), ShowAfter(1.8, a, b, c));
        b = Session("b", "work", "Test");
        Assert.Equal(new("work", "Test"), ShowAfter(1, a, b, c));
    }

    [Fact]
    public void Finished_sessions_do_not_repeat_their_quotes_when_they_take_turns()
    {
        AgentSession a = Session("a", "done"), b = Session("b", "cancelled");
        Assert.Equal(new("done", Quote: QuoteCategory.Done), Show(a, b));
        Assert.Equal(new("cancelled", Quote: QuoteCategory.Cancel), ShowAfter(1.8, a, b));
        Assert.Equal(new("done"), ShowAfter(1.8, a, b));
    }

    [Fact]
    public void The_turn_ends_when_the_session_does()
    {
        AgentSession a = Session("a", "tool"), b = Session("b", "work");
        Show(a, b);
        Assert.Equal(new("work"), ShowAfter(.1, b));
        // The new turn is a whole one.
        a = Session("a", "tool");
        Assert.Null(ShowAfter(1.75, b, a));
        Assert.Equal(new("tool"), ShowAfter(.05, b, a));
    }

    [Theory]
    [InlineData("permission", "error")]
    [InlineData("error", "done")]
    [InlineData("error", "cancelled")]
    [InlineData("done", "tool")]
    [InlineData("cancelled", "thinking")]
    [InlineData("done", "an animation of a custom event")]
    public void The_more_urgent_session_interrupts_and_keeps_the_stage(string urgent, string other)
    {
        AgentSession first = Session("a", other), second = Session("b", urgent);
        Show(first);
        Assert.Equal(urgent, ShowAfter(.01, first, second)?.Animation);
        Assert.Null(ShowAfter(10, first, second));
        Assert.Equal(other, ShowAfter(.01, first)?.Animation);
    }

    [Fact]
    public void One_session_changes_the_picture_at_most_every_800_milliseconds()
    {
        Show(Session("a", "tool", "Read"));
        Assert.Null(ShowAfter(.5, Session("a", "thinking")));
        var latest = Session("a", "tool", "Edit");
        Assert.Null(ShowAfter(.29, latest));
        Assert.Equal(new("tool", "Edit"), ShowAfter(.01, latest));

        // Also when a turn of 1.8 s ends just then.
        latest = Session("a", "tool", "Write");
        Assert.Equal(new("tool", "Write"), ShowAfter(.9, latest));
        Assert.Null(ShowAfter(.2, Session("a", "thinking")));
        Assert.Equal(new("thinking"), ShowAfter(.6, Session("a", "thinking")));
    }

    [Fact]
    public void Good_and_bad_news_do_not_wait()
    {
        Show(Session("a", "tool"));
        Assert.Equal(new("done", Quote: QuoteCategory.Done), ShowAfter(.01, Session("a", "done")));
        Assert.Equal(new("error", Quote: QuoteCategory.Error), ShowAfter(.01, Session("a", "error")));
        Assert.Null(ShowAfter(.01, Session("a", "tool")));
    }

    [Fact]
    public void A_message_takes_the_place_of_the_quote()
    {
        Assert.Equal(new("done", "All tests pass", QuoteCategory.Done), Show(Session("a", "done", "All tests pass")));
        Assert.Equal(new("thinking"), ShowAfter(1, Session("a", "thinking", "All tests pass")));
        // Said already, so there is room for a quote.
        Assert.Equal(new("done", Quote: QuoteCategory.Done), ShowAfter(1, Session("a", "done", "All tests pass")));
    }

    [Fact]
    public void The_same_message_counts_again_after_another_one()
    {
        Assert.Equal("Read", Show(Session("a", "tool", "Read"))?.Message);
        Assert.Null(ShowAfter(1, Session("a", "tool", "Read"))?.Message);
        Assert.Null(ShowAfter(1, Session("a", "thinking"))?.Message);
        Assert.Equal("Read", ShowAfter(1, Session("a", "tool", "Read"))?.Message);
    }

    [Fact]
    public void After_a_restart_the_picture_comes_back_without_the_words()
    {
        var session = Session("a", "tool", "Read");
        Show(session);
        spotlight.Restart();
        Assert.Equal(new("tool"), Show(session));
        Assert.Null(Show(session));
    }

    [Fact]
    public void Clients_do_not_mix_up_sessions_with_the_same_id()
    {
        var one = Session("1", "tool", "Read");
        var other = Session("1", "tool", "Read") with { ClientId = "other" };
        Assert.Equal("Read", Show(one, other)?.Message);
        Assert.Equal("Read", ShowAfter(1.8, one, other)?.Message);
    }
}
