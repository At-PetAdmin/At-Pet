using System.Buffers.Binary;
using System.IO.Compression;

namespace AtPet.Bridge.Packing;

/// <summary>Writes 8 bit RGBA files.</summary>
internal static class PngWriter
{
    const int FilterCount = 5;

    public static void Write(Stream output, RgbaImage image)
    {
        output.Write(PngFormat.Signature);
        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, image.Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), image.Height);
        (header[8], header[9]) = (8, 6);
        WriteChunk(output, "IHDR"u8, header);

        using var compressed = new MemoryStream();
        using (var data = new ZLibStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            byte[] blank = new byte[image.Width * 4], candidate = new byte[blank.Length + 1], best = new byte[candidate.Length];
            for (int y = 0; y < image.Height; y++)
            {
                long bestCost = long.MaxValue;
                for (byte filter = 0; filter < FilterCount; filter++)
                {
                    long cost = Filter(filter, image.Row(y), y == 0 ? blank : image.Row(y - 1), candidate);
                    if (cost >= bestCost) continue;
                    bestCost = cost;
                    (best, candidate) = (candidate, best);
                }
                data.Write(best);
            }
        }
        WriteChunk(output, "IDAT"u8, compressed.GetBuffer().AsSpan(0, (int)compressed.Length));
        WriteChunk(output, "IEND"u8, []);
    }

    /// <returns>The sum of the differences, a good guess at how badly the row will compress.</returns>
    static long Filter(byte filter, ReadOnlySpan<byte> row, ReadOnlySpan<byte> above, Span<byte> output)
    {
        output[0] = filter;
        long cost = 0;
        for (int i = 0; i < row.Length; i++)
        {
            byte left = i < 4 ? (byte)0 : row[i - 4], diagonal = i < 4 ? (byte)0 : above[i - 4];
            byte difference = (byte)(row[i] - filter switch
            {
                1 => left,
                2 => above[i],
                3 => left + above[i] >> 1,
                4 => PngFormat.Predict(left, above[i], diagonal),
                _ => 0
            });
            output[i + 1] = difference;
            cost += Math.Abs((int)(sbyte)difference);
        }
        return cost;
    }

    static void WriteChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> content)
    {
        byte[] chunk = new byte[content.Length + 12];
        BinaryPrimitives.WriteInt32BigEndian(chunk, content.Length);
        type.CopyTo(chunk.AsSpan(4));
        content.CopyTo(chunk.AsSpan(8));
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(content.Length + 8), PngFormat.Checksum(chunk.AsSpan(4, content.Length + 4)));
        output.Write(chunk);
    }
}
