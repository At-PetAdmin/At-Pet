using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using AtPet.Gateway.Sessions;

namespace AtPet.Gateway.Tests.Sessions;

public sealed class EventMeaningTests
{
    [Theory]
    [InlineData("started", "thinking")]
    [InlineData("user_prompt_submit", "thinking")]
    [InlineData("ASSISTANT_MESSAGE", "thinking")]
    [InlineData("tool_start", "tool")]
    [InlineData("PreToolUse", "tool")]
    [InlineData("tool-running", "tool")]
    [InlineData("post_tool_use", "thinking")]
    [InlineData("permission_requested", "permission")]
    [InlineData("permission_approved", "thinking")]
    [InlineData("permission_denied", "cancelled")]
    [InlineData("work", "work")]
    [InlineData("reflection", "review")]
    [InlineData("agent_turn_complete", "done")]
    [InlineData("interrupted", "cancelled")]
    [InlineData("api_error", "error")]
    [InlineData("tool_failed", "error")]
    [InlineData("idle", "idle")]
    [InlineData("session.ended", "idle")]
    [InlineData("connected", "")]
    [InlineData("something new", "")]
    public void Any_spelling_of_an_event_has_an_animation(string name, string animation) =>
        Assert.Equal(animation, EventMeaning.Of(name).Animation);

    [Fact]
    public void Everything_the_bridge_can_report_is_understood()
    {
        string[] names = [.. Directory.GetFiles(Path.GetFullPath("../../../src/AtPet.Bridge/Profiles", Path.GetDirectoryName(ThisFile())!), "*.json")
            .SelectMany(file => Regex.Matches(File.ReadAllText(file), "\"event\": \"(\\w+)\"")).Select(match => match.Groups[1].Value).Distinct()];
        Assert.Contains("completed", names);
        Assert.All(names, name => Assert.NotEqual(EventMeaning.Of("something new"), EventMeaning.Of(name)));

        static string ThisFile([CallerFilePath] string path = "") => path;
    }
}
