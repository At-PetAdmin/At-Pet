using System.Buffers;
using System.Numerics;
using AtPet.Core;

namespace AtPet.WinUI.Rendering;

/// <summary>
/// Resamples one cell of a sheet to an exact size in physical pixels. Unlike a GPU brush it cannot pick up
/// colour from neighbouring cells, stays sharp when enlarged and does not alias when a large cell shrinks.
/// </summary>
internal static class SpriteScaler
{
    /// <summary>Both images are premultiplied BGRA.</summary>
    public static byte[] Scale(ReadOnlySpan<byte> sheet, int sheetWidth, PixelRect cell, PixelSize target, bool mirrored)
    {
        var across = Filter.Create(cell.Width, target.Width);
        var down = Filter.Create(cell.Height, target.Height);
        var source = ArrayPool<Vector4>.Shared.Rent(cell.Width);
        var rows = ArrayPool<Vector4>.Shared.Rent(target.Width * cell.Height);
        try
        {
            for (int y = 0; y < cell.Height; y++)
            {
                var line = sheet.Slice(((cell.Y + y) * sheetWidth + cell.X) * 4, cell.Width * 4);
                for (int x = 0; x < cell.Width; x++)
                    source[mirrored ? cell.Width - 1 - x : x] = new(line[x * 4], line[x * 4 + 1], line[x * 4 + 2], line[x * 4 + 3]);
                for (int x = 0; x < target.Width; x++)
                    rows[y * target.Width + x] = across.Apply(x, source, 0, 1);
            }

            var result = new byte[target.Width * target.Height * 4];
            for (int y = 0, at = 0; y < target.Height; y++)
            {
                for (int x = 0; x < target.Width; x++, at += 4)
                {
                    var color = down.Apply(y, rows, x, target.Width);
                    float alpha = Math.Clamp(color.W, 0, 255);
                    color = Vector4.Clamp(color, Vector4.Zero, new(alpha)) + new Vector4(0.5f);
                    result[at] = (byte)color.X;
                    result[at + 1] = (byte)color.Y;
                    result[at + 2] = (byte)color.Z;
                    result[at + 3] = (byte)color.W;
                }
            }
            return result;
        }
        finally
        {
            ArrayPool<Vector4>.Shared.Return(source);
            ArrayPool<Vector4>.Shared.Return(rows);
        }
    }

    /// <summary>For every target pixel, which source pixels contribute and how much.</summary>
    readonly record struct Filter(int[] First, float[] Weights, int Taps)
    {
        public static Filter Create(int from, int to)
        {
            double ratio = (double)from / to;
            double stretch = Math.Max(1, ratio);
            int taps = Math.Min(from, (int)Math.Ceiling(4 * stretch) + 1);
            var first = new int[to];
            var weights = new float[to * taps];
            for (int i = 0; i < to; i++)
            {
                double centre = (i + 0.5) * ratio - 0.5;
                first[i] = Math.Clamp((int)Math.Ceiling(centre - 2 * stretch), 0, from - taps);
                var own = weights.AsSpan(i * taps, taps);
                for (int tap = 0; tap < taps; tap++) own[tap] = CatmullRom((first[i] + tap - centre) / stretch);
                float total = 0;
                foreach (float weight in own) total += weight;
                for (int tap = 0; tap < taps; tap++) own[tap] /= total;
            }
            return new(first, weights, taps);
        }

        public Vector4 Apply(int target, ReadOnlySpan<Vector4> pixels, int offset, int step)
        {
            var sum = Vector4.Zero;
            int at = offset + First[target] * step;
            foreach (float weight in Weights.AsSpan(target * Taps, Taps))
            {
                sum += pixels[at] * weight;
                at += step;
            }
            return sum;
        }

        static float CatmullRom(double distance)
        {
            double x = Math.Abs(distance);
            return (float)(x < 1 ? (1.5 * x - 2.5) * x * x + 1 : x < 2 ? ((-0.5 * x + 2.5) * x - 4) * x + 2 : 0);
        }
    }
}
