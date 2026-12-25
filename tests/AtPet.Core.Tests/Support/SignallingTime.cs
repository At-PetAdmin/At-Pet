using System.Threading.Channels;
using Microsoft.Extensions.Time.Testing;

namespace AtPet.Core.Tests.Support;

/// <summary>Reports every timer that is started, so a test knows when advancing the clock will have an effect.</summary>
internal sealed class SignallingTime : FakeTimeProvider
{
    readonly Channel<TimeSpan> started = Channel.CreateUnbounded<TimeSpan>();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        started.Writer.TryWrite(dueTime);
        return timer;
    }

    public async Task<TimeSpan> NextTimerAsync() =>
        await started.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask()
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
}
