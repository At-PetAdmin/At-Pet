using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace AtPet.Desktop;

internal enum UiMaterial
{
    Solid,
    Frosted,
    Acrylic,
    Mica
}

internal sealed class UiPalette
{
    public required bool Dark { get; init; }
    public required UiMaterial Material { get; init; }
    public required Color Window { get; init; }
    public required Color WindowTint { get; init; }
    public required Color Surface { get; init; }
    public required Color PaneSurface { get; init; }
    public required Color CardSurface { get; init; }
    public required Color InputSurface { get; init; }
    public required Color SurfaceAlt { get; init; }
    public required Color Border { get; init; }
    public required Color EdgeBorder { get; init; }
    public required Color BorderStrong { get; init; }
    public required Color Hover { get; init; }
    public required Color Pressed { get; init; }
    public required Color Text { get; init; }
    public required Color TextSecondary { get; init; }
    public required Color TextFaint { get; init; }
    public required Color OnAccent { get; init; }
    public required Color Accent { get; init; }
    public required Color AccentHover { get; init; }
    public required Color AccentPressed { get; init; }
    public required Color SelectionBg { get; init; }
    public required Color SelectionText { get; init; }
    public required Color StatusOk { get; init; }
    public required Color StatusWarn { get; init; }
    public required Color StatusError { get; init; }
    public required Color DangerText { get; init; }
    public required Color DangerBorder { get; init; }
    public required Color DangerBg { get; init; }
    public required Color PreviewCard { get; init; }
    public required Color CheckerA { get; init; }
    public required Color CheckerB { get; init; }
    public required Color AllowGreen { get; init; }
    public required Color AllowGreenHover { get; init; }
    public required double CardRadius { get; init; }
    public required double ControlRadius { get; init; }
}

internal static class UiTheme
{
    public static UiMaterial ParseMaterial(string? raw) => raw switch
    {
        "solid" => UiMaterial.Solid,
        "frosted" => UiMaterial.Frosted,
        "acrylic" => UiMaterial.Acrylic,
        _ => UiMaterial.Mica
    };

    public static string MaterialKey(UiMaterial material) => material switch
    {
        UiMaterial.Solid => "solid",
        UiMaterial.Frosted => "frosted",
        UiMaterial.Acrylic => "acrylic",
        _ => "mica"
    };

    public static bool ResolveDark(string? themeMode)
    {
        if (themeMode == "dark") return true;
        if (themeMode == "light") return false;
        var platform = Application.Current?.PlatformSettings?.GetColorValues();
        if (platform != null)
            return platform.ThemeVariant == Avalonia.Platform.PlatformThemeVariant.Dark;
        return Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
    }

    static Color Hex(string hex) => Color.Parse(hex);
    static Color Alpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    public static UiPalette Resolve(DesktopSettings settings) =>
        For(ResolveDark(settings.Theme), ParseMaterial(settings.Material));

    public static UiPalette For(bool dark, UiMaterial material)
    {
        if (material == UiMaterial.Solid)
        {
            if (!dark)
            {
                var danger = Hex("#dc2626");
                return new UiPalette
                {
                    Dark = false,
                    Material = material,
                    Window = Hex("#f5f6f8"),
                    WindowTint = Hex("#f5f6f8"),
                    Surface = Hex("#ffffff"),
                    PaneSurface = Hex("#ffffff"),
                    CardSurface = Hex("#ffffff"),
                    InputSurface = Hex("#f1f3f6"),
                    SurfaceAlt = Hex("#f1f3f6"),
                    Border = Hex("#dfe2e7"),
                    EdgeBorder = Hex("#dfe2e7"),
                    BorderStrong = Hex("#c5cbd4"),
                    Hover = Hex("#edf0f5"),
                    Pressed = Hex("#e2e6ee"),
                    Text = Hex("#252b35"),
                    TextSecondary = Hex("#45526a"),
                    TextFaint = Hex("#717a88"),
                    OnAccent = Hex("#ffffff"),
                    Accent = Hex("#252b35"),
                    AccentHover = Hex("#3b4658"),
                    AccentPressed = Hex("#141820"),
                    SelectionBg = Hex("#e6ecf6"),
                    SelectionText = Hex("#252b35"),
                    StatusOk = Hex("#37a06f"),
                    StatusWarn = Hex("#d97706"),
                    StatusError = danger,
                    DangerText = danger,
                    DangerBorder = Alpha(danger, 88),
                    DangerBg = Alpha(danger, 18),
                    PreviewCard = Hex("#ffffff"),
                    CheckerA = Hex("#f0f2f5"),
                    CheckerB = Hex("#e7eaef"),
                    AllowGreen = Hex("#37a06f"),
                    AllowGreenHover = Hex("#2f8c60"),
                    CardRadius = 10,
                    ControlRadius = 6
                };
            }
            else
            {
                var danger = Hex("#f85149");
                return new UiPalette
                {
                    Dark = true,
                    Material = material,
                    Window = Hex("#11141a"),
                    WindowTint = Hex("#11141a"),
                    Surface = Hex("#181c24"),
                    PaneSurface = Hex("#181c24"),
                    CardSurface = Hex("#181c24"),
                    InputSurface = Hex("#1f242e"),
                    SurfaceAlt = Hex("#1f242e"),
                    Border = Hex("#2c3340"),
                    EdgeBorder = Hex("#2c3340"),
                    BorderStrong = Hex("#414b5c"),
                    Hover = Hex("#252b37"),
                    Pressed = Hex("#1b2029"),
                    Text = Hex("#f0f4fb"),
                    TextSecondary = Hex("#a6b2c6"),
                    TextFaint = Hex("#78859b"),
                    OnAccent = Hex("#11141a"),
                    Accent = Hex("#f0f4fb"),
                    AccentHover = Hex("#ffffff"),
                    AccentPressed = Hex("#d2dae6"),
                    SelectionBg = Hex("#2a3547"),
                    SelectionText = Hex("#f0f4fb"),
                    StatusOk = Hex("#37b770"),
                    StatusWarn = Hex("#d29922"),
                    StatusError = danger,
                    DangerText = danger,
                    DangerBorder = Alpha(danger, 102),
                    DangerBg = Alpha(danger, 28),
                    PreviewCard = Hex("#181c24"),
                    CheckerA = Hex("#1f242e"),
                    CheckerB = Hex("#161a22"),
                    AllowGreen = Hex("#37b770"),
                    AllowGreenHover = Hex("#2ea062"),
                    CardRadius = 10,
                    ControlRadius = 6
                };
            }
        }

        bool aero = material == UiMaterial.Frosted;
        bool acrylic = material == UiMaterial.Acrylic;
        bool mica = material == UiMaterial.Mica;

        var accent = dark
            ? Hex(aero ? "#91d8ff" : "#60cdff")
            : Hex(acrylic ? "#0067b8" : mica ? "#005fb8" : "#176192");
        var accentHover = dark
            ? Color.FromRgb((byte)Math.Min(255, accent.R + 20), (byte)Math.Min(255, accent.G + 18), (byte)Math.Min(255, accent.B + 12))
            : Color.FromRgb((byte)(accent.R * 88 / 100), (byte)(accent.G * 88 / 100), (byte)(accent.B * 88 / 100));
        var accentPressed = Color.FromRgb((byte)(accent.R * 76 / 100), (byte)(accent.G * 76 / 100), (byte)(accent.B * 76 / 100));
        var surface = dark ? Hex(aero ? "#162c42" : "#252528") : Hex("#ffffff");
        var text = dark ? Hex("#f0f4fb") : Hex("#17253b");
        var dangerColor = dark ? Hex("#f85149") : Hex("#dc2626");

        var windowBase = material switch
        {
            UiMaterial.Frosted => dark ? Hex("#0b2e50") : Hex("#cde6fb"),
            UiMaterial.Acrylic => dark ? Hex("#18181b") : Hex("#eff2f6"),
            _ => dark ? Hex("#1d2026") : Hex("#eef1f6")
        };
        var windowTint = material switch
        {
            UiMaterial.Frosted => Alpha(windowBase, dark ? (byte)205 : (byte)210),
            UiMaterial.Acrylic => Alpha(windowBase, dark ? (byte)206 : (byte)208),
            _ => Alpha(windowBase, dark ? (byte)228 : (byte)232)
        };

        byte paneAlpha = aero ? (byte)195 : mica ? (byte)165 : (byte)135;
        byte cardAlpha = aero ? (byte)205 : mica ? (byte)195 : (byte)165;
        byte inputAlpha = aero ? (byte)220 : (byte)205;
        var edge = aero
            ? Alpha(Colors.White, dark ? (byte)76 : (byte)196)
            : Alpha(text, dark ? (byte)48 : (byte)32);

        var checkerA = dark
            ? Hex(aero ? "#1b334b" : "#232831")
            : Hex(aero ? "#e5f1fb" : "#eef2f7");
        var checkerB = dark
            ? Hex(aero ? "#15293e" : "#1c2028")
            : Hex(aero ? "#d8eaf9" : "#e3eaf2");

        return new UiPalette
        {
            Dark = dark,
            Material = material,
            Window = windowBase,
            WindowTint = windowTint,
            Surface = surface,
            PaneSurface = Alpha(surface, paneAlpha),
            CardSurface = Alpha(surface, cardAlpha),
            InputSurface = Alpha(dark ? Hex("#1c1d21") : Hex("#ffffff"), inputAlpha),
            SurfaceAlt = dark ? Hex("#1c1d21") : Hex("#f6f8fb"),
            Border = dark ? Hex("#454b56") : Hex("#cfd6e0"),
            EdgeBorder = edge,
            BorderStrong = accent,
            Hover = dark ? Hex("#363d48") : Hex("#e4effb"),
            Pressed = dark ? Hex("#2a303a") : Hex("#d5e5f7"),
            Text = text,
            TextSecondary = dark ? Hex("#b4c2d8") : Hex("#35465e"),
            TextFaint = dark ? Hex("#8ea0b8") : Hex("#55667d"),
            OnAccent = dark ? Hex("#11141a") : Colors.White,
            Accent = accent,
            AccentHover = accentHover,
            AccentPressed = accentPressed,
            SelectionBg = aero
                ? (dark ? Hex("#2c4a66") : Hex("#cfeaff"))
                : Alpha(text, dark ? (byte)42 : (byte)22),
            SelectionText = text,
            StatusOk = dark ? Hex("#37b770") : Hex("#2e9665"),
            StatusWarn = dark ? Hex("#d29922") : Hex("#d97706"),
            StatusError = dangerColor,
            DangerText = dangerColor,
            DangerBorder = Alpha(dangerColor, dark ? (byte)112 : (byte)96),
            DangerBg = Alpha(dangerColor, dark ? (byte)32 : (byte)18),
            PreviewCard = Alpha(surface, mica ? (byte)215 : (byte)190),
            CheckerA = checkerA,
            CheckerB = checkerB,
            AllowGreen = dark ? Hex("#37b770") : Hex("#37a06f"),
            AllowGreenHover = dark ? Hex("#2ea062") : Hex("#2f8c60"),
            CardRadius = aero ? 6 : mica ? 9 : 4,
            ControlRadius = aero ? 5 : mica ? 6 : 3
        };
    }

    public static void ApplyWindowTheme(Window window, DesktopSettings settings, UiPalette palette)
    {
        window.RequestedThemeVariant = settings.Theme switch
        {
            "light" => ThemeVariant.Light,
            "dark" => ThemeVariant.Dark,
            _ => palette.Dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.TransparencyLevelHint = palette.Material switch
        {
            UiMaterial.Solid => [WindowTransparencyLevel.None],
            UiMaterial.Mica => [WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur, WindowTransparencyLevel.None],
            UiMaterial.Acrylic => [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur, WindowTransparencyLevel.None],
            _ => [WindowTransparencyLevel.Blur, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None]
        };
        window.Background = palette.Material == UiMaterial.Solid
            ? new SolidColorBrush(palette.Window)
            : Brushes.Transparent;

        window.Styles.Clear();
        var disabledBtn = new Style(x => x.OfType<Button>().Class(":disabled").Template().OfType<ContentPresenter>())
        {
            Setters =
            {
                new Setter(Visual.OpacityProperty, 0.48),
                new Setter(ContentPresenter.BackgroundProperty, new SolidColorBrush(
                    Color.FromArgb(palette.Dark ? (byte)32 : (byte)96, palette.SurfaceAlt.R, palette.SurfaceAlt.G, palette.SurfaceAlt.B))),
                new Setter(ContentPresenter.BorderBrushProperty, new SolidColorBrush(palette.Border)),
                new Setter(ContentPresenter.ForegroundProperty, new SolidColorBrush(palette.TextFaint))
            }
        };
        var disabledDanger = new Style(x => x.OfType<Button>().Class("danger").Class(":disabled").Template().OfType<ContentPresenter>())
        {
            Setters =
            {
                new Setter(Visual.OpacityProperty, 0.45),
                new Setter(ContentPresenter.BackgroundProperty, Brushes.Transparent),
                new Setter(ContentPresenter.BorderBrushProperty, new SolidColorBrush(palette.DangerBorder)),
                new Setter(ContentPresenter.ForegroundProperty, new SolidColorBrush(palette.DangerText))
            }
        };
        window.Styles.Add(disabledBtn);
        window.Styles.Add(disabledDanger);
    }

    public static IBrush WindowBackdropBrush(UiPalette p)
    {
        if (p.Material != UiMaterial.Frosted)
            return new SolidColorBrush(p.WindowTint);

        // Aero frosted glass diagonal sheen
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0.7, RelativeUnit.Relative)
        };
        var a = p.WindowTint;
        var glint = p.Dark
            ? Color.FromArgb(215, 22, 68, 112)
            : Color.FromArgb(222, 226, 243, 255);
        brush.GradientStops.Add(new GradientStop(glint, 0.0));
        brush.GradientStops.Add(new GradientStop(a, 0.35));
        brush.GradientStops.Add(new GradientStop(glint, 0.62));
        brush.GradientStops.Add(new GradientStop(a, 1.0));
        return brush;
    }

    public static void StyleSecondaryButton(Button button, UiPalette p)
    {
        button.Background = new SolidColorBrush(p.InputSurface);
        button.Foreground = new SolidColorBrush(p.Text);
        button.BorderBrush = new SolidColorBrush(p.Border);
        button.BorderThickness = new Thickness(1);
        button.CornerRadius = new CornerRadius(p.ControlRadius);
        button.Padding = new Thickness(14, 7);
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        button.VerticalContentAlignment = VerticalAlignment.Center;
    }

    public static void StylePrimaryButton(Button button, UiPalette p)
    {
        button.Background = new SolidColorBrush(p.Accent);
        button.Foreground = new SolidColorBrush(p.OnAccent);
        button.BorderBrush = new SolidColorBrush(p.Accent);
        button.BorderThickness = new Thickness(1);
        button.CornerRadius = new CornerRadius(p.ControlRadius);
        button.Padding = new Thickness(18, 8);
        button.FontWeight = FontWeight.SemiBold;
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        button.VerticalContentAlignment = VerticalAlignment.Center;
    }

    public static void StyleDangerButton(Button button, UiPalette p)
    {
        if (!button.Classes.Contains("danger")) button.Classes.Add("danger");
        button.Background = Brushes.Transparent;
        button.Foreground = new SolidColorBrush(p.DangerText);
        button.BorderBrush = new SolidColorBrush(p.DangerBorder);
        button.BorderThickness = new Thickness(1);
        button.CornerRadius = new CornerRadius(p.ControlRadius);
        button.Padding = new Thickness(14, 7);
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        button.VerticalContentAlignment = VerticalAlignment.Center;
    }

    public static void StyleAllowButton(Button button, UiPalette p)
    {
        button.Background = new SolidColorBrush(p.AllowGreen);
        button.Foreground = Brushes.White;
        button.BorderBrush = new SolidColorBrush(p.AllowGreen);
        button.BorderThickness = new Thickness(1);
        button.CornerRadius = new CornerRadius(p.ControlRadius);
        button.Padding = new Thickness(16, 7);
        button.FontWeight = FontWeight.SemiBold;
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        button.VerticalContentAlignment = VerticalAlignment.Center;
    }

    public static void StyleInput(TemplatedControl control, UiPalette p)
    {
        control.Background = new SolidColorBrush(p.InputSurface);
        control.Foreground = new SolidColorBrush(p.Text);
        control.BorderBrush = new SolidColorBrush(p.Border);
        control.BorderThickness = new Thickness(1);
        control.CornerRadius = new CornerRadius(p.ControlRadius);
    }

    // Replicates Qt QGroupBox with title label sitting cleanly on top-left of the card border.
    public static Grid CreateGroupCard(string title, Control body, out Border frame, out Border titleBadge, out TextBlock titleLabel)
    {
        frame = new Border
        {
            Margin = new Thickness(0, 9, 0, 0),
            Padding = new Thickness(14, 16, 14, 12),
            BorderThickness = new Thickness(1),
            Child = body
        };
        titleLabel = new TextBlock
        {
            Text = title,
            FontWeight = FontWeight.SemiBold,
            FontSize = 13
        };
        titleBadge = new Border
        {
            Margin = new Thickness(12, 0, 0, 0),
            Padding = new Thickness(6, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            CornerRadius = new CornerRadius(4),
            Child = titleLabel
        };
        var container = new Grid();
        container.Children.Add(frame);
        container.Children.Add(titleBadge);
        return container;
    }

    public static void StyleGroupCard(Border frame, Border titleBadge, TextBlock titleLabel, UiPalette p)
    {
        frame.Background = new SolidColorBrush(p.CardSurface);
        frame.BorderBrush = new SolidColorBrush(p.Border);
        frame.CornerRadius = new CornerRadius(p.CardRadius);
        titleBadge.Background = new SolidColorBrush(p.Material == UiMaterial.Solid ? p.Surface : p.Window);
        titleLabel.Foreground = new SolidColorBrush(p.Text);
    }
}
