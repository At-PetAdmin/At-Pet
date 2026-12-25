using AtPet.Companion;
using AtPet.Core;
using AtPet.WinUI.Interop;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace AtPet.WinUI;

/// <summary>Replaces the entry point that XAML generates, because a second At-Pet must end before it shows anything.</summary>
internal static class Program
{
    [STAThread]
    static void Main()
    {
        var paths = AppPaths.Resolve(Path.Combine(AppContext.BaseDirectory, "Assets", "pets"));
        var log = new CrashLog(paths.LogsDirectory, TimeProvider.System);
        var crashes = new CrashReporter(paths, log);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => crashes.Report("Process", (Exception)e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            log.Write("Task", e.Exception);
            e.SetObserved();
        };

        using var instance = SingleInstance.TryStart(paths.DataDirectory);
        if (instance == null) return;
        // Setup and Uninstall need to wait for the tray process, even when no window is open.
        using var installerGuard = new Mutex(false, @"Local\Ni-ShuWu.At-Pet.Running");
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(parameters =>
        {
            var ui = new DispatcherUiThread(DispatcherQueue.GetForCurrentThread(), crashes);
            SynchronizationContext.SetSynchronizationContext(ui);
            ui.Run(() => new App(paths, log, crashes, instance));
        });
    }
}
