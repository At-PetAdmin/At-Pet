namespace AtPet.Bridge.Packing;

/// <summary>Eight bits per channel, colours not multiplied by alpha, rows from top to bottom.</summary>
internal sealed class RgbaImage(int width, int height)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public byte[] Pixels { get; } = new byte[width * height * 4];

    public Span<byte> Row(int y) => Pixels.AsSpan(y * Width * 4, Width * 4);

    public RgbaImage Crop(int x, int y, int width, int height)
    {
        var part = new RgbaImage(width, height);
        for (int row = 0; row < height; row++) Row(y + row).Slice(x * 4, width * 4).CopyTo(part.Row(row));
        return part;
    }

    public void Paste(RgbaImage part, int x, int y)
    {
        for (int row = 0; row < part.Height; row++) part.Row(row).CopyTo(Row(y + row)[(x * 4)..]);
    }

    public RgbaImage Mirror()
    {
        var mirrored = new RgbaImage(Width, Height);
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++) Row(y).Slice(x * 4, 4).CopyTo(mirrored.Row(y)[((Width - 1 - x) * 4)..]);
        }
        return mirrored;
    }
}
