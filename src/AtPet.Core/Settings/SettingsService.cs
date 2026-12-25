using System.Collections.Immutable;

namespace AtPet.Core.Settings;

/// <summary>
/// The single owner of the user's settings. Updates apply in memory at once and are written in the
/// background, so a locked or read-only file can delay a save but never lose the latest state.
/// </summary>
public sealed class SettingsService : IAsyncDisposable
{
    /// <summary>Turns the many updates of a moving slider into a few writes.</summary>
    static readonly TimeSpan CollectUpdates = TimeSpan.FromMilliseconds(250);
    static readonly TimeSpan RetryAfterFailure = TimeSpan.FromSeconds(10);
    /// <summary>Pauses while another process has the file open. When they are used up, the save has failed.</summary>
    static readonly TimeSpan[] Backoff =
        [.. new[] { 50, 100, 200, 400, 800 }.Select(wait => TimeSpan.FromMilliseconds(wait))];

    readonly SettingsFile file;
    readonly TimeProvider time;
    readonly Lock gate = new();
    AppSettings current;
    AppSettings? saved;
    Exception? saveError;
    ImmutableArray<string> unreadFiles;
    bool isSaving, isClosed;
    TaskCompletionSource? flush;
    CancellationTokenSource hurry = new();

    public SettingsService(AppPaths paths, TimeProvider? time = null)
    {
        file = new(paths);
        this.time = time ?? TimeProvider.System;
        (current, bool isNew) = file.Load();
        saved = isNew ? null : current;
        unreadFiles = file.Unread;
        EnsureSaving();
    }

    public AppSettings Current => Volatile.Read(ref current);

    /// <summary>Raised on the thread that called <see cref="Update"/>.</summary>
    public event Action<AppSettings>? Changed;

    /// <summary>
    /// Raised on a background thread when saving starts or stops failing, and when saving gave one of the
    /// <see cref="UnreadFiles"/> another name. The value is the last error, or null once a save succeeds again.
    /// </summary>
    public event Action<Exception?>? SaveStateChanged;

    public Exception? SaveError => Volatile.Read(ref saveError);

    /// <summary>
    /// Files that are damaged or could not be opened at the start, so that <see cref="Current"/> began with older
    /// settings or the defaults. They are kept, and this is where they are now.
    /// </summary>
    public ImmutableArray<string> UnreadFiles => unreadFiles;

    public void Update(Func<AppSettings, AppSettings> change)
    {
        AppSettings next;
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(isClosed, this);
            next = change(current);
            if (next == current) return;
            Volatile.Write(ref current, next);
            EnsureSaving();
        }
        Changed?.Invoke(next);
    }

    /// <summary>Waits until the current state is on disk, or until saving has definitively failed.</summary>
    public Task FlushAsync()
    {
        lock (gate)
        {
            if (!isSaving && current == saved) return Task.CompletedTask;
            flush ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
            _ = hurry.CancelAsync();
            EnsureSaving();
            return flush.Task;
        }
    }

    /// <summary>Saves what is pending. Later updates throw.</summary>
    public async ValueTask DisposeAsync()
    {
        lock (gate) isClosed = true;
        await FlushAsync().ConfigureAwait(false);
    }

    void EnsureSaving()
    {
        if (isSaving || current == saved) return;
        isSaving = true;
        // On the pool, so that saving never needs the caller's thread, which may be blocked in a flush.
        _ = Task.Run(SaveUntilCurrentAsync);
    }

    async Task SaveUntilCurrentAsync()
    {
        try
        {
            await WaitUnlessFlushing(CollectUpdates).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            while (true)
            {
                var (state, error) = await SaveAsync().ConfigureAwait(false);
                if (Finish(state, error)) return;
                await WaitUnlessFlushing(error == null ? CollectUpdates : RetryAfterFailure)
                    .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
        catch
        {
            // Only a subscriber can throw here, and that must not end saving for good.
            lock (gate) isSaving = false;
            throw;
        }
    }

    /// <summary>Every attempt writes the newest state, not the one that was current when saving began.</summary>
    async Task<(AppSettings State, Exception? Error)> SaveAsync()
    {
        for (int attempt = 0; ; attempt++)
        {
            var state = Current;
            try
            {
                file.Save(state);
                return (state, null);
            }
            catch (Exception ex) when (!SettingsFile.IsInUse(ex) || attempt == Backoff.Length)
            {
                return (state, ex);
            }
            catch (IOException) { }
            await Task.Delay(Backoff[attempt], time).ConfigureAwait(false);
        }
    }

    /// <returns>True when there is nothing left to do.</returns>
    bool Finish(AppSettings state, Exception? error)
    {
        TaskCompletionSource? waiting = null;
        bool isDone, isTransition;
        lock (gate)
        {
            isTransition = (error == null) != (saveError == null) || file.Unread != unreadFiles;
            Volatile.Write(ref saveError, error);
            unreadFiles = file.Unread;
            if (error == null) saved = state;
            isDone = error == null ? current == saved : isClosed;
            if (isDone) isSaving = false;
            if (isDone || error != null) (waiting, flush) = (flush, null);
        }
        try
        {
            if (isTransition) SaveStateChanged?.Invoke(error);
        }
        finally { waiting?.SetResult(); }
        return isDone;
    }

    Task WaitUnlessFlushing(TimeSpan delay)
    {
        lock (gate)
        {
            if (flush != null) return Task.CompletedTask;
            if (hurry.IsCancellationRequested) hurry = new();
            return Task.Delay(delay, time, hurry.Token);
        }
    }
}
