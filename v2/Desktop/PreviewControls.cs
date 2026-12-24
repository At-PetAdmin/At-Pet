using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace AtPet.Desktop;

internal enum CaptionAction
{
    Minimize,
    Maximize,
    Close
}

internal sealed class CaptionButton : Control
{
    readonly Window owner;
    readonly CaptionAction action;
    readonly Action onClick;
    bool hovered, pressed;
    Color ink = Color.Parse("#252b35");

    public CaptionButton(Window owner, CaptionAction action, Action onClick)
    {
        this.owner = owner;
        this.action = action;
        this.onClick = onClick;
        Width = 38;
        Height = 30;
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Arrow);
    }

    public void SetInk(Color color)
    {
        ink = color;
        InvalidateVisual();
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        hovered = true;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        hovered = false;
        pressed = false;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        pressed = true;
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!pressed) return;
        bool inside = new Rect(Bounds.Size).Contains(e.GetPosition(this));
        pressed = false;
        e.Handled = true;
        InvalidateVisual();
        if (inside) onClick();
    }

    public override void Render(DrawingContext context)
    {
        bool active = hovered || pressed;
        Color fill = Color.FromArgb(pressed ? (byte)55 : active ? (byte)32 : (byte)16, ink.R, ink.G, ink.B);
        Color stroke = ink;
        if (active && action == CaptionAction.Close)
        {
            fill = pressed ? Color.Parse("#af2338") : Color.Parse("#d93850");
            stroke = Colors.White;
        }
        context.DrawRectangle(new SolidColorBrush(fill), null, new Rect(1, 1, Bounds.Width - 2, Bounds.Height - 2), 5, 5);

        var pen = new Pen(new SolidColorBrush(stroke), 1.4, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        double cx = Bounds.Width / 2.0, cy = Bounds.Height / 2.0;
        if (action == CaptionAction.Minimize)
        {
            context.DrawLine(pen, new Point(cx - 5, cy), new Point(cx + 5, cy));
        }
        else if (action == CaptionAction.Close)
        {
            context.DrawLine(pen, new Point(cx - 4.8, cy - 4.8), new Point(cx + 4.8, cy + 4.8));
            context.DrawLine(pen, new Point(cx - 4.8, cy + 4.8), new Point(cx + 4.8, cy - 4.8));
        }
        else if (owner.WindowState == WindowState.Maximized)
        {
            context.DrawRectangle(null, pen, new Rect(cx - 5, cy - 3, 8, 8), 1.5, 1.5);
            context.DrawLine(pen, new Point(cx - 3, cy - 5), new Point(cx + 5, cy - 5));
            context.DrawLine(pen, new Point(cx + 5, cy - 5), new Point(cx + 5, cy + 3));
        }
        else
        {
            context.DrawRectangle(null, pen, new Rect(cx - 5, cy - 5, 10, 10), 2, 2);
        }
    }
}

internal sealed class SettingsTitleBar : Border
{
    readonly Window owner;
    readonly TextBlock titleBlock;
    public CaptionButton MinimizeButton { get; }
    public CaptionButton MaximizeButton { get; }
    public CaptionButton CloseButton { get; }

    public SettingsTitleBar(Window owner)
    {
        this.owner = owner;
        Background = Brushes.Transparent;
        Padding = new Thickness(2, 2, 2, 2);

        var row = new DockPanel { LastChildFill = true };

        CloseButton = new CaptionButton(owner, CaptionAction.Close, owner.Close);
        MaximizeButton = new CaptionButton(owner, CaptionAction.Maximize, ToggleMaximize);
        MinimizeButton = new CaptionButton(owner, CaptionAction.Minimize, () => owner.WindowState = WindowState.Minimized);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children = { MinimizeButton, MaximizeButton, CloseButton }
        };
        DockPanel.SetDock(buttons, Dock.Right);
        row.Children.Add(buttons);

        string logoPath = Path.Combine(AppContext.BaseDirectory, "assets", "logo.png");
        if (File.Exists(logoPath))
        {
            var badge = new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(7),
                ClipToBounds = true,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
                Child = new Image { Source = new Bitmap(logoPath), Stretch = Stretch.UniformToFill }
            };
            DockPanel.SetDock(badge, Dock.Left);
            row.Children.Add(badge);
        }

        titleBlock = new TextBlock
        {
            Text = owner.Title ?? "At-Pet",
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        row.Children.Add(titleBlock);
        Child = row;

        owner.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.TitleProperty)
                titleBlock.Text = owner.Title ?? "At-Pet";
            else if (e.Property == Window.WindowStateProperty)
                MaximizeButton.InvalidateVisual();
        };

        PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (e.Source is CaptionButton) return;
            if (e.ClickCount == 2)
                ToggleMaximize();
            else
                owner.BeginMoveDrag(e);
        };
    }

    void ToggleMaximize() =>
        owner.WindowState = owner.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    public void ApplyPalette(UiPalette p, Func<string, string, string> L)
    {
        titleBlock.Foreground = new SolidColorBrush(p.Text);
        MinimizeButton.SetInk(p.Text);
        MaximizeButton.SetInk(p.Text);
        CloseButton.SetInk(p.Text);
        ToolTip.SetTip(MinimizeButton, L("最小化", "Minimize"));
        ToolTip.SetTip(MaximizeButton, owner.WindowState == WindowState.Maximized ? L("还原", "Restore") : L("最大化", "Maximize"));
        ToolTip.SetTip(CloseButton, L("关闭", "Close"));
    }
}

// Counter-clockwise circular reset icon button matching v1.4 PreviewResetButton.
internal sealed class ResetCircleButton : Control
{
    readonly Action onClick;
    bool hovered, pressed;
    Color ink = Color.Parse("#45526a");
    Color disabledInk = Color.Parse("#b4bdcb");
    Color hoverBg = Color.Parse("#edf0f5");

    public ResetCircleButton(Action onClick)
    {
        this.onClick = onClick;
        Width = 30;
        Height = 30;
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    public void ApplyPalette(UiPalette p)
    {
        ink = p.TextSecondary;
        disabledInk = Color.FromArgb(96, p.TextFaint.R, p.TextFaint.G, p.TextFaint.B);
        hoverBg = p.Hover;
        InvalidateVisual();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsEnabledProperty)
        {
            Cursor = new Cursor(IsEnabled ? StandardCursorType.Hand : StandardCursorType.Arrow);
            InvalidateVisual();
        }
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        hovered = true;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        hovered = false;
        pressed = false;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!IsEnabled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        pressed = true;
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!pressed) return;
        bool inside = IsEnabled && new Rect(Bounds.Size).Contains(e.GetPosition(this));
        pressed = false;
        e.Handled = true;
        InvalidateVisual();
        if (inside) onClick();
    }

    public override void Render(DrawingContext context)
    {
        if (IsEnabled && (hovered || pressed))
            context.DrawRectangle(new SolidColorBrush(hoverBg), null, new Rect(Bounds.Size), 6, 6);

        var stroke = IsEnabled ? ink : disabledInk;
        var pen = new Pen(new SolidColorBrush(stroke), 1.6, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        double cx = Bounds.Width / 2.0, cy = Bounds.Height / 2.0, r = 5.8;

        // Draw arc from -145 deg clockwise to +155 deg (300 degrees)
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            const int segments = 24;
            double startRad = -145 * Math.PI / 180.0;
            double sweepRad = 300 * Math.PI / 180.0;
            var p0 = new Point(cx + r * Math.Cos(startRad), cy + r * Math.Sin(startRad));
            ctx.BeginFigure(p0, isFilled: false);
            for (int i = 1; i <= segments; i++)
            {
                double a = startRad + sweepRad * i / segments;
                ctx.LineTo(new Point(cx + r * Math.Cos(a), cy + r * Math.Sin(a)));
            }
            ctx.EndFigure(isClosed: false);
        }
        context.DrawGeometry(null, pen, geo);

        // Arrowhead at (-145 deg) pointing counter-clockwise
        context.DrawLine(pen, new Point(cx - 5.2, cy - 6.6), new Point(cx - 5.2, cy - 2.6));
        context.DrawLine(pen, new Point(cx - 5.2, cy - 2.6), new Point(cx - 1.2, cy - 2.6));
    }
}

internal sealed class DisclosureArrow : Control
{
    bool expanded;
    Color ink = Color.Parse("#45526a");

    public DisclosureArrow()
    {
        Width = 10;
        Height = 10;
        VerticalAlignment = VerticalAlignment.Center;
    }

    public bool Expanded
    {
        get => expanded;
        set
        {
            if (expanded == value) return;
            expanded = value;
            InvalidateVisual();
        }
    }

    public void SetInk(Color color)
    {
        ink = color;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            if (expanded)
            {
                ctx.BeginFigure(new Point(1, 2.5), isFilled: true);
                ctx.LineTo(new Point(9, 2.5));
                ctx.LineTo(new Point(5, 8));
            }
            else
            {
                ctx.BeginFigure(new Point(2.5, 1), isFilled: true);
                ctx.LineTo(new Point(8, 5));
                ctx.LineTo(new Point(2.5, 9));
            }
            ctx.EndFigure(isClosed: true);
        }
        context.DrawGeometry(new SolidColorBrush(ink), null, geo);
    }
}

// Live checkerboard sprite preview widget ported from v1.4 PetPreviewWidget.
internal sealed class PetPreviewCanvas : Control
{
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(125) };
    Pet? pet;
    Bitmap? sheet;
    Clip? clip;
    int frameIndex;
    double sizeFactor = 1.0;
    Color checkerA = Color.Parse("#eef2f7");
    Color checkerB = Color.Parse("#e3eaf2");

    public PetPreviewCanvas()
    {
        MinWidth = 220;
        MinHeight = 220;
        ClipToBounds = true;
        timer.Tick += (_, _) =>
        {
            frameIndex++;
            InvalidateVisual();
        };
        timer.Start();
    }

    public int CurrentFrame => clip is { Frames.Length: > 0 } c ? c.Frames[frameIndex % c.Frames.Length] : 0;

    public void Stop() => timer.Stop();

    public void SetCheckerColors(Color a, Color b)
    {
        checkerA = a;
        checkerB = b;
        InvalidateVisual();
    }

    public void SetSizePercent(int percent)
    {
        sizeFactor = Math.Clamp(percent, 50, 200) / 100.0;
        InvalidateVisual();
    }

    public void SetFps(int fps)
    {
        int clamped = Math.Clamp(fps, 1, 30);
        timer.Interval = TimeSpan.FromMilliseconds(Math.Max(30.0, 1000.0 / clamped));
    }

    public void SetPet(Pet? definition, Bitmap? spriteSheet, string? animation = null)
    {
        pet = definition;
        sheet = spriteSheet;
        frameIndex = 0;
        if (pet == null)
        {
            clip = null;
            InvalidateVisual();
            return;
        }
        string targetAnim = animation != null && pet.Clips.ContainsKey(animation) ? animation : pet.Default;
        clip = pet.Clips[targetAnim];
        SetFps(clip.Fps);
        InvalidateVisual();
    }

    public void SetAnimation(string animation)
    {
        if (pet == null || !pet.Clips.TryGetValue(animation, out var next)) return;
        clip = next;
        frameIndex = 0;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 2 || h <= 2) return;

        var brushA = new SolidColorBrush(checkerA);
        var brushB = new SolidColorBrush(checkerB);
        const int grid = 16;
        for (int y = 0; y < (int)Math.Ceiling(h); y += grid)
        {
            double cellH = Math.Min(grid, h - y);
            for (int x = 0; x < (int)Math.Ceiling(w); x += grid)
            {
                double cellW = Math.Min(grid, w - x);
                bool odd = ((x / grid) + (y / grid)) % 2 == 1;
                context.FillRectangle(odd ? brushB : brushA, new Rect(x, y, cellW, cellH));
            }
        }

        if (pet == null || sheet == null || clip is not { Frames.Length: > 0 }) return;

        double previewSize = Math.Max(32, Math.Min(w, h) - 16);
        var previewBox = new Rect((w - previewSize) / 2.0, (h - previewSize) / 2.0, previewSize, previewSize);

        int columns = Math.Max(1, sheet.PixelSize.Width / pet.Width);
        int idx = clip.Frames[frameIndex % clip.Frames.Length];
        double srcW = sheet.Size.Width * pet.Width / sheet.PixelSize.Width;
        double srcH = sheet.Size.Height * pet.Height / sheet.PixelSize.Height;
        var source = new Rect((idx % columns) * srcW, (idx / columns) * srcH, srcW, srcH);

        double targetW = pet.Width * pet.Scale;
        double targetH = pet.Height * pet.Scale;
        double fit = Math.Min(1.0, previewSize * 0.46 / Math.Max(1.0, Math.Max(targetW, targetH)));
        double renderW = targetW * fit * sizeFactor;
        double renderH = targetH * fit * sizeFactor;
        var dest = new Rect(
            previewBox.Center.X - renderW / 2.0,
            previewBox.Center.Y - renderH / 2.0,
            renderW,
            renderH);

        using (context.PushClip(previewBox))
        {
            context.DrawImage(sheet, source, dest);
        }
    }
}
