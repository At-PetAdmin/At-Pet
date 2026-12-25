using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Windows.Win32;

namespace AtPet.WinUI;

/// <summary>
/// Allows one At-Pet per profile, because two would overwrite each other's settings and compete for the port.
/// The AppInstance class of the Windows App SDK does not see copies of the program in another folder.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    /// <summary>Longer than quitting takes, see Client.</summary>
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(4);

    /// <summary>Belongs to the running instance. Windows passes it on when that instance ends, however it ends.</summary>
    readonly Mutex running;
    readonly EventWaitHandle launch, leaving;
    RegisteredWaitHandle? waiting;

    SingleInstance(Mutex running, EventWaitHandle launch, EventWaitHandle leaving)
    {
        (this.running, this.launch, this.leaving) = (running, launch, leaving);
        // Processes that wait as well have kept the state of the previous instance. In this order, because they
        // report their launch as soon as nobody is leaving any more.
        launch.Reset();
        leaving.Reset();
    }

    /// <summary>
    /// Waits for an instance that is quitting and then takes its place. The thread that calls this must also dispose
    /// the result.
    /// </summary>
    /// <returns>Null when another instance is running. It has been told about this launch.</returns>
    public static SingleInstance? TryStart(string dataDirectory)
    {
        string name = @"Local\AtPet-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(dataDirectory).ToUpperInvariant())));
        Mutex? running = null;
        EventWaitHandle? launch = null, leaving = null;
        SingleInstance? instance = null;
        try
        {
            running = new(false, name + "-running");
            launch = new(false, EventResetMode.AutoReset, name + "-launch");
            leaving = new(false, EventResetMode.ManualReset, name + "-leaving");
            long start = Stopwatch.GetTimestamp();
            do
            {
                if (TryTake(running)) return instance = new(running, launch, leaving);
                // While it is quitting, the other one does not react any more.
            }
            while (leaving.WaitOne(0) && Stopwatch.GetElapsedTime(start) < Patience);
            // The user started this process, so only this one can let the other come to the front.
            PInvoke.AllowSetForegroundWindow(PInvoke.ASFW_ANY);
            launch.Set();
        }
        catch (UnauthorizedAccessException)
        {
            // It runs as administrator and cannot be reached.
        }
        finally
        {
            if (instance == null)
            {
                running?.Dispose();
                launch?.Dispose();
                leaving?.Dispose();
            }
        }
        return null;
    }

    static bool TryTake(Mutex running)
    {
        try { return running.WaitOne(50); }
        // The other instance crashed or was ended by the task manager.
        catch (AbandonedMutexException) { return true; }
    }

    /// <param name="launched">Called on a background thread each time the user starts At-Pet again.</param>
    public void Listen(Action launched) =>
        waiting = ThreadPool.RegisterWaitForSingleObject(launch, (_, _) => launched(), null, Timeout.InfiniteTimeSpan, executeOnlyOnce: false);

    /// <summary>From here on, starting At-Pet waits until this instance has ended.</summary>
    public void Leave() => leaving.Set();

    /// <summary>From here on, starting At-Pet starts a new instance.</summary>
    public void Dispose()
    {
        waiting?.Unregister(null);
        running.ReleaseMutex();
        running.Dispose();
        launch.Dispose();
        leaving.Dispose();
    }
}
