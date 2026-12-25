using System.Collections.Concurrent;

namespace AtPet.Companion.Tests.ViewModels.Support;

/// <summary>
/// Plays the client's UI thread: everything awaited or posted inside <see cref="Run"/> continues on the
/// calling thread, one thing after the other.
/// </summary>
internal sealed class UiLoop : SynchronizationContext, IUiThread
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    readonly BlockingCollection<Action> work = [];
    readonly List<(Func<bool> Condition, TaskCompletionSource Reached)> waiting = [];

    public static void Run(Func<UiLoop, Task> body)
    {
        var before = Current;
        var loop = new UiLoop();
        SetSynchronizationContext(loop);
        try
        {
            var test = body(loop);
            while (!test.IsCompleted)
            {
                if (!loop.work.TryTake(out var next, Patience)) throw new TimeoutException("Nothing happened any more.");
                next();
                loop.Check();
            }
            test.GetAwaiter().GetResult();
        }
        finally { SetSynchronizationContext(before); }
    }

    public void Post(Action action) => work.Add(action);
    public override void Post(SendOrPostCallback callback, object? state) => work.Add(() => callback(state));

    /// <summary>Waits until something that happened on this thread made the condition true.</summary>
    public Task Until(Func<bool> condition)
    {
        if (condition()) return Task.CompletedTask;
        var reached = new TaskCompletionSource();
        waiting.Add((condition, reached));
        return reached.Task;
    }

    void Check()
    {
        foreach (var entry in waiting.Where(entry => entry.Condition()).ToList())
        {
            waiting.Remove(entry);
            entry.Reached.SetResult();
        }
    }
}
