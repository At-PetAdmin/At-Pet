using System.Collections.Immutable;
using AtPet.Core;

namespace AtPet.WinUI.Rendering;

/// <summary>Traces the visible part of an image as rectangles, ordered by row and then by column.</summary>
internal static class Silhouette
{
    // Fainter pixels cannot be seen. Some sheets contain stray ones far away from the pet.
    const byte Visible = 12;

    public static int BottomInset(ReadOnlySpan<byte> bgra, PixelSize size)
    {
        for (int i = bgra.Length - 1; i >= 0; i -= 4)
            if (bgra[i] >= Visible) return size.Height - 1 - i / 4 / size.Width;
        return 0;
    }

    /// <param name="tolerance">How far, in pixels, the outline extends beyond the last visible pixel.</param>
    public static ImmutableArray<PixelRect> Trace(ReadOnlySpan<byte> bgra, PixelSize size, int tolerance)
    {
        int block = Math.Max(1, tolerance / 2);
        int columns = (size.Width + block - 1) / block, rows = (size.Height + block - 1) / block;
        var seen = new bool[columns * rows];
        for (int y = 0; y < size.Height; y++)
        {
            var line = bgra.Slice(y * size.Width * 4, size.Width * 4);
            for (int x = 0; x < size.Width; x++)
                if (line[x * 4 + 3] >= Visible) seen[y / block * columns + x / block] = true;
        }

        var outline = ImmutableArray.CreateBuilder<PixelRect>();
        var covered = new bool[columns];
        for (int row = 0; row < rows; row++)
        {
            Array.Clear(covered);
            for (int near = Math.Max(0, row - 2); near <= Math.Min(rows - 1, row + 2); near++)
            {
                for (int column = 0; column < columns; column++)
                    if (seen[near * columns + column]) covered.AsSpan(Math.Max(0, column - 2)..Math.Min(columns, column + 3)).Fill(true);
            }
            for (int start = 0; start < columns; start++)
            {
                if (!covered[start]) continue;
                int end = Array.IndexOf(covered, false, start);
                if (end < 0) end = columns;
                int left = start * block, top = row * block;
                outline.Add(new(left, top, Math.Min(end * block, size.Width) - left, Math.Min(block, size.Height - top)));
                start = end;
            }
        }
        return outline.ToImmutable();
    }
}
