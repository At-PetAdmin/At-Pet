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

    public void ShowFrame(Bitmap sheet, Pet pet, int index, bool flip)
    {
        int columns = sheet.PixelSize.Width / pet.Width;
        double width = sheet.Size.Width * pet.Width / sheet.PixelSize.Width;
        double height = sheet.Size.Height * pet.Height / sheet.PixelSize.Height;
        var crop = new Rect(index % columns * width, index / columns * height, width, height);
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
