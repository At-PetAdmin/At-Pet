using Microsoft.Extensions.Time.Testing;

namespace AtPet.Bridge.Tests.Support;

/// <summary>Tells the test when the code under test has started to wait.</summary>
internal sealed class ObservedTime : FakeTimeProvider
{
    readonly SemaphoreSlim timers = new(0);

    public Task TimerStartedAsync() => timers.WaitAsync(TestContext.Current.CancellationToken);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        timers.Release();
        return timer;
    }
}

/// <summary>Lets every delay pass at once while the clock still moves by its full length.</summary>
internal sealed class HastyTime : FakeTimeProvider
{
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        if (dueTime > TimeSpan.Zero) ThreadPool.QueueUserWorkItem(_ => Advance(dueTime));
        return timer;
    }
}
