using System.Buffers.Binary;

namespace AtPet.Core.Pets;

/// <summary>Format and size of an image, read from its first bytes without decoding any pixels.</summary>
internal readonly record struct ImageHeader(string Extension, PixelSize Size)
{
    /// <summary>Null when the image is damaged or not PNG, JPEG, GIF, BMP or WebP.</summary>
    /// <param name="stream">Must be seekable.</param>
    public static ImageHeader? Read(Stream stream)
    {
        Span<byte> buffer = stackalloc byte[30];
        ReadOnlySpan<byte> head = buffer[..stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false)];
        var (extension, size) = head switch
        {
            [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, ..] => (".png", ReadPng(head)),
            [0xFF, 0xD8, 0xFF, ..] => (".jpg", ReadJpeg(stream)),
            [(byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'7' or (byte)'9', (byte)'a', ..] => (".gif", ReadGif(head)),
            [(byte)'B', (byte)'M', ..] => (".bmp", ReadBmp(head)),
            [(byte)'R', (byte)'I', (byte)'F', (byte)'F', _, _, _, _, (byte)'W', (byte)'E', (byte)'B', (byte)'P', ..]
                => (".webp", ReadWebP(head)),
            _ => ("", null)
        };
        return size is { Width: > 0, Height: > 0 } valid ? new ImageHeader(extension, valid) : null;
    }

    static PixelSize? ReadPng(ReadOnlySpan<byte> head) =>
        head.Length >= 24 && head[12..16].SequenceEqual("IHDR"u8)
            ? new(BinaryPrimitives.ReadInt32BigEndian(head[16..]), BinaryPrimitives.ReadInt32BigEndian(head[20..])) : null;

    static PixelSize? ReadGif(ReadOnlySpan<byte> head) =>
        head.Length >= 10 ? new(UInt16(head[6..]), UInt16(head[8..])) : null;

    static PixelSize? ReadBmp(ReadOnlySpan<byte> head)
    {
        if (head.Length < 26) return null;
        int headerSize = BinaryPrimitives.ReadInt32LittleEndian(head[14..]);
        if (headerSize == 12) return new(UInt16(head[18..]), UInt16(head[20..]));
        if (headerSize < 40) return null;
        // A negative height means the rows are stored top down.
        int height = BinaryPrimitives.ReadInt32LittleEndian(head[22..]);
        return new(BinaryPrimitives.ReadInt32LittleEndian(head[18..]), height == int.MinValue ? 0 : Math.Abs(height));
    }

    static PixelSize? ReadWebP(ReadOnlySpan<byte> head)
    {
        if (head.Length < 25) return null;
        var data = head[20..];
        switch (head[12..16])
        {
            case [(byte)'V', (byte)'P', (byte)'8', (byte)' ']:
                // Lossy: a key frame tag, its start code, then two 14 bit sizes with scaling hints above them.
                return data.Length >= 10 && (data[0] & 1) == 0 && data[3..6].SequenceEqual<byte>([0x9D, 0x01, 0x2A])
                    ? new(UInt16(data[6..]) & 0x3FFF, UInt16(data[8..]) & 0x3FFF) : null;
            case [(byte)'V', (byte)'P', (byte)'8', (byte)'L']:
                // Lossless: a signature, two 14 bit sizes minus one, an alpha hint and a version that must be 0.
                uint bits = BinaryPrimitives.ReadUInt32LittleEndian(data[1..]);
                return data[0] == 0x2F && bits >> 29 == 0
                    ? new((int)(bits & 0x3FFF) + 1, (int)(bits >> 14 & 0x3FFF) + 1) : null;
            case [(byte)'V', (byte)'P', (byte)'8', (byte)'X']:
                // Extended: flags, then the canvas size minus one in 24 bits each.
                return data.Length >= 10 ? new(UInt24(data[4..]) + 1, UInt24(data[7..]) + 1) : null;
            default:
                return null;
        }
    }

    /// <summary>Walks the segments up to the frame header, which may follow large metadata.</summary>
    static PixelSize? ReadJpeg(Stream stream)
    {
        stream.Position = 2;
        Span<byte> segment = stackalloc byte[7];
        while (true)
        {
            if (stream.ReadByte() != 0xFF) return null;
            int marker;
            do marker = stream.ReadByte(); while (marker == 0xFF);
            if (marker is 0x01 or >= 0xD0 and <= 0xD7) continue;
            // End of file, start of scan or end of image: there is no size to find any more.
            if (marker is <= 0 or 0xD8 or 0xD9 or 0xDA) return null;

            if (stream.ReadAtLeast(segment[..2], 2, throwOnEndOfStream: false) < 2) return null;
            int length = BinaryPrimitives.ReadUInt16BigEndian(segment);
            if (length < 2) return null;
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                if (length < 7 || stream.ReadAtLeast(segment[2..], 5, throwOnEndOfStream: false) < 5) return null;
                return new(BinaryPrimitives.ReadUInt16BigEndian(segment[5..]), BinaryPrimitives.ReadUInt16BigEndian(segment[3..]));
            }
            stream.Seek(length - 2, SeekOrigin.Current);
        }
    }

    static int UInt16(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadUInt16LittleEndian(bytes);
    static int UInt24(ReadOnlySpan<byte> bytes) => bytes[0] | bytes[1] << 8 | bytes[2] << 16;
}
