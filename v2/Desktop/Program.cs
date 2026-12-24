using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("DesktopTests")]

namespace AtPet.Desktop;

internal static class Program
{
    internal static void LogError(string source, Exception? error)
    {
        if (error == null) return;
        try
        {
            string dir = Path.Combine(SettingsStore.DefaultDirectory, "v2", "logs");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, $"crash-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..8]}.log");
            File.WriteAllText(file, $"[{DateTimeOffset.UtcNow:O}] {source}\n{error}\n");
            foreach (var old in Directory.EnumerateFiles(dir, "crash-*.log")
                .OrderByDescending(f => f).Skip(10))
            {
                try { File.Delete(old); } catch { }
            }
        }
        catch { }
    }

    [STAThread]
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            LogError("AppDomain", e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString()));
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            LogError("TaskScheduler", e.Exception);
            e.SetObserved();
        };
        try
        {
            return AppBuilder.Configure<DesktopApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            LogError("Main", ex);
            throw;
        }
    }
}

public sealed class DesktopApp : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Dispatcher.UIThread.UnhandledException += (_, e) =>
                Program.LogError("UIThread", e.Exception);
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var window = new PetWindow(SettingsStore.DefaultDirectory);
            window.RequestQuit = () => desktop.Shutdown();
            window.Closed += (_, _) => desktop.Shutdown();
            desktop.MainWindow = window;
            var tray = CreateTray(window);
            var bridge = DesktopBridge.Start(window);
            if (bridge == null)
                tray.ToolTipText = window.L("At-Pet · 本地 API 未启动，请检查端口和凭据", "At-Pet · API unavailable, check port and credentials");
            desktop.Exit += (_, _) =>
            {
                bridge?.Dispose();
                tray.Dispose();
            };
        }
        base.OnFrameworkInitializationCompleted();
    }

    internal static TrayIcon CreateTray(PetWindow window)
    {
        var menu = new NativeMenu();
        NativeMenuItem Make(Action action)
        {
            var item = new NativeMenuItem();
            item.Click += (_, _) => action();
            menu.Items.Add(item);
            return item;
        }
        var prefs = Make(window.ShowPreferences);
        var tasks = Make(window.ShowTasks);
        var agents = Make(window.ShowAgents);
        var toggleVisible = Make(() =>
        {
            if (window.ToggleVisibility != null) window.ToggleVisibility();
            else if (window.IsVisible) window.Hide();
            else window.Show();
        });
        var summonAll = Make(() => window.SummonAllPets?.Invoke());
        var recall = Make(window.Recall);
        var sleep = Make(window.ToggleSleep);
        menu.Items.Add(new NativeMenuItemSeparator());
        var quit = Make(() =>
        {
            if (window.RequestQuit != null) window.RequestQuit();
            else window.Close();
        });
        void RefreshLabels()
        {
            prefs.Header = window.L("设置与桌宠库…", "Settings & Library…");
            tasks.Header = window.L("任务面板", "Tasks");
            agents.Header = window.L("Agent 事件接入", "Agent Monitoring");
            toggleVisible.Header = window.L("显示 / 隐藏桌宠", "Show / Hide pets");
            summonAll.Header = window.L("召唤全部桌宠", "Summon all pets");
            recall.Header = window.L("移回主屏幕", "Return to primary display");
            sleep.Header = window.L("休息 / 叫醒", "Sleep / Wake");
            quit.Header = window.L("退出", "Quit");
        }
        RefreshLabels();
        window.LanguageChanged += RefreshLabels;
        window.Closed += (_, _) => window.LanguageChanged -= RefreshLabels;
        var icon = new TrayIcon
        {
            Icon = new WindowIcon(Path.Combine(AppContext.BaseDirectory, "assets", "logo.png")),
            ToolTipText = "At-Pet", Menu = menu, IsVisible = true
        };
        icon.Clicked += (_, _) =>
        {
            if (!window.IsVisible)
            {
                if (window.ToggleVisibility != null) window.ToggleVisibility();
                else window.Show();
            }
            window.ShowPreferences();
        };
        return icon;
    }
}
