using AtPet.Companion;
using AtPet.Core;
using AtPet.WinUI.Interop;
using Microsoft.UI.Xaml;

namespace AtPet.WinUI;

public sealed partial class App : Application
{
    readonly AppPaths paths;
    readonly CrashLog log;
    readonly CrashReporter crashes;
    readonly SingleInstance instance;

    internal App(AppPaths paths, CrashLog log, CrashReporter crashes, SingleInstance instance)
    {
        (this.paths, this.log, this.crashes, this.instance) = (paths, log, crashes, instance);
        UnhandledException += (_, e) => crashes.Report("UI", e.Exception);
        InitializeComponent();
        // Pets come and go. Closing the last window does not mean that the user wants to quit.
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        var client = new Client(paths, log, instance.Leave, Exit);
        var ui = DispatcherUiThread.Current;
        instance.Listen(() => ui.Post(() => client.Open(ShellPage.Pets)));
        await client.StartAsync();
        crashes.Started();
    }
}
