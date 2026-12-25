using System.IO.Pipelines;
using System.Text;
using AtPet.Bridge.Hooks;
using AtPet.Bridge.Tests.Support;

namespace AtPet.Bridge.Tests.Hooks;

public sealed class HookInputTests
{
    static readonly TimeSpan AlmostIdle = TimeSpan.FromSeconds(1.9);
    readonly Pipe pipe = new();
    readonly ObservedTime time = new();

    async Task SendAsync(string text) => await pipe.Writer.WriteAsync(Encoding.UTF8.GetBytes(text), TestContext.Current.CancellationToken);

    [Fact]
    public async Task A_pipe_that_stays_open_does_not_block_the_Agent()
    {
        var reading = HookInput.ReadAsync(pipe.Reader.AsStream(), time);
        await time.TimerStartedAsync();
        await SendAsync("{}");
        await time.TimerStartedAsync();
        time.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal("{}", await reading);
    }

    [Fact]
    public async Task A_slow_sender_may_finish()
    {
        var reading = HookInput.ReadAsync(pipe.Reader.AsStream(), time);
        foreach (string part in (string[])["{\"a\":", "\"漢", "字\"}"])
        {
            await time.TimerStartedAsync();
            time.Advance(AlmostIdle);
            await SendAsync(part);
        }
        await time.TimerStartedAsync();
        await pipe.Writer.CompleteAsync();
        Assert.Equal("{\"a\":\"漢字\"}", await reading);
    }

    [Fact]
    public async Task Oversized_payloads_are_refused()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => HookInput.ReadAsync(new MemoryStream(new byte[(1 << 20) + 1]), time));
        Assert.Equal(1 << 20, (await HookInput.ReadAsync(new MemoryStream(new byte[1 << 20]), time)).Length);
    }
}
