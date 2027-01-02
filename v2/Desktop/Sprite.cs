using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SkiaSharp;

namespace AtPet.Desktop;

internal sealed class Sprite : Control
{
    private Bitmap? atlas;
    private Rect source;
    private bool mirror;

    internal static (int, int) Dimensions(string file)
    {
        using var stream = File.OpenRead(file);
        using var codec = SKCodec.Create(stream) ?? throw new InvalidDataException("Unknown image format");
        return (codec.Info.Width, codec.Info.Height);
    }

    // The original still has a large transparent margin above the character.
    // Use the same viewport for sizing, portraits and both renderers.
    internal static PixelRect Viewport(string id, int width, int height) =>
        (id, width, height) == (PetLibrary.ClawdId, 2750, 1850)
            ? new PixelRect(540, 950, 1600, 900)
            : new PixelRect(0, 0, width, height);

    internal static Rect FrameSource(Bitmap sheet, Pet pet, int index)
    {
        int columns = sheet.PixelSize.Width / pet.Width;
        var view = Viewport(pet.Id, pet.Width, pet.Height);
        double x = sheet.Size.Width / sheet.PixelSize.Width;
        double y = sheet.Size.Height / sheet.PixelSize.Height;
        return new Rect((index % columns * pet.Width + view.X) * x, (index / columns * pet.Height + view.Y) * y,
            view.Width * x, view.Height * y);
    }

    public void ShowFrame(Bitmap sheet, Pet pet, int index, bool flip)
    {
        var crop = FrameSource(sheet, pet, index);
        if (atlas == sheet && mirror == flip && source == crop) return;
        atlas = sheet;
        mirror = flip;
        source = crop;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (atlas == null) return;
        double scale = Math.Min(Bounds.Width / source.Width, Bounds.Height / source.Height);
        var size = source.Size * scale;
        var target = new Rect((Bounds.Width - size.Width) / 2, Bounds.Height - size.Height, size.Width, size.Height);
        using var transform = context.PushTransform(mirror
            ? new Matrix(-1, 0, 0, 1, Bounds.Width, 0) : Matrix.Identity);
        context.DrawImage(atlas, source, target);
    }
}
