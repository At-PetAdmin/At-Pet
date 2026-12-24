using System.Diagnostics;
using System.Text.Json;
using AtPet.Gateway;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace AtPet.Desktop;

internal sealed class PetWindow : Window
{
    readonly Sprite sprite = new();
    readonly TextBlock speech = new()
    {
        FontSize = 13, Foreground = Brushes.Black, TextWrapping = TextWrapping.Wrap,
        TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 2, TextAlignment = TextAlignment.Center
    };
    readonly Border bubble;
    readonly PetLibrary library;
    readonly SettingsStore store;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    readonly Stopwatch clock = new();
    Bitmap sheet = null!;
    Motion motion;
    double last, nextMove, walkUntil, reactionUntil, speechUntil, nextIdleQuote;
    bool sleeping, dragging, menuOpen;
    PixelPoint? press;
    Vector grabOffset;
    PixelRect motionArea;
    double motionDpi = 1;
    readonly bool isCompanion;
    readonly Dictionary<string, string> lastQuotes = [];
    string? preview;
    string? agentAnimation;
    internal PetState Snapshot => new(Pet.Id, Pet.Name, Current.Name, bubble.IsVisible ? speech.Text ?? "" : "");
    internal string DataDirectory { get; }
    internal PetLibrary Library => library;
    Preferences? preferences;

    internal DesktopSettings Settings { get; }
    internal Pet Pet { get; private set; } = null!;
    internal Clip Current { get; private set; } = null!;
    internal int Frame => motion.Frame;
    internal void DrawPreview(Sprite target) =>
        target.ShowFrame(sheet, Pet, Current.Frames[motion.Frame], false);
    internal bool Chinese => Settings.Language == "zh_CN";
    internal string L(string zh, string en) => Chinese ? zh : en;
    internal IReadOnlyList<string> Ids => library.Ids().ToList();
    internal event Action? Updated;
    internal event Action? LanguageChanged;
    internal Action? OpenAgents { get; set; }
    internal Action? OpenTasks { get; set; }
    internal Action? SummonAllPets { get; set; }
    internal Action? ToggleVisibility { get; set; }
    internal Action? RequestQuit { get; set; }

    public PetWindow(string data, Func<DesktopSettings>? defaults = null, string? initialPet = null,
        PetWindow? primary = null)
    {
        DataDirectory = data;
        isCompanion = primary != null;
        if (Motion.Abi() != 1) throw new InvalidOperationException("Unsupported atpet_core ABI");
        library = new(Path.Combine(AppContext.BaseDirectory, "assets", "default"), data);
        store = new(data);
        Settings = store.Load(defaults);

        Title = "At-Pet";
        WindowDecorations = WindowDecorations.None;
        ShowInTaskbar = OperatingSystem.IsWindows() && !isCompanion;
        if (!isCompanion) Icon = DesktopApp.LoadIcon();
        ShowActivated = false;
        CanResize = false;
        Topmost = true;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        bubble = new Border
        {
            Child = speech, Background = Brushes.White, CornerRadius = new(14),
            Padding = new Thickness(10, 5), Margin = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
            BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1), IsVisible = false
        };
        var layout = new Grid { RowDefinitions = new("56,*") };
        Grid.SetRow(sprite, 1);
        layout.Children.Add(bubble);
        layout.Children.Add(sprite);
        Content = layout;
        if (!SelectPet(initialPet ?? Settings.Selected, false)) SelectPet("default", false);
        BuildMenu(primary);
        PointerPressed += Pressed;
        PointerMoved += Moved;
        PointerReleased += Released;
        PointerCaptureLost += (_, _) =>
        {
            if (press != null) EndPress(cancelled: true);
        };
        Opened += (_, _) =>
        {
            Recall();
            if (store.LastSaveError != null && !isCompanion)
                Say(L("设置目录不可写，本次以只读模式运行", "Settings directory is not writable; running in memory"));
            clock.Start();
            nextIdleQuote = Now + Random.Shared.Next(120, 301);
            timer.Start();
        };
        timer.Tick += (_, _) => Tick();
        retrySave.Tick += (_, _) =>
        {
            retrySave.Stop();
            TrySave(retriesLeft);
        };
        Closed += (_, _) =>
        {
            timer.Stop();
            preferences?.Close();
            if (retrySave.IsEnabled)
            {
                retrySave.Stop();
                TrySave(0);
            }
            sheet.Dispose();
        };
    }

    void BuildMenu(PetWindow? primary)
    {
        MenuItem Item(Action run)
        {
            var item = new MenuItem();
            item.Click += (_, _) => run();
            return item;
        }
        MenuItem Named(string title, Action run)
        {
            var item = new MenuItem { Header = title };
            item.Click += (_, _) => run();
            return item;
        }
        var prefs = Item(primary != null ? primary.ShowPreferences : ShowPreferences);
        var tasks = Item(primary != null ? primary.ShowTasks : ShowTasks);
        var pets = new MenuItem();
        var summonAll = Item(() => SummonAllPets?.Invoke());
        var roamItem = Item(() => { Settings.FreeMovement = !Settings.FreeMovement; Save(); });
        var gravityItem = Item(() => { Settings.Gravity = !Settings.Gravity; Save(); });
        var sleep = Item(ToggleSleep);
        var hide = Item(() =>
        {
            if (ToggleVisibility != null) ToggleVisibility();
            else Hide();
        });
        var agents = Item(ShowAgents);
        var quit = Item(() =>
        {
            if (RequestQuit != null) RequestQuit();
            else Close();
        });
        // Companion windows must never persist their temporary selection over the main pet.
        if (primary != null)
        {
            OpenAgents = primary.ShowAgents;
            OpenTasks = primary.ShowTasks;
        }
        var menu = new ContextMenu
        {
            ItemsSource = primary != null
                ? new Control[] { prefs, tasks, sleep, agents }
                : new Control[]
                {
                    prefs, tasks, pets, summonAll, new Separator(),
                    roamItem, gravityItem, sleep, hide, agents, new Separator(), quit
                }
        };
        menu.Opening += (_, _) =>
        {
            menuOpen = true;
            prefs.Header = primary != null ? L("主桌宠设置", "Main pet preferences") : L("桌宠设置", "Preferences");
            tasks.Header = L("任务看板", "Tasks");
            agents.Header = L("Agent 接入", "Agent connections");
            sleep.Header = sleeping ? L("叫醒", "Wake up") : L("休息", "Sleep");
            if (primary == null)
            {
                pets.Header = L("切换桌宠", "Switch pet");
                pets.ItemsSource = Ids.Select(id => Named(DisplayName(id), () => SelectPet(id))).ToList();
                summonAll.Header = L("召唤全部桌宠", "All pets on duty");
                roamItem.Header = (Settings.FreeMovement ? "✓ " : "") + L("自由移动", "Roam freely");
                gravityItem.Header = (Settings.Gravity ? "✓ " : "") + L("开启重力", "Gravity");
                hide.Header = L("隐藏桌宠", "Hide pets");
                quit.Header = L("退出", "Quit");
            }
        };
        menu.Closed += (_, _) => menuOpen = false;
        ContextMenu = menu;
    }

    internal static string DisplayName(string id) => id switch
    {
        "default" => "Octocat", "builtin-chatgpt" => "ChatGPT", "builtin-claude" => "Claude",
        "builtin-deepseek" => "DeepSeek", "builtin-gemini" => "Gemini", _ => id
    };

    internal void ShowAgents()
    {
        if (OpenAgents != null) OpenAgents();
        else Say(L("本地 API 未启动，请检查端口和凭据", "Check API port and credentials"));
    }

    internal void ShowTasks()
    {
        if (OpenTasks != null) OpenTasks();
        else Say(L("本地 API 未启动，请检查端口和凭据", "Check API port and credentials"));
    }

    internal void ReloadCurrentPet()
    {
        if (!SelectPet(Pet.Id, save: false)) SelectPet("default", save: !isCompanion);
    }

    internal void NotifyLanguageChanged()
    {
        lastQuotes.Clear();
        ReloadCurrentPet();
        LanguageChanged?.Invoke();
    }

    internal void ShowPreferences()
    {
        if (preferences == null)
        {
            preferences = new Preferences(this);
            preferences.Closed += (_, _) =>
            {
                preferences = null;
                Preview(null);
            };
            preferences.Show();
        }
        preferences.Activate();
    }

    readonly DispatcherTimer retrySave = new() { Interval = TimeSpan.FromMilliseconds(200) };
    int retriesLeft;

    internal void Save()
    {
        retrySave.Stop();
        TrySave(5);
    }

    void TrySave(int remaining)
    {
        try { store.Save(Settings); }
        catch (IOException ex) when (remaining > 0 && (ex.HResult & 0xffff) is 32 or 33)
        {
            // A reader may briefly block atomic replacement. Retry the latest state on the UI thread.
            retriesLeft = remaining - 1;
            retrySave.Start();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Say(L("设置保存失败，请检查目录权限或文件占用", "Cannot save settings. Check permissions or file locks."));
        }
    }

    internal bool SelectPet(string id, bool save = true)
    {
        Pet next;
        Bitmap bitmap;
        try
        {
            next = library.Load(id, Settings.Language, Sprite.Dimensions);
            bitmap = new Bitmap(next.Sprite);
        }
        catch (Exception ex) when (id != "default" && ex is IOException or UnauthorizedAccessException
            or InvalidDataException or JsonException or ArgumentException or NotSupportedException)
        {
            Say(L("无法载入桌宠", "Could not load pet"));
            return false;
        }
        var previous = sheet;
        sheet = bitmap;
        Pet = next;
        if (!isCompanion) Settings.Selected = id;
        sleeping = false;
        if (previous != null) bubble.IsVisible = false;
        preview = null;
        walkUntil = reactionUntil = 0;
        nextMove = Now + 8;
        motion = new Motion { Direction = -1 };
        Play(Pet.Clips[Pet.Default]);
        last = Now;
        ResizePet();
        previous?.Dispose();
        if (save) Save();
        Updated?.Invoke();
        return true;
    }

    internal void ResizePet()
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        FitToScreen(screen);
        if (IsVisible && screen != null) Place(screen.WorkingArea, Position, screen.Scaling);
    }

    void FitToScreen(Screen? screen)
    {
        double factor = Settings.Size(Pet.Id) / 100d;
        double width = Math.Clamp(Pet.Width * Pet.Scale, 80, 480);
        double height = Math.Clamp(Pet.Height * Pet.Scale, 80, 480);
        if (screen != null)
        {
            factor = Math.Min(factor, screen.WorkingArea.Width / screen.Scaling / width);
            factor = Math.Min(factor, Math.Max(1, screen.WorkingArea.Height / screen.Scaling - 56) / height);
        }
        sprite.Width = width * factor;
        Width = Math.Max(120, sprite.Width);
        Height = 56 + height * factor;
    }

    internal void Recall()
    {
        var screen = Screens.Primary ?? Screens.ScreenFromWindow(this);
        if (screen == null) return;
        FitToScreen(screen);
        var area = screen.WorkingArea;
        Place(area, new PixelPoint(area.Right - (int)(Width * screen.Scaling) - 48,
            area.Bottom - (int)(Height * screen.Scaling) - 24), screen.Scaling);
    }

    internal static PixelPoint Clamp(PixelRect area, PixelPoint p, int width, int height) =>
        new(Math.Clamp(p.X, area.X, Math.Max(area.X, area.Right - width)),
            Math.Clamp(p.Y, area.Y, Math.Max(area.Y, area.Bottom - height)));

    void Place(PixelRect area, PixelPoint p, double dpi)
    {
        var target = Clamp(area, p, (int)Math.Ceiling(Width * dpi), (int)Math.Ceiling(Height * dpi));
        if (Position != target) Position = target;
        motionArea = area;
        motionDpi = dpi;
        motion.X = target.X - area.X;
        motion.Y = target.Y - area.Y;
        motion.VelocityY = 0;
    }

    // Keep the grab point in logical units even when the window crosses a DPI boundary.
    internal static PixelPoint DragOrigin(PixelPoint pointer, Vector offset, double scale) =>
        new(pointer.X - (int)Math.Round(offset.X * scale), pointer.Y - (int)Math.Round(offset.Y * scale));

    double Now => clock.Elapsed.TotalSeconds;

    void Pressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        BeginPress(this.PointToScreen(e.GetPosition(this)));
        e.Pointer.Capture(this);
    }

    internal void BeginPress(PixelPoint point)
    {
        press = point;
        var offset = point - Position;
        grabOffset = new Vector(offset.X / RenderScaling, offset.Y / RenderScaling);
        dragging = false;
        walkUntil = 0;
    }

    void Moved(object? sender, PointerEventArgs e)
    {
        if (press != null) DragTo(this.PointToScreen(e.GetPosition(this)));
    }

    internal void DragTo(PixelPoint point)
    {
        if (press is not { } start) return;
        var delta = point - start;
        if (!dragging && Math.Abs(delta.X) + Math.Abs(delta.Y) < 5 * RenderScaling) return;
        dragging = true;
        var screen = Screens.ScreenFromPoint(point) ?? Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen == null) return;
        if (screen.WorkingArea != motionArea) FitToScreen(screen);
        Place(screen.WorkingArea, DragOrigin(point, grabOffset, screen.Scaling), screen.Scaling);
    }

    void Released(object? sender, PointerReleasedEventArgs e)
    {
        if (press == null || e.InitialPressMouseButton != MouseButton.Left) return;
        EndPress();
        e.Pointer.Capture(null);
    }

    internal void EndPress(bool cancelled = false)
    {
        press = null;
        last = Now;
        nextMove = last + 8;
        if (dragging) ResizePet();
        else if (!cancelled) Poke();
    }

    internal void Poke()
    {
        sleeping = false;
        preview = null;
        walkUntil = 0;
        reactionUntil = Now + 1.6;
        SayQuote("poke", L("我在呢！", "I'm here!"));
        Tick();
    }

    internal bool SayQuote(string category, string? fallback = null)
    {
        string key = PetLibrary.CanonicalQuoteCategory(category) ?? category;
        lastQuotes.TryGetValue(key, out var previous);
        var line = Pet.PickQuote(key, previous) ?? fallback;
        if (string.IsNullOrWhiteSpace(line)) return false;
        lastQuotes[key] = line;
        Say(line);
        return true;
    }

    internal void Say(string message)
    {
        speech.Text = message.Length > 180 ? message[..180] : message;
        bubble.IsVisible = true;
        speechUntil = Now + 5;
    }

    internal void Present(string? animation)
    {
        if (animation == agentAnimation) return;
        agentAnimation = animation;
        walkUntil = 0;
        nextMove = Now + 8;
        Tick();
    }

    internal void ArrangePet(int index)
    {
        var screen = Screens.Primary;
        if (screen == null) return;
        var area = screen.WorkingArea;
        int step = (int)(200 * screen.Scaling);
        int columns = Math.Max(1, area.Width / step);
        Place(area, new PixelPoint(area.X + index % columns * step,
            area.Bottom - (int)(Height * screen.Scaling) - index / columns * step), screen.Scaling);
    }

    internal void ToggleSleep()
    {
        sleeping = !sleeping;
        Preview(null);
    }

    internal void Preview(string? name)
    {
        preview = name;
        if (name != null) sleeping = false;
        walkUntil = reactionUntil = 0;
        nextMove = Now + 8;
        Tick();
    }

    void Play(Clip clip)
    {
        Current = clip;
        motion.Frame = 0;
        motion.Phase = 0;
        sprite.ShowFrame(sheet, Pet, clip.Frames[0], false);
    }

    void Tick()
    {
        double now = Now;
        double elapsed = now - last;
        last = now;
        if (now >= speechUntil) bubble.IsVisible = false;
        if (press != null || menuOpen) return;
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen == null) return;
        var area = screen.WorkingArea;
        var dpi = screen.Scaling;
        if (area != motionArea || Math.Abs(dpi - motionDpi) > 0.001)
        {
            FitToScreen(screen);
            Place(area, Position, dpi);
        }
        bool roam = Settings.FreeMovement && !sleeping && agentAnimation == null && preferences == null &&
                    now >= reactionUntil && motion.VelocityY == 0;
        if (roam && now >= nextMove)
        {
            walkUntil = now + Random.Shared.Next(3, 7);
            nextMove = walkUntil + Random.Shared.Next(9, 21);
        }
        if (!sleeping && agentAnimation == null && preview == null && IsVisible && !bubble.IsVisible &&
            nextIdleQuote > 0 && now >= nextIdleQuote)
        {
            SayQuote("idle");
            nextIdleQuote = now + Random.Shared.Next(120, 301);
        }
        bool left = motion.Direction < 0;
        var walk = roam && now < walkUntil ? Pet.Walk(left) : null;
        bool walking = walk != null && walk.Name.StartsWith("walk", StringComparison.Ordinal);
        string action = preview ??
            (sleeping ? (agentAnimation == "permission" ? "permission" : "sleep")
                : agentAnimation ?? (now < reactionUntil ? "interact" : Pet.Default));
        var clip = walking ? walk! : Pet.Clips.GetValueOrDefault(action, Pet.Clips[Pet.Default]);
        if (clip != Current)
        {
            Play(clip);
            // The elapsed interval belongs to the outgoing animation.
            elapsed = 0;
        }
        int fps = Settings.Fps(Pet.Id, clip);
        double maxX = Math.Max(0, area.Width - Math.Ceiling(Width * dpi));
        double maxY = Math.Max(0, area.Height - Math.Ceiling(Height * dpi));
        double gravity = Settings.Gravity ? 1150 * dpi * Settings.GravityScale : 0;
        motion.Advance(elapsed, maxX, maxY, walking ? 56 * dpi : 0, gravity, clip.Frames.Length, fps);
        var target = new PixelPoint(area.X + (int)Math.Round(motion.X), area.Y + (int)Math.Round(motion.Y));
        if (Position != target) Position = target;
        sprite.ShowFrame(sheet, Pet, clip.Frames[motion.Frame], walking && left && clip.Name == "walk");
        preferences?.UpdatePreview();
        // ap_step caps elapsed time at 250 ms, even for 1–3 FPS animations.
        var interval = TimeSpan.FromMilliseconds(walking || motion.VelocityY > 0 ? 16 : 1000d / Math.Max(fps, 8));
        if (timer.Interval != interval) timer.Interval = interval;
    }
}
