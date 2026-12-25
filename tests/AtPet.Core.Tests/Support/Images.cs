using System.Buffers.Binary;

namespace AtPet.Core.Tests.Support;

/// <summary>Just enough bytes of each format to carry a size and an end.</summary>
internal static class Images
{
    public static byte[] Png(int width, int height)
    {
        byte[] image = [0x89, .. "PNG"u8, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, .. "IHDR"u8, .. new byte[17],
            0, 0, 0, 5, .. "IDAT"u8, .. new byte[9], 0, 0, 0, 0, .. "IEND"u8, 0xAE, 0x42, 0x60, 0x82];
        BinaryPrimitives.WriteInt32BigEndian(image.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(image.AsSpan(20), height);
        return image;
    }

    /// <summary>With a color table, a comment and one picture, which has a color table of its own.</summary>
    public static byte[] Gif(int width, int height) =>
    [
        .. "GIF89a"u8, .. Little(width, 2), .. Little(height, 2), 0x81, 0, 0, .. new byte[12],
        0x21, 0xFE, 2, 0x2C, 0x3B, 0,
        0x2C, 0, 0, 0, 0, .. Little(width, 2), .. Little(height, 2), 0x80, .. new byte[6], 2, 3, 1, 2, 3, 1, 1, 0
    ];

    public static byte[] Bmp(int width, int height, int headerSize = 40)
    {
        int bytes = headerSize == 12 ? 2 : 4;
        return [.. "BM"u8, .. new byte[12], .. Little(headerSize, 4), .. Little(width, bytes), .. Little(height, bytes), .. new byte[20]];
    }

    public static byte[] Jpeg(int width, int height, byte frame = 0xC0, int metadata = 40) =>
    [
        0xFF, 0xD8,
        0xFF, 0xE1, .. Big(metadata + 2), .. Enumerable.Repeat((byte)0xC0, metadata),
        0xFF, 0xFF, 0xC4, .. Big(4), 0, 0,
        0xFF, frame, .. Big(17), 8, .. Big(height), .. Big(width), .. new byte[12],
        0xFF, 0xDA, .. Big(2), 1, 2, 3, 0xFF, 0xD9
    ];

    public static byte[] WebPLossy(int width, int height) =>
        WebP("VP8 "u8, [0x30, 1, 0, 0x9D, 0x01, 0x2A, .. Little(width | 1 << 14, 2), .. Little(height | 2 << 14, 2), 0, 0]);

    public static byte[] WebPLossless(int width, int height) =>
        WebP("VP8L"u8, [0x2F, .. Little(width - 1 | height - 1 << 14 | 1 << 28, 4), 0, 0, 0]);

    public static byte[] WebPExtended(int width, int height) =>
        WebP("VP8X"u8, [0x12, 0, 0, 0, .. Little(width - 1, 3), .. Little(height - 1, 3)]);

    static byte[] WebP(ReadOnlySpan<byte> kind, byte[] data) =>
        [.. "RIFF"u8, .. Little(data.Length + 12, 4), .. "WEBP"u8, .. kind, .. Little(data.Length, 4), .. data];

    static byte[] Little(int value, int bytes) => [.. Enumerable.Range(0, bytes).Select(index => (byte)(value >> 8 * index))];
    static byte[] Big(int value) => [(byte)(value >> 8), (byte)value];
}
