using System.Collections.Immutable;
using AtPet.Companion.Localization;
using AtPet.Companion.Stage;
using AtPet.Core;
using AtPet.Core.Behavior;
using AtPet.Core.Pets;
using AtPet.WinUI.Interop;
using AtPet.WinUI.Rendering;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AtPet.WinUI.Overlay;

/// <summary>
/// One pet on the desktop. Create it when a pet enters the stage, then <see cref="Appear"/>; use
/// <see cref="Vanish"/> while pets are hidden and Close when the pet leaves.
/// </summary>
internal sealed partial class PetWindow : Window
{
    const int GrabTolerance = 6;
    // Timers are only accurate to about 16 ms, which makes walking stutter. Below this, follow the display.
    static readonly TimeSpan SmoothMotion = TimeSpan.FromMilliseconds(20);
    static readonly TimeSpan ShortestStep = TimeSpan.FromMilliseconds(12);
    static readonly TimeSpan RetryAfterFault = TimeSpan.FromSeconds(1);

    readonly StagePet pet;
    readonly PetMenu menu;
    readonly MusicBounce music;
    readonly Texts texts;
    readonly HWND handle;
    readonly DispatcherQueueTimer clock;
    bool isOnStage, isTicking, isTickQueued, isFollowingDisplay;
    uint? pressedBy;
    TimeSpan lastRendering;
    PetFrame frame;
    PixelRect windowBounds;
    SpriteFrame? sprite, previousSprite;
    HitArea hitArea;

    readonly record struct HitArea(SpriteFrame? Sprite, SpriteFrame? Previous, PixelRect Bubble, PixelSize Window,
        HitScale Scale, HitScale PreviousScale);

    public PetWindow(StagePet pet, PetMenu menu, Texts texts, MusicBounce music)
    {
        (this.pet, this.menu, this.texts) = (pet, menu, texts);
        this.music = music;
        InitializeComponent();
        handle = (HWND)this.Handle();
        OverlayChrome.Apply(this, takesFocus: false, OnMessage);

        clock = DispatcherQueue.CreateTimer();
        clock.IsRepeating = false;
        clock.Tick += OnClockTick;
        pet.Actor.Invalidated += QueueTick;

        Root.Loaded += (_, _) => LimitToVisibleParts();
        Sprite.Drawn += OnSpriteDrawn;
        Sprite.LoadFailed += (definition, error) => Undrawable?.Invoke(definition, error);
        Root.PointerPressed += OnPointerPressed;
        Root.PointerMoved += OnPointerMoved;
        Root.PointerReleased += OnPointerReleased;
        Root.PointerCaptureLost += (_, _) => CancelPress();
        Root.RightTapped += (_, e) =>
        {
            CancelPress();
            menu.Open(pet, ToScreen(e.GetPosition(Root)));
        };
        Closed += OnClosed;
    }

    /// <summary>A problem that was survived. For the log.</summary>
    public event Action<Exception>? Faulted;

    /// <summary>The sheet is gone or cannot be decoded. Can be raised while the pet is being updated.</summary>
    public event Action<PetDefinition, Exception>? Undrawable;

    /// <summary>Shows the pet without taking focus.</summary>
    public void Appear()
    {
        if (isOnStage) return;
        isOnStage = true;
        Tick();
        AppWindow.Show(activateWindow: false);
    }

    /// <summary>Hides the pet and stops its clock.</summary>
    public void Vanish()
    {
        if (!isOnStage) return;
        CancelPress();
        isOnStage = false;
        StopClock();
        AppWindow.Hide();
    }

    // Neither the window nor the timer takes part in XAML's cycle detection: a handler left behind on
    // either would keep this window in memory for good.
    void OnClosed(object sender, WindowEventArgs args)
    {
        Closed -= OnClosed;
        clock.Tick -= OnClockTick;
        pet.Actor.Invalidated -= QueueTick;
        isOnStage = false;
        StopClock();
    }

    void QueueTick()
    {
        if (isTickQueued || isTicking || !isOnStage) return;
        isTickQueued = DispatcherQueue.TryEnqueue(DispatcherQueuePriority.High, Tick);
    }

    void OnClockTick(DispatcherQueueTimer sender, object args) => Tick();

    void Tick()
    {
        isTickQueued = false;
        if (!isOnStage || isTicking) return;
        isTicking = true;
        var next = RetryAfterFault;
        try
        {
            frame = pet.Actor.Tick(music.Current);
            Draw();
            next = frame.Next;
        }
        catch (Exception error)
        {
            Faulted?.Invoke(error);
        }
        finally
        {
            isTicking = false;
        }
        StartClock(next);
    }

    void StartClock(TimeSpan next)
    {
        if (next < SmoothMotion && isFollowingDisplay) return;
        StopClock();
        if (next < SmoothMotion)
        {
            isFollowingDisplay = true;
            CompositionTarget.Rendering += OnRendering;
            return;
        }
        clock.Interval = next;
        clock.Start();
    }

    void StopClock()
    {
        clock.Stop();
        if (!isFollowingDisplay) return;
        isFollowingDisplay = false;
        CompositionTarget.Rendering -= OnRendering;
    }

    void OnRendering(object? sender, object args)
    {
        // Every second frame is plenty on a fast display.
        var now = ((RenderingEventArgs)args).RenderingTime;
        if (now - lastRendering < ShortestStep) return;
        lastRendering = now;
        Tick();
    }

    void Draw()
    {
        // Reserve the whole range once. The native window must not resize on each beat.
        var bounds = frame.Bounds;
        int side = music.Enabled ? (int)Math.Ceiling(bounds.Width * .11) : 0;
        int top = music.Enabled ? (int)Math.Ceiling((bounds.Height - frame.SpeechHeight) * .07) : 0;
        windowBounds = new(bounds.X - side, bounds.Y - top, bounds.Width + 2 * side, bounds.Height + top);
        Place(windowBounds);
        // Even the same value again would lay out the whole window.
        double scale = this.Scale();
        if (Root.Padding.Left != side / scale) Root.Padding = new Thickness(side / scale, 0, side / scale, 0);
        if (StretchRow.Height.Value != top / scale) StretchRow.Height = new GridLength(top / scale);
        double speechHeight = frame.SpeechHeight / scale;
        if (SpeechRow.Height.Value != speechHeight) SpeechRow.Height = new GridLength(speechHeight);
        var definition = pet.Actor.Pet;
        Say(frame.Speech ?? (definition.Id == PetLibrary.Clawd && frame.Clip != definition.DefaultClip
            ? Texts.Find("Clip_" + frame.Clip.Name, texts.Culture) : null));
        if (Title != definition.Name) AutomationProperties.SetName(Sprite, Title = definition.Name);

        var before = sprite;
        Sprite.Show(definition, frame.SheetIndex, frame.Mirrored);
        if (sprite == before) previousSprite = sprite;
        LimitToVisibleParts();
    }

    unsafe void Place(PixelRect target)
    {
        // Compared with the real position, because Windows moves windows when a monitor goes away.
        RECT now;
        PInvoke.GetWindowRect(handle, &now);
        bool isTopmost = ((WINDOW_EX_STYLE)PInvoke.GetWindowLongPtr(handle, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE)).HasFlag(WINDOW_EX_STYLE.WS_EX_TOPMOST);
        if (isTopmost && now.left == target.X && now.top == target.Y && now.Width == target.Width && now.Height == target.Height) return;
        PInvoke.SetWindowPos(handle, HWND.HWND_TOPMOST, target.X, target.Y, target.Width, target.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | (isTopmost ? SET_WINDOW_POS_FLAGS.SWP_NOZORDER : 0));
    }

    void Say(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            Bubble.Visibility = Visibility.Collapsed;
            return;
        }
        if (Bubble.Visibility == Visibility.Visible && Speech.Text == text) return;
        Speech.Text = text;
        Bubble.Visibility = Visibility.Visible;
        FrameworkElementAutomationPeer.FromElement(Speech)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    void OnSpriteDrawn()
    {
        (previousSprite, sprite) = (sprite, Sprite.Current);
        if (!isTicking) LimitToVisibleParts();
    }

    /// <summary>
    /// The last frame stays part of the region for one more step: the new picture reaches the screen a
    /// moment after the region does, and neither may be cut off.
    /// </summary>
    void LimitToVisibleParts()
    {
        double scale = this.Scale();
        var window = new PixelSize(windowBounds.Width, windowBounds.Height);
        int inset = frame.OnBeat ? sprite?.BottomInset ?? 0 : 0;
        var transform = new HitScale(frame.ScaleX, frame.ScaleY, window.Width / 2d, window.Height - inset);
        var area = new HitArea(sprite, previousSprite, BubbleBounds(scale), window, transform, hitArea.Scale);
        Landing.CenterY = -inset / scale;
        Landing.ScaleX = transform.X;
        Landing.ScaleY = transform.Y;
        if (area == hitArea) return;
        hitArea = area;
        int tolerance = (int)Math.Round(GrabTolerance * scale);
        HitRegion.Apply(handle, Part(sprite, area.Scale), Part(previousSprite, area.PreviousScale), new([area.Bubble], default));

        HitPart Part(SpriteFrame? shown, HitScale stretch) => shown == null ? default
            : new(shown.Outline(tolerance), new((window.Width - shown.Size.Width) / 2, window.Height - shown.Size.Height),
                stretch);
    }

    PixelRect BubbleBounds(double scale)
    {
        // A pet can already speak in its first frame, before the content belongs to the window and has a position.
        if (Bubble.Visibility == Visibility.Collapsed || !Root.IsLoaded) return default;
        Root.UpdateLayout();
        var bounds = Bubble.TransformToVisual(Root).TransformBounds(new Rect(0, 0, Bubble.ActualWidth, Bubble.ActualHeight));
        var (left, top) = ((int)(bounds.Left * scale), (int)(bounds.Top * scale));
        return new(left, top, (int)Math.Ceiling(bounds.Right * scale) - left, (int)Math.Ceiling(bounds.Bottom * scale) - top);
    }

    void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        menu.Close();
        if (pressedBy != null || !IsLeftDown(e) || !Root.CapturePointer(e.Pointer)) return;
        pressedBy = e.Pointer.PointerId;
        pet.Actor.BeginPress(Locate(e));
    }

    void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (pressedBy != e.Pointer.PointerId) return;
        // With a second button still down, letting go of the left one arrives as a move.
        if (!IsLeftDown(e))
        {
            Release(e);
            return;
        }
        pet.Actor.DragTo(Locate(e));
        Tick();
    }

    void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (pressedBy == e.Pointer.PointerId) Release(e);
    }

    void Release(PointerRoutedEventArgs e)
    {
        pressedBy = null;
        Root.ReleasePointerCapture(e.Pointer);
        if (pet.Actor.EndPress(release: Locate(e))) pet.Actor.Poke(texts["Pet_PokeFallback"]);
    }

    void CancelPress()
    {
        if (pressedBy == null) return;
        pressedBy = null;
        pet.Actor.EndPress(cancelled: true);
    }

    bool IsLeftDown(PointerRoutedEventArgs e) => e.GetCurrentPoint(Root).Properties.IsLeftButtonPressed;

    // The window moves while it is dragged, so a position relative to it would lag behind the mouse.
    PixelPoint Locate(PointerRoutedEventArgs e) =>
        e.Pointer.PointerDeviceType == PointerDeviceType.Mouse && PInvoke.GetCursorPos(out var cursor)
            ? new(cursor.X, cursor.Y) : ToScreen(e.GetCurrentPoint(Root).Position);

    PixelPoint ToScreen(Point point)
    {
        double scale = this.Scale();
        return new(windowBounds.X + (int)Math.Round(point.X * scale), windowBounds.Y + (int)Math.Round(point.Y * scale));
    }

    unsafe nint? OnMessage(uint message, nuint wParam, nint lParam)
    {
        switch (message)
        {
            case PInvoke.WM_DPICHANGED:
                // Windows suggests a rescaled rectangle, but the actor already chose the right one.
                if (isOnStage) *(RECT*)lParam = new(windowBounds.X, windowBounds.Y, windowBounds.Right, windowBounds.Bottom);
                QueueTick();
                break;
            case PInvoke.WM_DISPLAYCHANGE or PInvoke.WM_SETTINGCHANGE:
            case PInvoke.WM_POWERBROADCAST when wParam == PInvoke.PBT_APMRESUMEAUTOMATIC:
                QueueTick();
                break;
        }
        return null;
    }
}
