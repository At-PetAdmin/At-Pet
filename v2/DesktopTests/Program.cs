using AtPet.Desktop;
using AtPet.Gateway;
using System.Net.Http.Json;
using System.Text.Json;
using System.Net.Http.Headers;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SkiaSharp;

namespace AtPet.DesktopTests;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args) =>
        AppBuilder.Configure<TestApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}

public sealed class TestApp : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
            throw new InvalidOperationException("Desktop lifetime required");
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Dispatcher.UIThread.Post(() => Run(desktop));
        base.OnFrameworkInitializationCompleted();
    }

    static void Check(bool ok, string test)
    {
        if (!ok) throw new InvalidOperationException(test);
        Console.WriteLine("PASS " + test);
    }

    static void CheckRender(Window window, string name)
    {
        using var target = new RenderTargetBitmap(new((int)window.Bounds.Width, (int)window.Bounds.Height));
        target.Render(window);
        var file = Path.Combine(AppContext.BaseDirectory, name + ".png");
        target.Save(file, PngBitmapEncoderOptions.Default);
        if (window is not PetWindow) return;
        using var rendered = SKBitmap.Decode(file);
        Check(rendered.GetPixel(0, 0).Alpha == 0 && rendered.Pixels.Count(p => p.Alpha > 128) > 100,
            name + " rendered with transparency");
    }

    static async void Run(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var temp = Directory.CreateTempSubdirectory("atpet-v2-");
        int result = 1;
        try
        {
            var pet = new PetWindow(temp.FullName, () => new DesktopSettings { Language = "zh_CN", AutoDoNotDisturb = false });
            using var tray = DesktopApp.CreateTray(pet);
            pet.Show();
            await Task.Delay(450);
            Check(pet.IsVisible && pet.Topmost && pet.ActualTransparencyLevel == WindowTransparencyLevel.Transparent,
                $"transparent window ({pet.ActualTransparencyLevel})");
            Check(tray.IsVisible && tray.Menu?.Items.Count == 9, "tray and native menu");
            Check(tray.Icon != null && pet.Icon != null && (!OperatingSystem.IsWindows() || pet.ShowInTaskbar),
                "primary Windows taskbar and notification icons");
            Check(pet.Pet is { Id: "builtin-clawd", Name: "Clawd" } && pet.Current.Name == "idle" &&
                new SettingsStore(temp.FullName).Load().Selected == "builtin-clawd", "fresh install selects Clawd");
            CheckRender(pet, "fresh-install");
            Check(pet.Pet.QuotesFor("poke").Length > 0 && pet.Pet.QuotesFor("done").Length > 0,
                "Clawd includes interaction and completion quotes");
            pet.ToggleSleep();
            Check(pet.Current.Name == "sleep" && pet.Snapshot.Speech == "睡觉", "still pet shows sleep status");
            pet.ToggleSleep();
            pet.Present("permission");
            Check(pet.Snapshot.Speech == "等待授权", "still pet shows pending permission");
            await Task.Delay(150);
            CheckRender(pet, "clawd-permission");
            pet.Present(null);
            Check(pet.Snapshot.Speech == "", "status clears on idle");
            pet.Say("keep this message");
            pet.Present("work");
            Check(pet.Current.Name == "work" && pet.Snapshot.Speech == "keep this message",
                "explicit message takes priority over status");
            pet.Present(null);
            await VerifyRecovery(desktop, pet, tray, temp.FullName);
            Check(pet.Ids.Count == 6, "built-in catalog");
            Check(pet.SelectPet("default") && pet.Pet.Name == "Octocat" &&
                new SettingsStore(temp.FullName).Load().Selected == "default", "legacy Octocat selection persists");
            int frame = pet.Frame;
            await Task.Delay(300);
            Check(frame != pet.Frame, "animation timer");
            foreach (var id in pet.Ids)
            {
                Check(pet.SelectPet(id), id);
                await Task.Delay(120);
                CheckRender(pet, id);
                if (id == "builtin-clawd")
                {
                    Check(pet.Pet.Walk(true).Name == "idle" && pet.Pet.Walk(false).Name == "idle",
                        "still pet falls back to idle");
                    continue;
                }
                Check(pet.Pet.Walk(true).Name == (id == "default" ? "walk" : "walkLeft") &&
                      pet.Pet.Walk(false).Name == (id == "default" ? "walk" : "walkRight"), "walk directions");
            }
            Check(!pet.SelectPet("../invalid") && pet.Pet.Id == "builtin-gemini", "failed switch keeps prior pet");
            // Re-anchor after switching sprite sizes so dragging starts inside the work area at any DPI.
            pet.Recall();
            await Task.Delay(200);
            var before = pet.Position;
            var start = new PixelPoint(before.X + 80, before.Y + 120);
            pet.BeginPress(start);
            pet.DragTo(new PixelPoint(start.X - 48, start.Y - 90));
            int held = pet.Frame;
            await Task.Delay(350);
            Check(pet.Frame == held, "animation stays paused during drag");
            pet.EndPress();
            await Task.Delay(190);
            Check(pet.Position.X == before.X - 48 && pet.Position.Y == before.Y - 90 &&
                pet.Current.Name == "idle", $"drag without triggering poke ({before} -> {pet.Position}, {pet.Current.Name})");
            pet.Settings.Gravity = true;
            await Task.Delay(700);
            Check(pet.Position.Y > before.Y - 90, "gravity after drag");
            pet.Settings.Gravity = false;
            pet.Recall();
            pet.ToggleSleep();
            Check(pet.Current.Name == "sleep", "sleep");
            pet.BeginPress(start);
            pet.EndPress();
            Check(pet.Current.Name == "interact", "wake and interact");
            Check(PetWindow.Clamp(new(-1920, -100, 1920, 1080), new(50, -200), 200, 240) == new PixelPoint(-200, -100),
                "secondary screen bounds");
            var grab = new Vector(80, 120);
            var pointer = new PixelPoint(-850, 450);
            var scaled = PetWindow.DragOrigin(pointer, grab, 1.5);
            Check(scaled == new PixelPoint(-970, 270) &&
                  PetWindow.DragOrigin(pointer, grab, 1) == new PixelPoint(-930, 330),
                "grab point survives 100% to 150% DPI and back");
            Check(PetWindow.Clamp(new(-1920, -100, 1920, 1080),
                PetWindow.DragOrigin(new(-12, 940), grab, 1.5), 300, 360) == new PixelPoint(-300, 620),
                "clamp scaled drag at secondary monitor edge");
            pet.ShowPreferences();
            await Task.Delay(350);
            var settings = desktop.Windows.OfType<Preferences>().Single();
            Check(settings.Width >= 760 && settings.Height >= 580 && settings.ActiveTabIndex == 0,
                "unified 6-tab settings window opens on library tab");
            // Selecting in library previews without force-switching active desktop pet until applied.
            settings.SelectLibraryPet("default");
            Check(settings.PreviewedPetId == "default" && pet.Pet.Id == "builtin-gemini",
                "library selection previews before applying");
            settings.ClickApplyActivePet();
            Check(pet.Pet.Id == "default", "set as current pet switches active pet");
            settings.SelectPreviewAnimation("sleep");
            settings.PreviewSizeSlider.Value = 125;
            settings.PreviewFpsSlider.Value = 1;
            Check(settings.PreviewSizeBox.Text == "125%" && settings.PreviewFpsBox.Text == "1 帧/秒",
                "preview slider syncs formatted numeric pills");
            settings.TogglePetDetails();
            Check(settings.IsPetDetailsExpanded && settings.PetDetailsText.Contains("单帧尺寸"),
                "collapsible pet details section");
            int slowFrame = pet.Frame;
            await Task.Delay(1300);
            Check(pet.Frame != slowFrame, "one FPS playback");
            var fast = DesktopSettings.Key("default", "interact");
            pet.Settings.AnimationFps[fast] = 30;
            // Deliberately stall this dispatcher tick; an old interval would skip 7 frames.
            Thread.Sleep(260);
            pet.Preview("interact");
            Check(pet.Current.Name == "interact" && pet.Frame == 0,
                "new 30 FPS clip starts at zero after a long 1 FPS interval");
            pet.Settings.AnimationFps.Remove(fast);
            settings.SelectPreviewAnimation("sleep");
            settings.PreviewFpsSlider.Value = 7;
            await Task.Delay(200);
            Check(pet.Pet.Id == "default" && pet.Current.Name == "sleep", "live preferences preview");
            CheckRender(settings, "preferences");

            // Verify all 6 tabs and dark/English material rendering.
            for (int tab = 0; tab < 6; tab++)
            {
                settings.SelectTab(tab);
                await Task.Delay(60);
                Check(settings.ActiveTabIndex == tab, $"switch to settings tab {tab}");
                if (tab is 2 or 4 or 5) CheckRender(settings, $"preferences-tab-{tab}");
            }
            settings.SelectTab(0);
            Check(settings.PreviewedPetId == "default" && settings.PreviewFpsSlider.Value == 7,
                "tab changes preserve library selection and animation speed");
            settings.Width = settings.MinWidth;
            settings.Height = settings.MinHeight;
            await Task.Delay(150);
            CheckRender(settings, "preferences-compact");
            var canvas = settings.GetVisualDescendants().OfType<PetPreviewCanvas>().Single();
            Check(canvas.Bounds.Height >= 159 && settings.PreviewSizeSlider.Bounds.Height > 0 &&
                settings.PreviewSizeSlider.TranslatePoint(new Point(0, settings.PreviewSizeSlider.Bounds.Height), settings)
                    is { } bottom && bottom.Y < settings.Bounds.Height - 45,
                "compact library keeps preview and both sliders in view");
            Check(UpdatesTab.CompareVersions("v1.4.0", "v1.4.0-beta-rc3") > 0 &&
                  UpdatesTab.CompareVersions("2.0.0-beta1", "1.4.0") > 0, "updates version comparison");
            var installers = new Dictionary<string, string>
            {
                ["At-Pet-windows-amd64-Setup.exe"] = "x64",
                ["At-Pet-windows-arm64-Setup.exe"] = "arm"
            };
            Check(UpdatesTab.FindInstaller(installers, "amd64") == "x64" &&
                  UpdatesTab.FindInstaller(installers, "arm64") == "arm" &&
                  UpdatesTab.FindInstaller([], "arm64") == null, "download the selected Windows installer only");
            pet.Settings.Theme = "dark";
            pet.Settings.Material = "mica";
            pet.Settings.Language = "en";
            settings.SelectTab(0);
            settings.SyncFromSettings();
            await Task.Delay(120);
            CheckRender(settings, "preferences-en-dark");
            pet.Settings.Theme = "light";
            pet.Settings.Language = "zh_CN";
            settings.SyncFromSettings();
            await Task.Delay(80);
            CheckRender(settings, "preferences-zh-light");
            settings.Close();

            // Verify manual Do Not Disturb shrinks and restores pet cleanly.
            double normalWidth = pet.Width;
            pet.ToggleManualDoNotDisturb();
            Check(pet.IsDoNotDisturb && pet.Width < normalWidth, "do not disturb shrinks pet to edge");
            pet.ToggleManualDoNotDisturb();
            Check(!pet.IsDoNotDisturb && Math.Abs(pet.Width - normalWidth) < 1, "exit do not disturb restores size");
            var stored = new SettingsStore(temp.FullName).Load(() => throw new Exception("reimported settings"));
            Check(stored.Size("default") == 125 && stored.Size("builtin-gemini") == 100 &&
                stored.Fps("default", pet.Pet.Clips["sleep"]) == 7 &&
                stored.Fps("default", pet.Pet.Clips["idle"]) == 8, "per-pet size and per-clip FPS");
            Check(pet.Current.Name == "idle", "preview ends on close");
            var resting = pet.Position;
            for (int i = 0; i < 48 && pet.Position == resting; i++) await Task.Delay(200);
            Check(pet.Current.Name == "walk" && pet.Position.X != resting.X, "native roaming");
            await VerifyGateway(desktop, pet, temp.FullName);
            pet.Close();
            result = 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); }
        finally
        {
            temp.Delete(true);
            desktop.Shutdown(result);
        }
    }

    static async Task VerifyRecovery(IClassicDesktopStyleApplicationLifetime desktop, PetWindow pet, TrayIcon tray, string data)
    {
        var path = Path.Combine(data, "v2", "desktop.json");
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            pet.Settings.GravityScale = 1.4;
            pet.Save();
            pet.Settings.GravityScale = 1.7;
            pet.Save();
            await Task.Delay(150);
        }
        await Task.Delay(600);
        Check(new SettingsStore(data).Load().GravityScale == 1.7, "latest settings survive transient file sharing conflict");
        pet.Settings.GravityScale = 1;
        var previous = Environment.GetEnvironmentVariable("AT_PET_PORT");
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        try
        {
            Environment.SetEnvironmentVariable("AT_PET_PORT", port.ToString());
            using var host = new BridgeHost(pet, tray, Path.Combine(data, "recovery"));
            Check(!host.Connected && pet.OpenAgents != null, "busy API port keeps recovery available");
            pet.ShowAgents();
            var dialog = desktop.Windows.OfType<ApiRecovery>().Single();
            await Task.Delay(200);
            CheckRender(dialog, "api-recovery");
            Check(!dialog.Port.IsEnabled && dialog.Port.Text == port.ToString(), "environment port has priority");
            listener.Stop();
            dialog.Retry();
            Check(host.Connected && !dialog.IsVisible && tray.ToolTipText == "At-Pet", "retry restores API without restarting");
        }
        finally { Environment.SetEnvironmentVariable("AT_PET_PORT", previous); }

        var originalPort = pet.Settings.ApiPort;
        try
        {
            Environment.SetEnvironmentVariable("AT_PET_PORT", null);
            listener.Start();
            pet.Settings.ApiPort = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            using var host = new BridgeHost(pet, tray, Path.Combine(data, "recovery"));
            pet.ShowTasks();
            var dialog = desktop.Windows.OfType<ApiRecovery>().Single();
            await Task.Delay(200);
            CheckRender(dialog, "api-port");
            dialog.Port.Text = "80";
            dialog.Retry();
            Check(!host.Connected && dialog.IsVisible, "invalid replacement port rejected");
            using var alternate = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            alternate.Start();
            int replacement = ((System.Net.IPEndPoint)alternate.LocalEndpoint).Port;
            alternate.Stop();
            dialog.Port.Text = replacement.ToString();
            dialog.Retry();
            using var http = new HttpClient();
            using var response = await http.GetAsync($"http://127.0.0.1:{replacement}/health");
            Check(response.IsSuccessStatusCode && new SettingsStore(data).Load().ApiPort == replacement,
                "replacement port serves health and persists");
        }
        finally
        {
            pet.Settings.ApiPort = originalPort;
            pet.Save();
            Environment.SetEnvironmentVariable("AT_PET_PORT", previous);
        }
    }

    static void VerifySharedChat(IClassicDesktopStyleApplicationLifetime desktop, PetWindow main, PetWindow companion)
    {
        var store = new ChatProviderStore(main.DataDirectory);
        var provider = new ChatProvider("model-a", "http://127.0.0.1:11434/v1", "");
        Check(store.Save(provider), "save isolated chat provider");
        main.ShowChat();
        companion.ShowChat();
        var chats = desktop.Windows.OfType<PetChatWindow>().ToArray();
        Check(chats.Length == 2, "main and bound pet have separate chats");

        Check(store.Save(provider with { Model = "model-b" }), "change shared model");
        main.ReloadOpenChats();
        Check(chats.All(chat => chat.GetVisualDescendants().OfType<TextBlock>()
            .Any(label => label.Text?.EndsWith("model-b", StringComparison.Ordinal) == true)),
            "both chats use the new model");
        Check(store.Save(ChatProvider.Empty), "clear shared provider");
        main.ReloadOpenChats();
        Check(chats.All(chat => !chat.IsVisible), "clearing the provider closes both chats");
    }

    static async Task VerifyGateway(IClassicDesktopStyleApplicationLifetime desktop, PetWindow pet, string data)
    {
        var options = new ApiOptions(0);
        options.Bindings["kimicode"] = "builtin-deepseek";
        var dir = Path.Combine(data, "api-security");
        var api = await LocalApi.Start(options, dir);
        using var bridge = new DesktopBridge(pet, api, options);
        using var http = new HttpClient { BaseAddress = api.Address, Timeout = TimeSpan.FromSeconds(5) };
        using var store = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(dir, "clients.json")));
        var admin = store.RootElement.GetProperty("clients").EnumerateArray()
            .Single(x => x.GetProperty("id").GetString() == "admin");
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            admin.GetProperty("token").GetString());

        async Task Until(Func<bool> condition, string label)
        {
            for (int i = 0; i < 60 && !condition(); i++) await Task.Delay(50);
            Check(condition(), label);
        }
        async Task<JsonElement> Post(string url, object body)
        {
            using var response = await http.PostAsJsonAsync(url, body);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<JsonElement>();
        }
        await Post("agent/event", new { sessionId = "desk", agentApp = "codex", @event = "tool_start" });
        await Until(() => pet.Current.Name == "tool", "HTTP event reaches native animation");
        pet.ShowAgents();
        await Task.Delay(350);
        var agents = desktop.Windows.OfType<Preferences>().Single();
        Check(agents.ActiveTabIndex == 1, "ShowAgents opens unified settings on Agent Monitoring tab");
        Check(agents.GetAgentBoundPetId("kimicode") == "builtin-deepseek", "existing agent binding displayed");
        CheckRender(agents, "agents");
        await Post("event", new { sessionId = "child", parentSessionId = "desk", agentApp = "codex", @event = "work" });
        agents.SubagentPetsCheck.IsChecked = true;
        await Until(() => desktop.Windows.OfType<PetWindow>().Any(w => w != pet && w.Current.Name == "work"),
            "enabling subagent pets applies to an active session");
        agents.SubagentPetsCheck.IsChecked = false;
        await Until(() => desktop.Windows.OfType<PetWindow>().Count() == 1, "disabling subagent pets removes its window");
        await Post("event", new { sessionId = "child", agentApp = "codex", @event = "session_end" });
        agents.Close();
        await Post("event", new { sessionId = "bound", agentApp = "kimi", @event = "work" });
        await Until(() => desktop.Windows.OfType<PetWindow>().Any(w => w.Pet.Id == "builtin-deepseek" &&
            w.Current.Name == "work"), "bound pet animation");
        var companion = desktop.Windows.OfType<PetWindow>().Single(w => w != pet);
        VerifySharedChat(desktop, pet, companion);
        companion.ShowAgents();
        await Until(() => desktop.Windows.OfType<Preferences>().Count() == 1 &&
            desktop.Windows.OfType<Preferences>().Single().ActiveTabIndex == 1,
            "bound pet opens main Agent settings");
        desktop.Windows.OfType<Preferences>().Single().Close();
        await Post("event", new { sessionId = "bound", agentApp = "kimi", @event = "session_end" });
        await Until(() => desktop.Windows.OfType<PetWindow>().Count() == 1, "bound pet closes");
        await Post("event", new { sessionId = "desk", agentApp = "codex", @event = "idle" });
        var pending = await Post("permission", new { sessionId = "desk", agentApp = "codex", toolName = "Read",
            description = "Test only", riskLevel = "high" });
        var id = pending.GetProperty("requestId").GetString();
        var question = await Post("agent/question", new { agentApp = "kimi", question = "Test only", choices = new[] { "A", "B" } });
        var qid = question.GetProperty("requestId").GetString();
        RequestWindow? Dialog() => desktop.Windows.OfType<RequestWindow>().SingleOrDefault();
        await Until(() => Dialog()?.RequestId == id && pet.Current.Name == "permission", "permission dialog queued first");
        Check(Dialog()!.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains("危险") == true),
            "high-risk permission displays warning");
        Dialog()!.Close();
        var closed = await http.GetFromJsonAsync<JsonElement>("agent/permission/" + id);
        Check(closed.GetProperty("status").GetString() == "denied", "close denies permission");
        await Until(() => Dialog()?.RequestId == qid, "next question opens");
        await http.DeleteAsync("question/" + qid);
        await Until(() => Dialog() == null, "sender cancellation dismisses question");
        await Post("summon", new { all = true });
        await Until(() => desktop.Windows.OfType<PetWindow>().Count() == 6, "summon all pets");
        await Post("summon", new { });
        await Until(() => pet.Pet.Id == "builtin-clawd" && desktop.Windows.OfType<PetWindow>().Count() == 1,
            "summon without an ID uses Clawd");
        await Post("summon", new { petId = "builtin-claude" });
        await Until(() => pet.Pet.Id == "builtin-claude" && desktop.Windows.OfType<PetWindow>().Count() == 1,
            "switch back to one pet");
        await Post("say", new { text = "hello" });
        await Until(() => pet.Snapshot.Speech == "hello", "speech reaches desktop");
        // Verify 5-category built-in quotes speak on terminal event with empty message.
        Check(pet.Pet.QuotesFor("done").Length > 0 && pet.Pet.QuotesFor("idle").Length > 0, "5-category built-in quotes loaded");
        await Post("event", new { sessionId = "quote-done", agentApp = "codex", @event = "done" });
        await Until(() => pet.Pet.QuotesFor("done").Contains(pet.Snapshot.Speech), "done quote spoken on completion");
        // Verify Tasks dashboard tab opens inside unified settings, shows recent results, and closes cleanly.
        pet.ShowTasks();
        await Until(() => desktop.Windows.OfType<Preferences>().Count() == 1 &&
            desktop.Windows.OfType<Preferences>().Single().ActiveTabIndex == 3, "tasks tab opens");
        var tasksWin = desktop.Windows.OfType<Preferences>().Single();
        Check(tasksWin.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains("OpenAI Codex") == true),
            "tasks tab displays recent result");
        CheckRender(tasksWin, "tasks");
        tasksWin.Close();
        // Verify Hide / Show toggle does not close the pet window.
        pet.ToggleVisibility?.Invoke();
        await Until(() => !pet.IsVisible, "hide pets");
        pet.ToggleVisibility?.Invoke();
        await Until(() => pet.IsVisible, "show pets");
        // Verify live language change reloads quotes and updates menu/tray labels.
        pet.Settings.Language = "en";
        pet.NotifyLanguageChanged();
        Check(!pet.Chinese && pet.Pet.QuotesFor("done").Length > 0, "live language switch");
    }
}
