using AtPet.Core.Pets;
using AtPet.Core.Settings;

namespace AtPet.Core.Behavior;

/// <summary>What a client must draw right now.</summary>
/// <param name="Bounds">Window rectangle in physical pixels, speech area included.</param>
/// <param name="SpeechHeight">Physical pixels reserved above the sprite for the speech bubble.</param>
/// <param name="Next">When to call <see cref="PetActor.Tick"/> again.</param>
public readonly record struct PetFrame(PixelRect Bounds, int SpeechHeight, AnimationClip Clip, int ClipFrame,
    bool Mirrored, string? Speech, TimeSpan Next)
{
    public int SheetIndex => Clip.Frames[ClipFrame];
    /// <summary>Compression at the feet. A negative value is the stretch just after a beat.</summary>
    public double Squash { get; init; }
    public bool OnBeat { get; init; }
    public double ScaleX => 1 + (OnBeat ? .42 : .6) * Squash;
    public double ScaleY => 1 - Squash;
}

/// <summary>
/// One pet on the desktop, without a window: position, motion, mood, speech and dragging. Single
/// threaded; time, randomness and monitors are injected so behavior can be tested exactly.
/// Follows settings changes until disposed, so settings must be updated on the same thread.
/// </summary>
public sealed class PetActor : IDisposable
{
    // Device-independent pixels.
    const double SpeechStrip = 56, MinWidth = 120, MinSprite = 80, MaxSprite = 480;
    const double WalkSpeed = 56, DragThreshold = 5;
    const double RecallMarginX = 48, RecallMarginY = 24, SlotSize = 200;

    // Seconds.
    const double SpeechTime = 5, ReactionTime = 1.6, SettleTime = 8;
    const double MovingTick = .016, RestingTick = .125, MinTick = .01;
    const double ThrowWindow = .09;

    const int MaxSpeech = 180;

    readonly SettingsService settings;
    readonly IDisplayMap displays;
    readonly TimeProvider time;
    readonly Random random;
    readonly long start;
    readonly Motion motion = new();
    readonly Dictionary<QuoteCategory, string> lastQuotes = [];

    readonly bool miniature;
    WindowDock? dock;
    Display display;
    PixelSize size;
    int sizePercent;
    /// <summary>Where the pet stood before a display change took the place away. Null once it is back or was put elsewhere.</summary>
    PixelRect? home;
    AnimationClip clip;
    bool isMirrored, isMoving;

    string? activity, preview, speech;
    double lastTick, nextWalk = SettleTime, walkUntil, reactionUntil, speechUntil, nextIdleQuote;

    PixelPoint? press;
    readonly List<(double Time, PixelPoint Pointer)> samples = [];
    /// <summary>Pointer position inside the window in device-independent pixels, valid on every monitor.</summary>
    (double X, double Y) grab;
    bool isDragging;

    public PetActor(PetDefinition pet, SettingsService settings, IDisplayMap displays, TimeProvider time, Random random, bool miniature = false)
    {
        this.miniature = miniature;
        (Pet, this.settings, this.displays, this.time, this.random) = (pet, settings, displays, time, random);
        start = time.GetTimestamp();
        clip = pet.DefaultClip;
        sizePercent = settings.Current.SizeOf(pet.Id);
        nextIdleQuote = NextIdleQuote(0);
        PlaceInCorner();
        settings.Changed += OnSettingsChanged;
    }

    public PetDefinition Pet { get; private set; }
    public bool IsSleeping { get; private set; }

    /// <summary>Holds the pet still without pausing its animation, for example while settings are open.</summary>
    public bool Anchored
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            StandStill();
        }
    }

    /// <summary>Freezes the pet completely while its menu is open.</summary>
    public bool Paused
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            lastTick = Now;
            Refresh();
        }
    }

    public PetFrame Frame => new(Bounds, Math.Min(ToPixels(SpeechStrip), size.Height), clip, motion.Frame, isMirrored, speech, Wait())
        { Squash = motion.Squash };

    /// <summary>Raised when something changed that must be drawn before the next scheduled tick.</summary>
    public event Action? Invalidated;

    double Now => time.GetElapsedTime(start).TotalSeconds;
    bool IsFrozen => Paused || press != null;
    int Fps => settings.Current.FpsOf(Pet.Id, clip);

    PixelRect Bounds => new(display.WorkArea.X + (int)Math.Round(motion.X), display.WorkArea.Y + (int)Math.Round(motion.Y),
        size.Width, size.Height);

    public PetFrame Tick(MusicBeat? music = null)
    {
        double now = Now, elapsed = now - lastTick;
        lastTick = now;
        if (now >= speechUntil) speech = null;
        if (IsFrozen) return Frame;

        FollowDisplays();
        FollowWindow();

        bool isIdle = !IsSleeping && activity == null && preview == null;
        if (now >= nextIdleQuote)
        {
            if (isIdle && speech == null) Speak(QuoteCategory.Idle, null);
            nextIdleQuote = NextIdleQuote(now);
        }

        double scale = display.Scale;
        double maxX = Math.Max(0, display.WorkArea.Width - size.Width), maxY = Math.Max(0, display.WorkArea.Height - size.Height);
        double gravity = dock == null && settings.Current.Gravity ? Motion.Gravity * scale * AppSettings.ClampGravity(settings.Current.GravityScale) : 0;
        bool canWalk = music == null && dock == null && isIdle && !Anchored && settings.Current.FreeMovement && now >= reactionUntil &&
            (gravity == 0 || !motion.IsMoving(maxY));
        if (canWalk && now >= nextWalk)
        {
            walkUntil = now + random.Next(3, 7);
            nextWalk = walkUntil + random.Next(9, 21);
        }
        bool isLeft = motion.Direction < 0;
        // Pets without a walk clip get their default clip here, and those stay where they are.
        var walk = canWalk && now < walkUntil ? Pet.WalkClip(isLeft) : null;
        if (walk?.Name.StartsWith("walk", StringComparison.Ordinal) != true) walk = null;
        isMirrored = isLeft && walk?.Name == "walk";

        var next = walk ?? Pet.Find(Action(now)) ?? Pet.DefaultClip;
        // Changing the clip restarts the animation clock, but must not skip a step of a throw.
        double speed = walk == clip ? WalkSpeed * scale : 0;
        motion.Advance(elapsed, maxX, maxY, speed, gravity, clip.Frames.Length, Fps, scale);
        if (next != clip) Play(next);
        isMoving = walk != null || gravity > 0 && motion.IsMoving(maxY);
        // Keep the beat out of Motion: it must never impart velocity or trigger a landing.
        if (music is { } beat && !IsSleeping && !isMoving && preview == null)
            return Frame with { OnBeat = true, Squash = beat.Squash, Next = TimeSpan.FromSeconds(MovingTick) };
        return Frame;
    }

    /// <summary>Switches or reloads the pet and wakes it. Keeps the position.</summary>
    public void Become(PetDefinition next)
    {
        Pet = next;
        IsSleeping = false;
        preview = speech = null;
        reactionUntil = 0;
        StandStill();
        isMirrored = false;
        Play(next.DefaultClip);
        sizePercent = settings.Current.SizeOf(next.Id);
        StandAt(Bounds, display);
        lastTick = Now;
        Refresh();
    }

    /// <summary>Shows an Agent's activity, or returns to normal life with null.</summary>
    public void Present(string? animation)
    {
        if (animation == activity) return;
        activity = animation;
        StandStill();
        Refresh();
    }

    /// <summary>Plays one clip for the settings preview, or stops with null.</summary>
    public void Preview(string? clip)
    {
        preview = clip;
        if (clip != null) IsSleeping = false;
        reactionUntil = 0;
        StandStill();
        Refresh();
    }

    public void Say(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        Show(text);
        Invalidated?.Invoke();
    }

    public bool SayQuote(QuoteCategory category, string? fallback = null)
    {
        if (!Speak(category, fallback)) return false;
        Invalidated?.Invoke();
        return true;
    }

    public void ToggleSleep()
    {
        IsSleeping = !IsSleeping;
        Preview(null);
    }

    public void Poke(string fallbackQuote)
    {
        IsSleeping = false;
        preview = null;
        StandStill();
        reactionUntil = Now + ReactionTime;
        Speak(QuoteCategory.Poke, fallbackQuote);
        Refresh();
    }

    /// <summary>Bottom right of the primary display.</summary>
    public void Recall()
    {
        PlaceInCorner();
        Refresh();
    }

    /// <summary>Place in the row of pets along the bottom of the primary display.</summary>
    public void Arrange(int slot)
    {
        dock = null;
        home = null;
        Fit(displays.Primary);
        var area = display.WorkArea;
        int step = ToPixels(SlotSize), columns = Math.Max(1, area.Width / step);
        Place(new(area.X + slot % columns * step, area.Bottom - size.Height - slot / columns * step));
        Refresh();
    }

    public void BeginPress(PixelPoint pointer)
    {
        var bounds = Bounds;
        press = pointer;
        samples.Clear();
        samples.Add((Now, pointer));
        grab = ((pointer.X - bounds.X) / display.Scale, (pointer.Y - bounds.Y) / display.Scale);
        isDragging = false;
        walkUntil = 0;
    }

    public void DragTo(PixelPoint pointer)
    {
        if (press is not { } origin) return;
        if (!isDragging && Math.Abs(pointer.X - origin.X) + Math.Abs(pointer.Y - origin.Y) < DragThreshold * display.Scale) return;
        dock = null;
        isDragging = true;
        if (samples.Count == 64) samples.RemoveAt(0);
        samples.Add((Now, pointer));
        home = null;
        var target = displays.Nearest(pointer);
        if (target != display) Fit(target);
        Place(new(pointer.X - (int)Math.Round(grab.X * target.Scale), pointer.Y - (int)Math.Round(grab.Y * target.Scale)));
        Invalidated?.Invoke();
    }

    void Throw(PixelPoint? release, double now)
    {
        // A pause before release is a drop, even after a fast drag.
        if (now - samples[^1].Time >= ThrowWindow) return;
        int first = samples.Count - 1;
        while (first > 0 && now - samples[first].Time < ThrowWindow && now - samples[first - 1].Time <= 2 * ThrowWindow)
            first--;
        var (time, pointer) = samples[first];
        motion.Throw(pointer, release ?? samples[^1].Pointer, now - time, display.Scale);
    }

    /// <returns>True when this was a click rather than a drag; the caller decides what a click does.</returns>
    public bool EndPress(bool cancelled = false, PixelPoint? release = null)
    {
        if (press == null) return false;
        bool isClick = !isDragging && !cancelled;
        lastTick = Now;
        if (isDragging && !cancelled)
        {
            if (settings.Current.WindowDocking && displays is IWindowMap windows)
                dock = WindowDock.Find(windows, Bounds, SpriteSize(), ToPixels(20));
            if (dock == null && settings.Current.Gravity) Throw(release, lastTick);
        }
        samples.Clear();
        press = null;
        isDragging = false;
        StandStill();
        Refresh();
        return isClick;
    }

    /// <summary>Stops following settings changes.</summary>
    public void Dispose() => settings.Changed -= OnSettingsChanged;

    void OnSettingsChanged(AppSettings changed)
    {
        if (!changed.WindowDocking && dock != null)
        {
            dock = null;
            StandStill();
        }
        if (!changed.Gravity) motion.Stop();
        int percent = changed.SizeOf(Pet.Id);
        if (percent != sizePercent)
        {
            sizePercent = percent;
            StandAt(Bounds, display);
        }
        Refresh();
    }

    void Refresh()
    {
        Tick();
        Invalidated?.Invoke();
    }

    /// <summary>Name of the clip to play while not walking.</summary>
    string Action(double now) =>
        preview ??
        (IsSleeping ? activity == "permission" ? activity : "sleep"
            : activity ?? (now < reactionUntil ? "interact" : Pet.DefaultClip.Name));

    void Play(AnimationClip next)
    {
        clip = next;
        motion.Restart();
    }

    void StandStill()
    {
        walkUntil = 0;
        nextWalk = Now + SettleTime;
    }

    bool Speak(QuoteCategory category, string? fallback)
    {
        string? line = Pet.Quotes.Pick(category, random, lastQuotes.GetValueOrDefault(category)) ?? fallback;
        if (string.IsNullOrWhiteSpace(line)) return false;
        lastQuotes[category] = line;
        Show(line);
        return true;
    }

    void Show(string text)
    {
        speech = text.Truncate(MaxSpeech);
        speechUntil = Now + SpeechTime;
    }

    double NextIdleQuote(double now) => now + random.Next(120, 301);

    /// <summary>Until the picture changes, but short enough to notice a new monitor layout.</summary>
    TimeSpan Wait()
    {
        double wait = IsFrozen ? RestingTick
            : isMoving || dock != null ? MovingTick
            : Math.Min(RestingTick, (1 - motion.Phase) / Fps);
        if (speech != null) wait = Math.Min(wait, speechUntil - Now);
        return TimeSpan.FromMilliseconds(Math.Ceiling(Math.Max(wait, MinTick) * 1000));
    }

    void PlaceInCorner()
    {
        dock = null;
        home = null;
        Fit(displays.Primary);
        var area = display.WorkArea;
        Place(new(area.Right - size.Width - ToPixels(RecallMarginX), area.Bottom - size.Height - ToPixels(RecallMarginY)));
    }

    /// <summary>
    /// Keeps the pet on a display. A game or a sleeping monitor can take its place away for a while, and the pet
    /// returns as soon as the place exists again.
    /// </summary>
    void FollowDisplays()
    {
        if (home is { } old && DisplayAt(old) is var former && former.WorkArea.Contains(old))
        {
            home = null;
            StandAt(old, former);
            return;
        }
        var place = Bounds;
        var nearest = DisplayAt(place);
        if (nearest == display) return;
        if (!nearest.WorkArea.Contains(place)) home ??= place;
        StandAt(place, nearest);
    }

    PixelSize SpriteSize()
    {
        double fit = Math.Min((double)size.Width / Pet.Cell.Width, (double)(size.Height - ToPixels(SpeechStrip)) / Pet.Cell.Height);
        return new((int)Math.Round(Pet.Cell.Width * fit), (int)Math.Round(Pet.Cell.Height * fit));
    }

    void FollowWindow()
    {
        if (dock is not { } anchor || displays is not IWindowMap windows) return;
        if (windows.BoundsOf(anchor.Window) is { } bounds)
        {
            var before = display;
            var target = displays.Nearest(anchor.Contact(bounds));
            if (target != display) Fit(target);
            var place = anchor.Position(bounds, size, SpriteSize());
            if (display.WorkArea.Contains(new(place.X, place.Y, size.Width, size.Height)))
            {
                home = null;
                Place(place);
                return;
            }
            if (before != display) Fit(before);
        }
        dock = null;
        StandStill();
    }

    Display DisplayAt(PixelRect place) => displays.Nearest(new(place.X + place.Width / 2, place.Y + place.Height / 2));

    /// <summary>Fits a changed pet or display while its feet stay where they were.</summary>
    void StandAt(PixelRect before, Display target)
    {
        Fit(target);
        Place(new(before.X + (before.Width - size.Width) / 2, before.Bottom - size.Height));
    }

    /// <summary>Applies the chosen size, reduced as far as needed to fit the work area.</summary>
    void Fit(Display target)
    {
        display = target;
        double width = Math.Clamp(Pet.Cell.Width * Pet.Scale, MinSprite, MaxSprite);
        double height = Math.Clamp(Pet.Cell.Height * Pet.Scale, MinSprite, MaxSprite);
        double factor = Math.Min(sizePercent / 100d, Math.Min(target.WorkArea.Width / target.Scale / width,
            Math.Max(1, target.WorkArea.Height / target.Scale - SpeechStrip) / height));
        if (miniature) factor *= .75;
        size = new(ToPixels(Math.Max(MinWidth, width * factor)), ToPixels(SpeechStrip + height * factor));
    }

    void Place(PixelPoint point)
    {
        var area = display.WorkArea;
        var corner = area.Clamp(point, size);
        motion.Stop();
        (motion.X, motion.Y) = (corner.X - area.X, corner.Y - area.Y);
    }

    /// <summary>Rounds up, except for the noise of the multiplication.</summary>
    int ToPixels(double length) => (int)Math.Ceiling(Math.Round(length * display.Scale, 3));
}
