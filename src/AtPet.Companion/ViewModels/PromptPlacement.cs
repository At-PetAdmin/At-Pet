using AtPet.Core;

namespace AtPet.Companion.ViewModels;

public static class PromptPlacement
{
    /// <summary>
    /// Next to the pet, as if it were asking, and without covering it: above it, otherwise on the side with
    /// more room.
    /// </summary>
    /// <param name="pet">Null while no pet is visible. The window then goes to the bottom right corner.</param>
    public static PixelPoint Choose(PixelRect area, PixelRect? pet, PixelSize window, int gap)
    {
        if (pet is not { } bounds) return area.Clamp(new(area.Right - window.Width - gap, area.Bottom - window.Height - gap), window);
        if (bounds.Y - gap - window.Height >= area.Y)
            return area.Clamp(new(bounds.X + (bounds.Width - window.Width) / 2, bounds.Y - gap - window.Height), window);
        bool isLeft = bounds.X - area.X >= area.Right - bounds.Right;
        return area.Clamp(new(isLeft ? bounds.X - gap - window.Width : bounds.Right + gap, bounds.Bottom - window.Height), window);
    }
}
