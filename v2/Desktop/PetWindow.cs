using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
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
    bool sleeping, dragging, menuOpen, isClosed;
    PixelPoint? press;
    Vector grabOffset;
    PixelRect motionArea;
    double motionDpi = 1;
    readonly bool isCompanion;
    readonly PetWindow? primaryWindow;
    readonly Dictionary<string, string> lastQuotes = [];
    string? preview;
    string? agentAnimation;
    bool manualDoNotDisturb, autoDndActive;
    double lastFullscreenPoll;
    int fullscreenConsecutiveTicks;
    internal bool IsDoNotDisturb => manualDoNotDisturb || autoDndActive;
    internal PetState Snapshot => new(Pet.Id, Pet.Name, Current.Name, bubble.IsVisible ? speech.Text ?? "" : "");
    internal string DataDirectory { get; }
    internal PetLibrary Library => library;
    internal LocalApi? ActiveApi { get; set; }
    internal ApiOptions? ActiveApiOptions { get; set; }
    Preferences? preferences;
    PetChatWindow? chatWindow;
    internal Preferences? OpenPreferencesWindow => preferences;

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
        primaryWindow = primary;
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
        ApplySpeechBubbleTheme();
        var layout = new Grid { RowDefinitions = new("56,*") };
        Grid.SetRow(sprite, 1);
        layout.Children.Add(bubble);
        layout.Children.Add(sprite);
        Content = layout;
        SelectOrFallback(initialPet ?? Settings.Selected, false);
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
            isClosed = true;
            timer.Stop();
            chatWindow?.Close();
            preferences?.Close();
            if (retrySave.IsEnabled)
            {
                retrySave.Stop();
                TrySave(0);
            }
            sheet.Dispose();
        };
    }

    internal event Action? ThemeChanged;

    internal void ApplySpeechBubbleTheme()
    {
        bool dark = UiTheme.ResolveDark(Settings.Theme);
        bubble.Background = new SolidColorBrush(dark ? Color.Parse("#1f242e") : Colors.White);
        bubble.BorderBrush = new SolidColorBrush(dark ? Color.Parse("#3b4454") : Color.Parse("#d5dbe3"));
        speech.Foreground = new SolidColorBrush(dark ? Color.Parse("#f0f4fb") : Color.Parse("#17253b"));
        chatWindow?.ApplyTheme();
    }

    internal void ApplyThemeToCompanions()
    {
        ApplySpeechBubbleTheme();
        ThemeChanged?.Invoke();
    }

    event Action<ChatProvider>? ChatSettingsChanged;

    internal void ReloadOpenChats() => ChatSettingsChanged?.Invoke(new ChatProviderStore(DataDirectory).Load());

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
        var agents = Item(primary != null ? primary.ShowAgents : ShowAgents);
        var chat = Item(ShowChat);
        var saySomething = Item(() => new SayInputWindow(this).Show());
        var pokeItem = Item(Poke);
        var animMenu = new MenuItem();
        var pets = new MenuItem();
        var summonAll = Item(() => SummonAllPets?.Invoke());
        var roamItem = Item(() => { Settings.FreeMovement = !Settings.FreeMovement; Save(); });
        var gravityItem = Item(() => { Settings.Gravity = !Settings.Gravity; Save(); });
        var dndItem = Item(ToggleManualDoNotDisturb);
        var sleep = Item(ToggleSleep);
        var hide = Item(() =>
        {
            if (ToggleVisibility != null) ToggleVisibility();
            else Hide();
        });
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
            primary.ThemeChanged += ApplySpeechBubbleTheme;
            Closed += (_, _) => primary.ThemeChanged -= ApplySpeechBubbleTheme;
        }
        var menu = new ContextMenu
        {
            ItemsSource = primary != null
                ? new Control[] { prefs, tasks, agents, new Separator(), chat, saySomething, pokeItem, animMenu, sleep }
                : new Control[]
                {
                    prefs, tasks, agents, new Separator(),
                    chat, saySomething, pokeItem, animMenu, pets, summonAll, new Separator(),
                    roamItem, gravityItem, dndItem, sleep, hide, new Separator(), quit
                }
        };
        menu.Opening += (_, _) =>
        {
            menuOpen = true;
            prefs.Header = primary != null ? L("设置与桌宠库…", "Settings & Library…") : L("设置与桌宠库…", "Settings & Library…");
            tasks.Header = L("任务面板", "Tasks");
            agents.Header = L("Agent 事件接入", "Agent Monitoring");
            chat.Header = L("和桌宠聊天…", "Chat with pet…");
            saySomething.Header = L("让桌宠说句话…", "Say something…");
            pokeItem.Header = L("戳一下（随机台词）", "Poke for a random line");
            animMenu.Header = L("动作", "Animation");
            animMenu.ItemsSource = Pet.Clips.Keys
                .Select(k => Named(LocalizedClipName(k), () => Present(k == "idle" ? null : k)))
                .ToList();
            sleep.Header = sleeping ? L("叫醒", "Wake up") : L("休息", "Sleep");
            if (primary == null)
            {
                pets.Header = L("切换桌宠", "Pet library");
                pets.ItemsSource = Ids.Select(id => Named(DisplayName(id), () => SelectPet(id))).ToList();
                summonAll.Header = L("召唤全部桌宠", "All pets on duty");
                roamItem.Header = (Settings.FreeMovement ? "✓ " : "") + L("自由移动", "Walk freely");
                gravityItem.Header = (Settings.Gravity ? "✓ " : "") + L("开启重力", "Gravity");
                dndItem.Header = (IsDoNotDisturb ? "✓ " : "") + L("免打扰", "Do not disturb");
                hide.Header = L("隐藏桌宠", "Hide pets");
                quit.Header = L("退出", "Quit");
            }
        };
        menu.Closed += (_, _) => menuOpen = false;
        ContextMenu = menu;
    }

    string LocalizedClipName(string name) => Chinese
        ? name switch
        {
            "idle" => "待机", "walk" => "走动", "walkLeft" => "向左走", "walkRight" => "向右走",
            "sleep" => "睡觉", "rest" => "休息", "thinking" => "思考", "work" => "工作中",
            "review" => "复核", "error" => "错误", "done" => "已完成", "cancelled" => "已取消",
            "tool" => "使用工具", "interact" => "互动", "permission" => "等待授权",
            "lookA" => "张望 A", "lookB" => "张望 B", _ => name
        }
        : name switch
        {
            "idle" => "Idle", "walk" => "Walk", "walkLeft" => "Walk left", "walkRight" => "Walk right",
            "sleep" => "Sleep", "rest" => "Rest", "thinking" => "Thinking", "work" => "Working",
            "review" => "Review", "error" => "Error", "done" => "Completed", "cancelled" => "Cancelled",
            "tool" => "Using tools", "interact" => "Interact", "permission" => "Permission",
            "lookA" => "Look A", "lookB" => "Look B", _ => name
        };

    internal static string DisplayName(string id) => id switch
    {
        PetLibrary.ClawdId => "Clawd",
        "default" => "Octocat", "builtin-chatgpt" => "ChatGPT", "builtin-claude" => "Claude",
        "builtin-deepseek" => "DeepSeek", "builtin-gemini" => "Gemini", _ => id
    };

    internal void ShowAgents()
    {
        if (primaryWindow != null)
        {
            primaryWindow.ShowAgents();
            return;
        }
        if (OpenAgents != null) OpenAgents();
        else OpenSettingsAtTab(1);
    }

    internal void ShowTasks()
    {
        if (primaryWindow != null)
        {
            primaryWindow.ShowTasks();
            return;
        }
        if (OpenTasks != null) OpenTasks();
        else OpenSettingsAtTab(3);
    }

    internal void ShowChat()
    {
        var host = primaryWindow ?? this;
        var provider = new ChatProviderStore(DataDirectory).Load();
        if (!provider.IsValid)
        {
            host.OpenChatSettings(Pet.Id);
            return;
        }
        if (chatWindow == null)
        {
            var chat = new PetChatWindow(this, host, provider);
            chatWindow = chat;
            host.ChatSettingsChanged += chat.ReloadConfiguration;
            chat.Closed += (_, _) =>
            {
                host.ChatSettingsChanged -= chat.ReloadConfiguration;
                chatWindow = null;
            };
            chat.Show();
        }
        chatWindow.Activate();
    }

    internal void OpenChatSettings(string petId)
    {
        OpenSettingsAtTab(5);
        preferences?.ShowChatForPet(petId);
    }

    internal void ReloadCurrentPet()
    {
        if (!SelectPet(Pet.Id, save: false)) SelectOrFallback(PetLibrary.DefaultId, save: !isCompanion);
    }

    internal void NotifyLanguageChanged()
    {
        lastQuotes.Clear();
        ReloadCurrentPet();
        chatWindow?.Retranslate();
        LanguageChanged?.Invoke();
    }

    internal void ShowPreferences() => OpenSettingsAtTab(0);

    internal void OpenSettingsAtTab(int tabIndex)
    {
        if (primaryWindow != null)
        {
            primaryWindow.OpenSettingsAtTab(tabIndex);
            return;
        }
        if (preferences == null)
        {
            preferences = new Preferences(this, tabIndex);
            preferences.Closed += (_, _) =>
            {
                preferences = null;
                Preview(null);
            };
            preferences.Show();
        }
        else
        {
            preferences.SelectTab(tabIndex);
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

    internal void SelectOrFallback(string id, bool save = true)
    {
        if (SelectPet(id, save)) return;
        if (id != PetLibrary.DefaultId && SelectPet(PetLibrary.DefaultId, save)) return;
        // Keep the original Octocat ID valid for existing profiles and as a recovery asset.
        SelectPet("default", save);
    }

    internal bool SelectPet(string id, bool save = true)
    {
        Pet next;
        Bitmap bitmap;
        try
        {
            next = library.Load(id, Settings.Language, Sprite.Dimensions);
            using var stream = File.OpenRead(next.Sprite);
            bitmap = new Bitmap(stream);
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
        if (previous != null)
        {
            bubble.IsVisible = false;
            speechUntil = 0;
        }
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
        if (isClosed || PlatformImpl == null) return;
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        FitToScreen(screen);
        if (IsVisible && screen != null) Place(screen.WorkingArea, Position, screen.Scaling);
    }

    void FitToScreen(Screen? screen)
    {
        double factor = Settings.Size(Pet.Id) / 100d;
        if (IsDoNotDisturb) factor *= 0.55;
        var view = Sprite.Viewport(Pet.Id, Pet.Width, Pet.Height);
        double width = Math.Clamp(view.Width * Pet.Scale, 80, 480);
        double height = Math.Clamp(view.Height * Pet.Scale, 80, 480);
        if (screen != null)
        {
            factor = Math.Min(factor, screen.WorkingArea.Width / screen.Scaling / width);
            factor = Math.Min(factor, Math.Max(1, screen.WorkingArea.Height / screen.Scaling - 56) / height);
        }
        sprite.Width = width * factor;
        Width = Math.Max(IsDoNotDisturb ? 88 : 120, sprite.Width);
        Height = 56 + height * factor;
    }

    internal void ToggleManualDoNotDisturb()
    {
        manualDoNotDisturb = !manualDoNotDisturb;
        if (!manualDoNotDisturb) autoDndActive = false;
        ApplyDoNotDisturbGeometry();
    }

    void ApplyDoNotDisturbGeometry()
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        FitToScreen(screen);
        if (screen != null && IsVisible)
        {
            var area = screen.WorkingArea;
            if (IsDoNotDisturb)
            {
                bubble.IsVisible = false;
                Place(area, new PixelPoint(area.Right - (int)Math.Ceiling(Width * screen.Scaling) - 6, Position.Y), screen.Scaling);
            }
            else
            {
                Place(area, Position, screen.Scaling);
            }
        }
    }

    [SupportedOSPlatform("windows")]
    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [SupportedOSPlatform("windows")]
    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr hWnd);
    [SupportedOSPlatform("windows")]
    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr hWnd);
    [SupportedOSPlatform("windows")]
    [DllImport("user32.dll")]
    static extern bool IsZoomed(IntPtr hWnd);
    [SupportedOSPlatform("windows")]
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [SupportedOSPlatform("windows")]
    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr hWnd, out WinRect lpRect);
    [SupportedOSPlatform("windows")]
    [DllImport("user32.dll")]
    static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);
    [SupportedOSPlatform("windows")]
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool GetMonitorInfoW(IntPtr hMonitor, ref MonitorInfo lpmi);
    [SupportedOSPlatform("windows")]
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassNameW(IntPtr hWnd, char[] lpClassName, int nMaxCount);
    [SupportedOSPlatform("windows")]
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [StructLayout(LayoutKind.Sequential)]
    struct WinRect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    struct MonitorInfo
    {
        public int Size;
        public WinRect Monitor;
        public WinRect Work;
        public uint Flags;
    }

    [SupportedOSPlatform("windows")]
    static bool IsForeignFullscreenWindowActive()
    {
        IntPtr hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd) || IsIconic(hwnd) || IsZoomed(hwnd)) return false;
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == (uint)Environment.ProcessId) return false;
        var clsBuf = new char[128];
        int len = GetClassNameW(hwnd, clsBuf, clsBuf.Length);
        if (len > 0)
        {
            string cls = new(clsBuf, 0, len);
            if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or
                "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow" or "MultitaskingViewFrame")
                return false;
        }
        if (!GetWindowRect(hwnd, out var rect)) return false;
        // Standard titled windows (maximized IDEs/browsers) are not fullscreen games/slideshows.
        const int GwlStyle = -16;
        const int WsCaption = 0x00C00000;
        if ((GetWindowLong32(hwnd, GwlStyle) & WsCaption) != 0) return false;
        var mi = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        IntPtr mon = MonitorFromWindow(hwnd, 2);
        if (mon == IntPtr.Zero || !GetMonitorInfoW(mon, ref mi)) return false;
        return rect.Left <= mi.Monitor.Left && rect.Top <= mi.Monitor.Top &&
               rect.Right >= mi.Monitor.Right && rect.Bottom >= mi.Monitor.Bottom;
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
        if (e.ClickCount == 2)
        {
            press = null;
            dragging = false;
            e.Pointer.Capture(null);
            ShowChat();
            e.Handled = true;
            return;
        }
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
        if (isClosed || PlatformImpl == null) return;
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
        if (isClosed || PlatformImpl == null) return;
        double now = Now;
        double elapsed = now - last;
        last = now;
        if (now >= speechUntil && Pet.Id != PetLibrary.ClawdId) bubble.IsVisible = false;
        if (press != null || menuOpen) return;

        if (OperatingSystem.IsWindows() && now > 2.5 && now - lastFullscreenPoll >= 1.0 && preferences == null)
        {
            lastFullscreenPoll = now;
            bool fs = Settings.AutoDoNotDisturb && IsForeignFullscreenWindowActive();
            fullscreenConsecutiveTicks = fs ? Math.Min(2, fullscreenConsecutiveTicks + 1) : 0;
            bool nextAuto = fullscreenConsecutiveTicks >= 2;
            if (nextAuto != autoDndActive)
            {
                autoDndActive = nextAuto;
                if (!manualDoNotDisturb) ApplyDoNotDisturbGeometry();
            }
        }

        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen == null) return;
        var area = screen.WorkingArea;
        var dpi = screen.Scaling;
        if (area != motionArea || Math.Abs(dpi - motionDpi) > 0.001)
        {
            FitToScreen(screen);
            Place(area, Position, dpi);
        }
        string personality = Settings.Personality(Pet.Id);
        bool roam = Settings.FreeMovement && !IsDoNotDisturb && !sleeping && agentAnimation == null &&
                    preferences == null && now >= reactionUntil && motion.VelocityY == 0;
        if (roam && now >= nextMove)
        {
            walkUntil = now + Random.Shared.Next(3, 7);
            (int minWait, int maxWait) = personality switch
            {
                "lively" => (5, 13),
                "quiet" => (15, 31),
                "focused" => (12, 25),
                _ => (9, 21)
            };
            nextMove = walkUntil + Random.Shared.Next(minWait, maxWait);
        }
        if (!sleeping && !IsDoNotDisturb && agentAnimation == null && preview == null && IsVisible &&
            !bubble.IsVisible && nextIdleQuote > 0 && now >= nextIdleQuote)
        {
            int chance = personality switch { "lively" => 100, "quiet" => 25, "focused" => 45, _ => 70 };
            if (Random.Shared.Next(100) < chance)
            {
                string? fallback = personality switch
                {
                    "lively" => L("准备好开启下一段冒险啦！", "Ready for our next adventure!"),
                    "quiet" => L("我在这里陪着你。", "I am here with you."),
                    "focused" => L("一步一个脚印，也要记得休息一下。", "One step at a time. Remember to take a break."),
                    _ => null
                };
                SayQuote("idle", fallback);
            }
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
        // Clawd has a single still. Show the state in the bubble when no message takes priority.
        if (Pet.Id == PetLibrary.ClawdId && now >= speechUntil)
        {
            bubble.IsVisible = clip.Name != Pet.Default && !IsDoNotDisturb;
            if (bubble.IsVisible) speech.Text = LocalizedClipName(clip.Name);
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
