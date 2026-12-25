using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using AtPet.Bridge.Packing;

namespace AtPet.Bridge.Tests.Packing;

public sealed class PngReaderTests
{
    const int Gray = 0, Rgb = 2, Palette = 3, GrayAlpha = 4, Rgba = 6;
    static readonly int[][] Adam7 = [[0, 0, 8, 8], [4, 0, 8, 8], [0, 4, 4, 8], [2, 0, 4, 4], [0, 2, 2, 4], [1, 0, 2, 2], [0, 1, 1, 2]];

    static int ChannelsOf(int color) => color switch { Rgb => 3, GrayAlpha => 2, Rgba => 4, _ => 1 };

    /// <summary>An arbitrary but repeatable sample of the full range.</summary>
    static int Sample(int x, int y, int channel, int depth) => (x * 7919 + y * 104729 + channel * 1299709 + 13) * 31 >> 3 & (1 << depth) - 1;

    static byte[] Chunk(string type, params ReadOnlySpan<byte> content)
    {
        byte[] chunk = [0, 0, 0, 0, .. Encoding.ASCII.GetBytes(type), .. content, 0, 0, 0, 0];
        BinaryPrimitives.WriteInt32BigEndian(chunk, content.Length);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(^4..), PngFormat.Checksum(chunk.AsSpan(4..^4)));
        return chunk;
    }

    static byte[] Header(int width, int height, int depth, int color, int interlaced = 0)
    {
        byte[] content = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(content, width);
        BinaryPrimitives.WriteInt32BigEndian(content.AsSpan(4), height);
        (content[8], content[9], content[12]) = ((byte)depth, (byte)color, (byte)interlaced);
        return Chunk("IHDR", content);
    }

    static byte[] Compress(byte[] raw)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Fastest)) zlib.Write(raw);
        return output.ToArray();
    }

    /// <summary>Uses all five row filters in turn, and two IDAT chunks.</summary>
    static byte[] Encode(int width, int height, int depth, int color, bool interlaced, params byte[][] extraChunks)
    {
        int channels = ChannelsOf(color), pixel = Math.Max(1, channels * depth / 8);
        List<byte> raw = [];
        foreach (int[] pass in interlaced ? Adam7 : [[0, 0, 1, 1]])
        {
            int[] columns = [.. Enumerable.Range(0, width).Where(x => x >= pass[0] && (x - pass[0]) % pass[2] == 0)];
            int[] lines = [.. Enumerable.Range(0, height).Where(y => y >= pass[1] && (y - pass[1]) % pass[3] == 0)];
            if (columns.Length == 0) continue;
            byte[] above = new byte[(columns.Length * channels * depth + 7) / 8];
            foreach (int y in lines)
            {
                byte[] row = new byte[above.Length];
                foreach (var (index, value) in columns.SelectMany(x => Enumerable.Range(0, channels).Select(channel => Sample(x, y, channel, depth))).Index())
                {
                    if (depth == 16) BinaryPrimitives.WriteUInt16BigEndian(row.AsSpan(index * 2), (ushort)value);
                    else row[index * depth / 8] |= (byte)(value << 8 - depth - index * depth % 8);
                }
                int filter = y % 5;
                raw.Add((byte)filter);
                for (int i = 0; i < row.Length; i++)
                {
                    byte left = i < pixel ? (byte)0 : row[i - pixel], diagonal = i < pixel ? (byte)0 : above[i - pixel];
                    raw.Add((byte)(row[i] - filter switch { 1 => left, 2 => above[i], 3 => (left + above[i]) / 2, 4 => PngFormat.Predict(left, above[i], diagonal), _ => 0 }));
                }
                above = row;
            }
        }
        byte[] data = Compress([.. raw]);
        return [.. PngFormat.Signature, .. Header(width, height, depth, color, interlaced ? 1 : 0), .. extraChunks.SelectMany(chunk => chunk),
            .. Chunk("IDAT", data[..5]), .. Chunk("IDAT", data[5..]), .. Chunk("IEND")];
    }

    static byte[] PaletteChunk(int depth) => Chunk("PLTE", [.. Enumerable.Range(0, 1 << depth).SelectMany(entry => new[] { (byte)entry, (byte)(255 - entry), (byte)(entry * 3) })]);

    public static TheoryData<int, int, bool> Formats
    {
        get
        {
            var data = new TheoryData<int, int, bool>();
            foreach (var (color, depths) in new[] { (Gray, new[] { 1, 2, 4, 8, 16 }), (Rgb, [8, 16]), (Palette, [1, 2, 4, 8]), (GrayAlpha, [8, 16]), (Rgba, [8, 16]) })
            {
                foreach (int depth in depths)
                {
                    data.Add(color, depth, false);
                    data.Add(color, depth, true);
                }
            }
            return data;
        }
    }

    [Theory, MemberData(nameof(Formats))]
    public void Every_format_is_decoded(int color, int depth, bool interlaced)
    {
        const int Width = 13, Height = 11;
        var image = PngReader.Read(Encode(Width, Height, depth, color, interlaced, color == Palette ? [PaletteChunk(depth), Chunk("tRNS", [0, 100])] : []));
        Assert.Equal((Width, Height), (image.Width, image.Height));
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int[] raw = [.. Enumerable.Range(0, ChannelsOf(color)).Select(channel => Sample(x, y, channel, depth))];
                byte[] scaled = [.. raw.Select(sample => (byte)Math.Round(sample * 255.0 / ((1 << depth) - 1), MidpointRounding.AwayFromZero))];
                byte[] expected = color switch
                {
                    Gray => [scaled[0], scaled[0], scaled[0], 255],
                    GrayAlpha => [scaled[0], scaled[0], scaled[0], scaled[1]],
                    Rgb => [.. scaled, 255],
                    Palette => [(byte)raw[0], (byte)(255 - raw[0]), (byte)(raw[0] * 3), raw[0] switch { 0 => 0, 1 => 100, _ => 255 }],
                    _ => scaled
                };
                Assert.Equal(expected, image.Row(y).Slice(x * 4, 4).ToArray());
            }
        }
    }

    [Theory]
    [InlineData(Gray, 8)]
    [InlineData(Gray, 16)]
    [InlineData(Rgb, 8)]
    [InlineData(Rgb, 16)]
    public void One_colour_can_be_transparent(int color, int depth)
    {
        byte[] key = [.. Enumerable.Range(0, ChannelsOf(color)).SelectMany(channel =>
        {
            int sample = Sample(2, 1, channel, depth);
            return new[] { (byte)(sample >> 8), (byte)sample };
        })];
        var image = PngReader.Read(Encode(5, 5, depth, color, false, Chunk("tRNS", key)));
        Assert.Equal(0, image.Row(1)[2 * 4 + 3]);
        Assert.Equal(255, image.Row(0)[3]);
    }

    [Fact]
    public void The_checksum_is_the_one_from_the_specification() => Assert.Equal(0xAE426082, PngFormat.Checksum("IEND"u8));

    [Fact]
    public void Written_files_can_be_read_back()
    {
        var image = new RgbaImage(37, 23);
        new Random(5).NextBytes(image.Pixels);
        image.Row(4).Clear();
        image.Row(5).Fill(200);
        using var file = new MemoryStream();
        PngWriter.Write(file, image);
        Assert.Equal(image.Pixels, PngReader.Read(file.ToArray()).Pixels);
    }

    static byte[] File(params byte[][] chunks) => [.. PngFormat.Signature, .. chunks.SelectMany(chunk => chunk)];

    public static TheoryData<string, byte[]> Damaged
    {
        get
        {
            byte[] valid = Encode(4, 4, 8, Rgba, false), flipped = [.. valid], end = Chunk("IEND"), pixels = Compress(new byte[4 * 17]);
            flipped[^20] ^= 1;
            return new()
            {
                { "not a PNG", "GIF89a"u8.ToArray() },
                { "cut off", valid[..^3] },
                { "cut off", valid[..60] },
                { "damaged (checksum of IDAT)", flipped },
                { "no header", File(Chunk("IDAT", pixels), end) },
                { "limit is 8192", File(Header(8193, 4, 8, Rgba), end) },
                { "limit is 8192", File(Header(4, -1, 8, Rgba), end) },
                { "limit is 8192", File(Header(0, 4, 8, Rgba), end) },
                { "unknown format", File(Header(4, 4, 4, Rgba), end) },
                { "unknown format", File(Header(4, 4, 8, 5), end) },
                { "unknown format", File(Header(4, 4, 8, Rgba, 2), end) },
                { "animated", File(Header(4, 4, 8, Rgba), Chunk("acTL", [0, 0, 0, 2, 0, 0, 0, 0]), Chunk("IDAT", pixels), end) },
                { "unknown extension (ABCD)", File(Header(4, 4, 8, Rgba), Chunk("ABCD"), end) },
                { "invalid palette", File(Header(4, 4, 8, Palette), Chunk("IDAT", pixels), end) },
                { "outside its palette", Encode(4, 4, 8, Palette, false, Chunk("PLTE", [1, 2, 3])) },
                { "too little image data", File(Header(4, 40, 8, Rgba), Chunk("IDAT", pixels), end) },
                { "too little image data", File(Header(4, 4, 8, Rgba), end) },
                { "unknown row filter", File(Header(4, 4, 8, Rgba), Chunk("IDAT", Compress([9, .. new byte[4 * 17]])), end) },
                { "", File(Header(4, 4, 8, Rgba), Chunk("IDAT", [1, 2, 3, 4]), end) }
            };
        }
    }

    [Theory, MemberData(nameof(Damaged))]
    public void Damaged_files_are_refused_with_a_reason(string reason, byte[] file) =>
        Assert.Contains(reason, Assert.Throws<InvalidDataException>(() => PngReader.Read(file)).Message);

    [Fact]
    public void A_still_image_may_carry_an_animation_header() => Assert.Equal(4,
        PngReader.Read(Encode(4, 4, 8, Rgba, false, Chunk("acTL", [0, 0, 0, 1, 0, 0, 0, 0]), Chunk("tEXt", "a\0b"u8.ToArray()))).Width);
}
