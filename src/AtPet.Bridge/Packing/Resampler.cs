namespace AtPet.Bridge.Packing;

internal static class Resampler
{
    const int LanczosRadius = 3;

    /// <summary>The source pixels that make up one target pixel, in one direction.</summary>
    readonly record struct Window(int Start, float[] Weights);

    /// <summary>Keeps hard edges, for pixel art.</summary>
    public static RgbaImage Nearest(RgbaImage source, int width, int height)
    {
        var target = new RgbaImage(width, height);
        for (int y = 0; y < height; y++)
        {
            var from = source.Row((int)((2L * y + 1) * source.Height / (2 * height)));
            for (int x = 0; x < width; x++)
                from.Slice((int)((2L * x + 1) * source.Width / (2 * width)) * 4, 4).CopyTo(target.Row(y)[(x * 4)..]);
        }
        return target;
    }

    /// <summary>
    /// Lanczos on colours multiplied by alpha, so that the invisible colour of transparent pixels does not
    /// bleed into the outline.
    /// </summary>
    public static RgbaImage Lanczos(RgbaImage source, int width, int height)
    {
        var columns = CreateWindows(source.Width, width);
        float[] narrowed = new float[width * source.Height * 4];
        float[] premultiplied = new float[source.Width * 4];
        for (int y = 0; y < source.Height; y++)
        {
            Premultiply(source.Row(y), premultiplied);
            for (int x = 0; x < width; x++)
                Accumulate(premultiplied, columns[x].Start * 4, 4, columns[x].Weights, narrowed.AsSpan((y * width + x) * 4, 4));
        }

        var rows = CreateWindows(source.Height, height);
        var target = new RgbaImage(width, height);
        Span<float> pixel = stackalloc float[4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                pixel.Clear();
                Accumulate(narrowed, (rows[y].Start * width + x) * 4, width * 4, rows[y].Weights, pixel);
                Unpremultiply(pixel, target.Row(y).Slice(x * 4, 4));
            }
        }
        return target;
    }

    static Window[] CreateWindows(int sourceLength, int targetLength)
    {
        double scale = (double)sourceLength / targetLength;
        double stretch = Math.Max(scale, 1); // a wider kernel averages all source pixels when shrinking
        double radius = LanczosRadius * stretch;
        var windows = new Window[targetLength];
        for (int index = 0; index < targetLength; index++)
        {
            double center = (index + 0.5) * scale;
            int start = Math.Max(0, (int)Math.Round(center - radius));
            int end = Math.Min(sourceLength, (int)Math.Round(center + radius));
            double[] weights = [.. Enumerable.Range(start, end - start).Select(position => Kernel((position + 0.5 - center) / stretch))];
            double sum = weights.Sum();
            windows[index] = new(start, [.. weights.Select(weight => (float)(weight / sum))]);
        }
        return windows;

        static double Kernel(double x) => Math.Abs(x) < LanczosRadius ? Sinc(x) * Sinc(x / LanczosRadius) : 0;
        static double Sinc(double x) => x == 0 ? 1 : Math.Sin(Math.PI * x) / (Math.PI * x);
    }

    static void Accumulate(ReadOnlySpan<float> source, int offset, int step, ReadOnlySpan<float> weights, Span<float> pixel)
    {
        foreach (float weight in weights)
        {
            for (int channel = 0; channel < 4; channel++) pixel[channel] += source[offset + channel] * weight;
            offset += step;
        }
    }

    static void Premultiply(ReadOnlySpan<byte> row, Span<float> output)
    {
        for (int i = 0; i < row.Length; i += 4)
        {
            float alpha = row[i + 3];
            for (int channel = 0; channel < 3; channel++) output[i + channel] = row[i + channel] * alpha / 255;
            output[i + 3] = alpha;
        }
    }

    static void Unpremultiply(ReadOnlySpan<float> pixel, Span<byte> output)
    {
        byte alpha = ToByte(pixel[3]);
        output[3] = alpha;
        if (alpha == 0) return;
        for (int channel = 0; channel < 3; channel++) output[channel] = ToByte(pixel[channel] * 255 / pixel[3]);
    }

    static byte ToByte(float value) => (byte)Math.Clamp(MathF.Round(value), 0, 255);
}
