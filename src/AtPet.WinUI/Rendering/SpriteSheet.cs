using System.Collections.Immutable;
using AtPet.Core;
using AtPet.Core.Pets;
using Windows.Graphics.Imaging;

namespace AtPet.WinUI.Rendering;

/// <summary>One cell at its final size, premultiplied BGRA.</summary>
internal sealed class SpriteFrame(byte[] pixels, PixelSize size)
{
    ImmutableArray<PixelRect> outline;
    int outlineTolerance;

    public byte[] Pixels => pixels;
    public PixelSize Size => size;
    public int BottomInset { get; } = Silhouette.BottomInset(pixels, size);

    public ImmutableArray<PixelRect> Outline(int tolerance)
    {
        if (outline.IsDefault || outlineTolerance != tolerance)
        {
            outline = Silhouette.Trace(pixels, size, tolerance);
            outlineTolerance = tolerance;
        }
        return outline;
    }
}

/// <summary>
/// A decoded sheet, shared by every view that shows it and collected once none does. UI thread only.
/// </summary>
internal sealed class SpriteSheet
{
    const int FrameCacheBytes = 32 * 1024 * 1024;

    // The time and length tell a replaced file apart from the one that is still on screen.
    readonly record struct Source(string Path, DateTime Written, long Length, PixelSize Size);
    readonly record struct FrameKey(PixelRect Cell, PixelSize Size, bool Mirrored);

    static readonly Dictionary<Source, WeakReference<SpriteSheet>> Loaded = [];
    static readonly Dictionary<Source, Task<SpriteSheet>> Loading = [];

    readonly byte[] pixels;
    readonly int width;
    readonly Dictionary<FrameKey, SpriteFrame> frames = [];
    int frameBytes;

    SpriteSheet(byte[] pixels, int width) => (this.pixels, this.width) = (pixels, width);

    /// <summary>Fails with an exception when the file is gone or Windows has no decoder for it.</summary>
    public static async Task<SpriteSheet> LoadAsync(PetDefinition pet)
    {
        var file = new FileInfo(pet.SheetPath);
        var source = new Source(file.FullName, file.LastWriteTimeUtc, file.Length, pet.Sheet);
        if (Loaded.TryGetValue(source, out var known) && known.TryGetTarget(out var sheet)) return sheet;
        if (Loading.TryGetValue(source, out var pending)) return await pending;

        var decoding = Task.Run(() => DecodeAsync(source));
        Loading.Add(source, decoding);
        try
        {
            sheet = await decoding;
        }
        finally
        {
            Loading.Remove(source);
        }
        foreach (var unused in Loaded.Where(entry => !entry.Value.TryGetTarget(out _)).Select(entry => entry.Key).ToArray())
            Loaded.Remove(unused);
        Loaded[source] = new(sheet);
        return sheet;
    }

    public SpriteFrame Frame(PixelRect cell, PixelSize size, bool mirrored)
    {
        var key = new FrameKey(cell, size, mirrored);
        if (frames.TryGetValue(key, out var frame)) return frame;
        frame = new(SpriteScaler.Scale(pixels, width, cell, size, mirrored), size);
        if (frameBytes + frame.Pixels.Length > FrameCacheBytes)
        {
            frames.Clear();
            frameBytes = 0;
        }
        frames.Add(key, frame);
        frameBytes += frame.Pixels.Length;
        return frame;
    }

    static async Task<SpriteSheet> DecodeAsync(Source source)
    {
        // Decoding from memory keeps the file free to be replaced or deleted.
        var file = new MemoryStream(await File.ReadAllBytesAsync(source.Path));
        var decoder = await BitmapDecoder.CreateAsync(file.AsRandomAccessStream());
        if (decoder.PixelWidth != source.Size.Width || decoder.PixelHeight != source.Size.Height)
            throw new InvalidDataException($"The sheet is {decoder.PixelWidth} x {decoder.PixelHeight} pixels, not {source.Size.Width} x {source.Size.Height}.");
        var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
            new BitmapTransform(), ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        byte[] pixels = data.DetachPixelData();
        // The PNG decoder answers damaged data with transparent pixels instead of an error.
        if (!pixels.ContainsAnyExcept((byte)0)) throw new InvalidDataException("The sheet has no visible pixels.");
        return new(pixels, source.Size.Width);
    }
}
