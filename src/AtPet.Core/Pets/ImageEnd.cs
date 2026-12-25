using System.Buffers.Binary;

namespace AtPet.Core.Pets;

/// <summary>
/// Recognizes files that were cut off, without decoding them. Windows draws the part that is left of a PNG, GIF or
/// JPEG and does not report that anything is missing.
/// </summary>
internal static class ImageEnd
{
    /// <param name="image">Must be seekable, with a header that <see cref="ImageHeader"/> accepts.</param>
    public static bool IsThere(Stream image, string extension) => extension switch
    {
        ".png" => HasLastChunk(image),
        ".webp" => HasRiffSize(image),
        ".gif" => HasFirstPicture(image),
        ".jpg" => HasEndMarker(image),
        // Windows refuses a BMP that is cut off.
        _ => true
    };

    static bool HasLastChunk(Stream png)
    {
        Span<byte> chunk = stackalloc byte[8];
        png.Position = 8;
        while (png.ReadAtLeast(chunk, chunk.Length, throwOnEndOfStream: false) == chunk.Length)
        {
            // A checksum follows the data.
            long end = png.Position + BinaryPrimitives.ReadUInt32BigEndian(chunk) + 4;
            if (end > png.Length) return false;
            if (chunk[4..].SequenceEqual("IEND"u8)) return true;
            png.Position = end;
        }
        return false;
    }

    static bool HasRiffSize(Stream webP)
    {
        Span<byte> size = stackalloc byte[4];
        webP.Position = 4;
        webP.ReadExactly(size);
        return webP.Length >= webP.Position + BinaryPrimitives.ReadUInt32LittleEndian(size);
    }

    /// <summary>Later pictures of an animation are never shown, and some programs forget the end mark.</summary>
    static bool HasFirstPicture(Stream gif)
    {
        const int Extension = 0x21, Picture = 0x2C;
        gif.Position = 10;
        int flags = gif.ReadByte();
        gif.Position = 13 + ColorTable(flags);
        while (true)
        {
            int block = gif.ReadByte();
            if (block == Extension) gif.Position++;
            else if (block == Picture)
            {
                gif.Position += 8;
                flags = gif.ReadByte();
                gif.Position += ColorTable(flags) + 1;
            }
            else return false;

            int length;
            while ((length = gif.ReadByte()) > 0) gif.Position += length;
            if (length < 0) return false;
            if (block == Picture) return true;
        }

        static int ColorTable(int flags) => (flags & 0x80) == 0 ? 0 : 3 << (flags & 7) + 1;
    }

    /// <summary>
    /// The marker cannot be part of the picture data. An embedded preview ends with one as well, so only the last
    /// bytes count. There may be others after it, because some programs add their own data.
    /// </summary>
    static bool HasEndMarker(Stream jpeg)
    {
        Span<byte> buffer = stackalloc byte[1024];
        jpeg.Position = Math.Max(0, jpeg.Length - buffer.Length);
        return buffer[..jpeg.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false)].IndexOf<byte>([0xFF, 0xD9]) >= 0;
    }
}
