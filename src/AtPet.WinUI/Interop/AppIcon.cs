using Icon = System.Drawing.Icon;

namespace AtPet.WinUI.Interop;

internal static class AppIcon
{
    /// <param name="size">In device-independent pixels.</param>
    public static Icon Load(int size)
    {
        int pixels = (int)Math.Round(size * new DisplayMap().Primary.Scale);
        return new(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"), pixels, pixels);
    }
}
