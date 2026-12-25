using AtPet.Core.Pets;
using AtPet.Core.Tests.Support;

namespace AtPet.Core.Tests.Pets;

public sealed class ImageHeaderTests
{
    static ImageHeader? Read(byte[] image) => ImageHeader.Read(new MemoryStream(image));

    public static TheoryData<string, byte[], int, int> Formats => new()
    {
        { ".png", Images.Png(1536, 2288), 1536, 2288 },
        { ".gif", Images.Gif(320, 200), 320, 200 },
        { ".bmp", Images.Bmp(640, 480), 640, 480 },
        { ".bmp", Images.Bmp(640, -480), 640, 480 },
        { ".bmp", Images.Bmp(300, 200, headerSize: 12), 300, 200 },
        { ".bmp", Images.Bmp(640, 480, headerSize: 124), 640, 480 },
        { ".jpg", Images.Jpeg(1024, 768), 1024, 768 },
        { ".jpg", Images.Jpeg(1024, 768, frame: 0xC2, metadata: 65000), 1024, 768 },
        { ".webp", Images.WebPLossy(800, 600), 800, 600 },
        { ".webp", Images.WebPLossless(16384, 1), 16384, 1 },
        { ".webp", Images.WebPLossless(1, 16384), 1, 16384 },
        { ".webp", Images.WebPExtended(5000, 70000), 5000, 70000 }
    };

    [Theory, MemberData(nameof(Formats))]
    public void Reads_the_size_of_every_format(string extension, byte[] image, int width, int height) =>
        Assert.Equal(new ImageHeader(extension, new(width, height)), Read(image));

    // Written by real encoders: lossy, lossless and lossy with alpha, one pixel each.
    [Theory]
    [InlineData("UklGRiIAAABXRUJQVlA4IBYAAAAwAQCdASoBAAEADsD+JaQAA3AAAAAA")]
    [InlineData("UklGRhoAAABXRUJQVlA4TA0AAAAvAAAAEAcQERGIiP4HAA==")]
    [InlineData("UklGRkoAAABXRUJQVlA4WAoAAAAQAAAAAAAAAAAAQUxQSAwAAAARBxAR/Q9ERP8DAABWUDggGAAAABQBAJ0BKgEAAQAAAP4AAA3AAP7mtQAAAA==")]
    public void Reads_encoded_webp(string base64) =>
        Assert.Equal(new ImageHeader(".webp", new(1, 1)), Read(Convert.FromBase64String(base64)));

    [Theory, MemberData(nameof(Formats))]
    public void A_file_cut_anywhere_is_rejected_or_read_correctly(string extension, byte[] image, int width, int height)
    {
        // Large metadata is only interesting near its edges.
        foreach (int length in Enumerable.Range(0, image.Length).Where(length => length < 200 || length > image.Length - 200))
            if (Read(image[..length]) is { } header) Assert.Equal(new ImageHeader(extension, new(width, height)), header);
    }

    [Fact]
    public void Random_bytes_after_a_signature_never_throw()
    {
        Random random = new(7);
        byte[][] starts = [Images.Png(1, 1)[..16], [0xFF, 0xD8, 0xFF], [.. "BM"u8], Images.WebPLossy(1, 1)[..16], [.. "GIF89a"u8]];
        foreach (byte[] start in starts)
            for (int i = 0; i < 2000; i++)
            {
                byte[] noise = new byte[random.Next(80)];
                random.NextBytes(noise);
                if (Read([.. start, .. noise]) is { Size: var size }) Assert.True(size is { Width: > 0, Height: > 0 });
            }
    }

    public static TheoryData<byte[]> Unusable =>
    [
        Array.Empty<byte>(), "<svg/>"u8.ToArray(), Images.Png(0, 10), Images.Png(-5, 10), Images.Gif(0, 4), Images.Bmp(-4, 4),
        Images.Bmp(4, int.MinValue), Images.Bmp(4, 4, headerSize: 20), Images.Jpeg(100, 0), Images.Jpeg(100, 100, frame: 0xDA)
    ];

    [Theory, MemberData(nameof(Unusable))]
    public void Images_without_a_usable_size_are_rejected(byte[] image) => Assert.Null(Read(image));
}
