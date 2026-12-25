namespace AtPet.Core;

// Everything on the desktop is measured in physical pixels. Device-independent sizes are
// converted once, with the scale of the display the pet is on.

public readonly record struct PixelPoint(int X, int Y);

public readonly record struct PixelSize(int Width, int Height);

public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;

    public bool Contains(PixelRect other) => other.X >= X && other.Y >= Y && other.Right <= Right && other.Bottom <= Bottom;

    /// <summary>Nearest top-left corner that keeps an item of <paramref name="size"/> inside this area.</summary>
    public PixelPoint Clamp(PixelPoint point, PixelSize size) => new(
        Math.Clamp(point.X, X, Math.Max(X, Right - size.Width)),
        Math.Clamp(point.Y, Y, Math.Max(Y, Bottom - size.Height)));
}

/// <summary>A monitor: the area not covered by the taskbar, and its DPI scale (1.0 = 96 DPI).</summary>
public readonly record struct Display(PixelRect WorkArea, double Scale);

public interface IDisplayMap
{
    Display Primary { get; }
    Display Nearest(PixelPoint point);
}
