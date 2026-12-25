using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace AtPet.Bridge.Packing;

/// <summary>Decodes any still PNG: every colour type and bit depth, transparency, and Adam7 interlacing.</summary>
internal static class PngReader
{
    public const int MaximumSide = 8192;

    enum ColorType { Gray = 0, Rgb = 2, Palette = 3, GrayAlpha = 4, Rgba = 6 }

    readonly record struct Header(int Width, int Height, int BitDepth, ColorType Color, bool Interlaced)
    {
        public int Channels => Color switch { ColorType.Rgb => 3, ColorType.GrayAlpha => 2, ColorType.Rgba => 4, _ => 1 };
        public int BitsPerPixel => Channels * BitDepth;
    }

    /// <summary>Every <c>StepX</c>th pixel of every <c>StepY</c>th row, beginning at <c>X</c>, <c>Y</c>.</summary>
    readonly record struct Pass(int X, int Y, int StepX, int StepY);

    static readonly Pass[] Whole = [new(0, 0, 1, 1)];
    static readonly Pass[] Adam7 =
        [new(0, 0, 8, 8), new(4, 0, 8, 8), new(0, 4, 4, 8), new(2, 0, 4, 4), new(0, 2, 2, 4), new(1, 0, 2, 2), new(0, 1, 1, 2)];

    /// <exception cref="InvalidDataException">The file is not a PNG this reader accepts. The message says why.</exception>
    public static RgbaImage Read(ReadOnlySpan<byte> file)
    {
        if (!file.StartsWith(PngFormat.Signature)) throw new InvalidDataException("not a PNG file");
        var rest = file[PngFormat.Signature.Length..];
        Header? header = null;
        ReadOnlySpan<byte> palette = [], transparency = [];
        using var compressed = new MemoryStream();
        while (true)
        {
            if (rest.Length < 12 || BinaryPrimitives.ReadUInt32BigEndian(rest) > rest.Length - 12)
                throw new InvalidDataException("the PNG file is cut off");
            int length = BinaryPrimitives.ReadInt32BigEndian(rest);
            string type = Encoding.ASCII.GetString(rest.Slice(4, 4));
            if (PngFormat.Checksum(rest.Slice(4, length + 4)) != BinaryPrimitives.ReadUInt32BigEndian(rest[(length + 8)..]))
                throw new InvalidDataException($"the PNG file is damaged (checksum of {type})");
            var content = rest.Slice(8, length);
            rest = rest[(length + 12)..];

            if (header is null && type != "IHDR") throw new InvalidDataException("the PNG file has no header");
            switch (type)
            {
                case "IHDR": header = ReadHeader(content); break;
                case "PLTE": palette = content; break;
                case "tRNS": transparency = content; break;
                case "IDAT": compressed.Write(content); break;
                case "acTL" when length >= 4 && BinaryPrimitives.ReadUInt32BigEndian(content) > 1:
                    throw new InvalidDataException("the PNG file is animated");
                case "IEND":
                    compressed.Position = 0;
                    return Decode(header!.Value, palette, transparency, compressed);
                case [>= 'A' and <= 'Z', ..]:
                    throw new InvalidDataException($"the PNG file needs an unknown extension ({type})");
            }
        }
    }

    static Header ReadHeader(ReadOnlySpan<byte> content)
    {
        if (content.Length != 13) throw new InvalidDataException("the PNG header has the wrong size");
        uint width = BinaryPrimitives.ReadUInt32BigEndian(content), height = BinaryPrimitives.ReadUInt32BigEndian(content[4..]);
        if (width is 0 or > MaximumSide || height is 0 or > MaximumSide)
            throw new InvalidDataException($"the image is {width}x{height}, the limit is {MaximumSide} pixels a side");
        var (depth, color) = (content[8], (ColorType)content[9]);
        bool known = color switch
        {
            ColorType.Gray => depth is 1 or 2 or 4 or 8 or 16,
            ColorType.Palette => depth is 1 or 2 or 4 or 8,
            ColorType.Rgb or ColorType.GrayAlpha or ColorType.Rgba => depth is 8 or 16,
            _ => false
        };
        if (!known || content[10] != 0 || content[11] != 0 || content[12] > 1)
            throw new InvalidDataException("the PNG header describes an unknown format");
        return new((int)width, (int)height, depth, color, content[12] == 1);
    }

    static RgbaImage Decode(Header header, ReadOnlySpan<byte> palette, ReadOnlySpan<byte> transparency, Stream compressed)
    {
        var image = new RgbaImage(header.Width, header.Height);
        var converter = new PixelConverter(header, palette, transparency);
        using var data = new ZLibStream(compressed, CompressionMode.Decompress);
        try
        {
            foreach (var pass in header.Interlaced ? Adam7 : Whole)
            {
                int width = (header.Width - pass.X + pass.StepX - 1) / pass.StepX;
                int height = (header.Height - pass.Y + pass.StepY - 1) / pass.StepY;
                if (width == 0) continue; // a pass without columns has no filter bytes either
                byte[] row = new byte[(width * header.BitsPerPixel + 7) / 8], above = new byte[row.Length];
                for (int y = 0; y < height; y++)
                {
                    int filter = data.ReadByte();
                    data.ReadExactly(row);
                    Unfilter(filter, row, above, Math.Max(1, header.BitsPerPixel / 8));
                    var target = image.Row(pass.Y + y * pass.StepY);
                    for (int x = 0; x < width; x++) converter.Convert(row, x, target.Slice((pass.X + x * pass.StepX) * 4, 4));
                    (row, above) = (above, row);
                }
            }
        }
        catch (EndOfStreamException)
        {
            throw new InvalidDataException("the PNG file has too little image data");
        }
        return image;
    }

    static void Unfilter(int filter, Span<byte> row, ReadOnlySpan<byte> above, int pixel)
    {
        switch (filter)
        {
            case 0: break;
            case 1:
                for (int i = pixel; i < row.Length; i++) row[i] += row[i - pixel];
                break;
            case 2:
                for (int i = 0; i < row.Length; i++) row[i] += above[i];
                break;
            case 3:
                for (int i = 0; i < row.Length; i++) row[i] += (byte)((i < pixel ? 0 : row[i - pixel]) + above[i] >> 1);
                break;
            case 4:
                for (int i = 0; i < row.Length; i++)
                    row[i] += i < pixel ? above[i] : PngFormat.Predict(row[i - pixel], above[i], above[i - pixel]);
                break;
            default: throw new InvalidDataException("the PNG file uses an unknown row filter");
        }
    }

    /// <summary>Turns one pixel of a decoded row into RGBA.</summary>
    readonly ref struct PixelConverter
    {
        readonly Header header;
        readonly ReadOnlySpan<byte> palette, transparency;
        readonly int maximum;

        public PixelConverter(Header header, ReadOnlySpan<byte> palette, ReadOnlySpan<byte> transparency)
        {
            bool valid = header.Color switch
            {
                ColorType.Palette => palette.Length is > 0 and <= 768 && palette.Length % 3 == 0 && transparency.Length <= palette.Length / 3,
                ColorType.Gray => transparency.Length is 0 or 2,
                ColorType.Rgb => transparency.Length is 0 or 6,
                _ => transparency.IsEmpty
            };
            if (!valid) throw new InvalidDataException("the PNG file has an invalid palette or transparent colour");
            this.header = header;
            this.palette = palette;
            this.transparency = transparency;
            maximum = (1 << header.BitDepth) - 1;
        }

        public void Convert(ReadOnlySpan<byte> row, int x, Span<byte> target)
        {
            int first = x * header.Channels;
            switch (header.Color)
            {
                case ColorType.Palette:
                    int entry = Sample(row, first);
                    if (entry >= palette.Length / 3) throw new InvalidDataException("the PNG file uses a colour outside its palette");
                    palette.Slice(entry * 3, 3).CopyTo(target);
                    target[3] = entry < transparency.Length ? transparency[entry] : (byte)255;
                    break;
                case ColorType.Gray or ColorType.GrayAlpha:
                    target[..3].Fill(ToByte(Sample(row, first)));
                    target[3] = header.Color == ColorType.GrayAlpha ? ToByte(Sample(row, first + 1)) : Opacity(row, first);
                    break;
                default:
                    for (int channel = 0; channel < 3; channel++) target[channel] = ToByte(Sample(row, first + channel));
                    target[3] = header.Color == ColorType.Rgba ? ToByte(Sample(row, first + 3)) : Opacity(row, first);
                    break;
            }
        }

        int Sample(ReadOnlySpan<byte> row, int index) => header.BitDepth switch
        {
            8 => row[index],
            16 => BinaryPrimitives.ReadUInt16BigEndian(row[(index * 2)..]),
            var depth => row[index * depth / 8] >> 8 - depth - index * depth % 8 & maximum
        };

        byte ToByte(int sample) => (byte)((sample * 255 + maximum / 2) / maximum);

        /// <summary>One exact colour can be declared transparent in images without an alpha channel.</summary>
        byte Opacity(ReadOnlySpan<byte> row, int first)
        {
            if (transparency.IsEmpty) return 255;
            for (int channel = 0; channel < header.Channels; channel++)
            {
                if (Sample(row, first + channel) != BinaryPrimitives.ReadUInt16BigEndian(transparency[(channel * 2)..])) return 255;
            }
            return 0;
        }
    }
}
