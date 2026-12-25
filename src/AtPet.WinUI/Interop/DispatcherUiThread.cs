using AtPet.Companion;
using Microsoft.UI.Dispatching;

namespace AtPet.WinUI.Interop;

/// <summary>
/// Work posted after the queue has shut down is dropped: there is no UI left to update. The context of the Windows App
/// SDK throws instead, so that an <c>await</c> that is still open when At-Pet quits would end it with a crash.
/// </summary>
internal sealed class DispatcherUiThread(DispatcherQueue queue, CrashReporter crashes) : SynchronizationContext, IUiThread
{
    /// <summary>Only on the UI thread.</summary>
    public static new DispatcherUiThread Current => (DispatcherUiThread)SynchronizationContext.Current!;

    /// <summary>
    /// Reports an error and passes it on. For every callback whose errors App.UnhandledException never hears of: those of
    /// the queue, timers, AppWindow, XamlRoot and the tray icon.
    /// </summary>
    public void Run(Action action)
    {
        try
        {
            action();
        }
        catch (Exception error)
        {
            crashes.Report("UI", error);
            throw;
        }
    }

    public void Post(Action action) => queue.TryEnqueue(() => Run(action));
    public override void Post(SendOrPostCallback callback, object? state) => Post(() => callback(state));
    public override void Send(SendOrPostCallback callback, object? state) => throw new NotSupportedException();
    public override SynchronizationContext CreateCopy() => new DispatcherUiThread(queue, crashes);
}
