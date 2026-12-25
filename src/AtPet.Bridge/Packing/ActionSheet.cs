namespace AtPet.Bridge.Packing;

/// <summary>Cuts one generated picture, four poses in a 2x2 grid, into animation frames.</summary>
internal static class ActionSheet
{
    public const int FrameCount = 4;
    const long MaximumFileSize = 64 << 20;
    /// <summary>A frame whose strongest pixel is weaker than this looks empty on a desktop.</summary>
    const int VisibleAlpha = 64;

    /// <exception cref="InvalidDataException">The picture would not make a clean animation.</exception>
    public static RgbaImage[] Split(string file, int side, bool pixelArt)
    {
        try
        {
            if (new FileInfo(file).Length > MaximumFileSize) throw new InvalidDataException("the file is larger than 64 MiB");
            var sheet = PngReader.Read(File.ReadAllBytes(file));
            if (sheet.Width != sheet.Height || sheet.Width % 2 != 0) throw new InvalidDataException("expected an even square PNG with a 2x2 grid");
            int half = sheet.Width / 2;
            RgbaImage[] frames = [.. Enumerable.Range(0, FrameCount).Select(index =>
                Scale(sheet.Crop(index % 2 * half, index / 2 * half, half, half), index + 1, side, pixelArt))];
            if (frames.All(frame => frame.Pixels.AsSpan().SequenceEqual(frames[0].Pixels)))
                throw new InvalidDataException("all four frames are identical");
            return frames;
        }
        catch (InvalidDataException problem)
        {
            throw new InvalidDataException($"{file}: {problem.Message}", problem);
        }
    }

    static RgbaImage Scale(RgbaImage frame, int number, int side, bool pixelArt)
    {
        var (strongest, touchesEdge) = Inspect(frame);
        if (strongest < VisibleAlpha) throw new InvalidDataException($"frame {number} is empty or nearly invisible");
        if (touchesEdge) throw new InvalidDataException($"frame {number} has an opaque background or artwork that touches the edge");
        var scaled = pixelArt ? Resampler.Nearest(frame, side, side) : Resampler.Lanczos(frame, side, side);
        return Inspect(scaled).Strongest > 0 ? scaled : throw new InvalidDataException($"frame {number} disappeared after resizing");
    }

    static (int Strongest, bool TouchesEdge) Inspect(RgbaImage frame)
    {
        int strongest = 0;
        bool touchesEdge = false;
        for (int y = 0; y < frame.Height; y++)
        {
            var row = frame.Row(y);
            for (int x = 0; x < frame.Width; x++)
            {
                byte alpha = row[x * 4 + 3];
                strongest = Math.Max(strongest, alpha);
                touchesEdge |= alpha != 0 && (x == 0 || y == 0 || x == frame.Width - 1 || y == frame.Height - 1);
            }
        }
        return (strongest, touchesEdge);
    }
}
