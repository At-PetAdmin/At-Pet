using System.Diagnostics;
using AtPet.Companion;
using AtPet.Companion.Stage;
using AtPet.Core;
using AtPet.Gateway;
using AtPet.WinUI.Interop;
using AtPet.WinUI.Overlay;
using AtPet.WinUI.Prompts;
using AtPet.WinUI.Shell;
using AtPet.WinUI.Tray;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Windows.Win32;

namespace AtPet.WinUI;

/// <summary>Everything on screen: the pets, the tray icon, one prompt at a time and the settings window.</summary>
internal sealed class Client : IShell
{
    static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(125);
    /// <summary>Quitting must not take longer, whatever the disk or an Agent does.</summary>
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);

    readonly CompanionHost host;
    const string InstallerMutex = @"Local\Ni-ShuWu.At-Pet.Running";
    Mutex installerGuard = new(false, InstallerMutex);
    readonly CrashLog log;
    readonly Action leaving, exit;
    readonly DispatcherUiThread ui = DispatcherUiThread.Current;
    readonly DispatcherQueueTimer clock;
    readonly MusicBounce music = new();
    readonly PetMenu menu;
    readonly TrayIcon tray;
    readonly Dictionary<StagePet, PetWindow> pets = [];
    PromptWindow? prompt;
    ShellWindow? shell;
    Task? stopping;

    /// <param name="leaving">Called as soon as At-Pet begins to quit.</param>
    /// <param name="exit">Ends the message loop.</param>
    public Client(AppPaths paths, CrashLog log, Action leaving, Action exit)
    {
        (this.log, this.leaving, this.exit) = (log, leaving, exit);
        host = new(paths, SetupFor(paths), new DisplayMap(), ui);
        music.Failed += error =>
        {
            log.Write("Music bounce", error);
            host.Stage.Main.Actor.Say(host.Texts["Pet_MusicUnavailable"]);
        };
        menu = new(host, this, music);
        tray = new(host, this, menu);

        foreach (var pet in host.Stage.Pets) Enter(pet);
        host.Stage.Entered += Enter;
        host.Stage.Left += Leave;
        host.Stage.Changed += ShowOrHide;
        host.CurrentPromptChanged += ShowPrompt;
        // Any window would do, but this one lives as long as the app.
        WindowHook.Attach(pets[host.Stage.Main], OnMessage);

        clock = DispatcherQueue.GetForCurrentThread().CreateTimer();
        clock.Interval = TickInterval;
        clock.Tick += (_, _) => ui.Run(host.Tick);
    }

    public async Task StartAsync()
    {
        clock.Start();
        await host.StartAsync();
    }

    public void Open(ShellPage page)
    {
        if (stopping != null) return;
        if (shell == null)
        {
            shell = new(host);
            shell.ViewModel.General.Updates.Install += Install;
        }
        shell.Open(page);
    }

    void Install(string path)
    {
        if (stopping != null) throw new InvalidOperationException();
        // Setup checks this mutex on startup. Keep the app running if Windows refuses the launch.
        installerGuard.Dispose();
        try
        {
            using var setup = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })
                ?? throw new InvalidOperationException();
        }
        catch
        {
            installerGuard = new(false, InstallerMutex);
            throw;
        }
        Quit();
    }

    public async void Quit()
    {
        if (stopping != null) return;
        var stopped = StopAsync();
        prompt?.Withdraw();
        shell?.Close();
        menu.Dispose();
        foreach (var window in pets.Values.ToArray()) window.Close();
        try
        {
            await stopped.WaitAsync(Patience);
        }
        catch (Exception error)
        {
            log.Write("Quit", error);
        }
        exit();
    }

    /// <summary>Runs in the background, so that the caller may block until it is done.</summary>
    Task StopAsync()
    {
        leaving();
        clock.Stop();
        music.Dispose();
        host.Stage.Entered -= Enter;
        host.Stage.Left -= Leave;
        host.Stage.Changed -= ShowOrHide;
        host.CurrentPromptChanged -= ShowPrompt;
        tray.Dispose();
        return stopping = Task.Run(() => host.DisposeAsync().AsTask());
    }

    nint? OnMessage(uint message, nuint wParam, nint lParam)
    {
        if (message != PInvoke.WM_ENDSESSION || wParam == 0) return null;
        // The user signs out. Windows may end this process as soon as the message is answered.
        try
        {
            (stopping ?? StopAsync()).Wait(Patience);
        }
        catch (AggregateException error)
        {
            log.Write("End of session", error);
        }
        // Not during the message, because this closes the window that is handling it.
        ui.Post(exit);
        return 0;
    }

    void Enter(StagePet pet)
    {
        var window = new PetWindow(pet, menu, host.Texts, music);
        window.FollowTheme(host.Settings, hasTitleBar: false);
        window.Faulted += error => log.Write("Pet " + pet.Actor.Pet.Id, error);
        window.Undrawable += (definition, error) =>
        {
            log.Write("Sheet of " + definition.Id, error);
            ui.Post(() => host.Stage.ReportUndrawable(pet, definition));
        };
        window.Closed += OnClosed;
        pets.Add(pet, window);
        if (!host.Stage.IsHidden) window.Appear();

        void OnClosed(object sender, WindowEventArgs e)
        {
            window.Closed -= OnClosed;
            pets.Remove(pet);
            // The pet did not leave, so something wants the app to end. Taskkill, for example, closes just one of the windows.
            if (host.Stage.Pets.Contains(pet)) Quit();
        }
    }

    void Leave(StagePet pet)
    {
        if (pets.TryGetValue(pet, out var window)) window.Close();
    }

    void ShowOrHide()
    {
        foreach (var window in pets.Values)
        {
            if (host.Stage.IsHidden) window.Vanish();
            else window.Appear();
        }
    }

    void ShowPrompt()
    {
        // Whoever asked does not wait any more. After an answer, the window has closed by itself.
        prompt?.Withdraw();
        if (host.CurrentPrompt is not { } request) return;
        var window = prompt = new PromptWindow(host, request);
        window.Closed += OnClosed;
        window.Appear();

        void OnClosed(object sender, WindowEventArgs e)
        {
            window.Closed -= OnClosed;
            if (prompt == window) prompt = null;
        }
    }

    static AgentSetup SetupFor(AppPaths paths)
    {
        string bridge = Path.Combine(AppContext.BaseDirectory, "bridge", "atpet-bridge.exe");
        string? home = Environment.GetEnvironmentVariable(AppPaths.HomeVariable);
        // A disposable profile must not lead to changes in the configuration of real Agents.
        return Path.IsPathFullyQualified(home ?? "")
            ? new(Path.Combine(home!, "User"), bridge, Path.Combine(Path.GetDirectoryName(paths.CredentialsDirectory)!, "bridge"))
            : AgentSetup.ForCurrentUser(paths.CredentialsDirectory, bridge);
    }
}
