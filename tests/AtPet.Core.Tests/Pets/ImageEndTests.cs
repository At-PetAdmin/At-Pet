using AtPet.Core.Pets;
using AtPet.Core.Tests.Support;

namespace AtPet.Core.Tests.Pets;

public sealed class ImageEndTests
{
    static bool IsThere(byte[] image, string extension) => ImageEnd.IsThere(new MemoryStream(image), extension);

    public static TheoryData<string, byte[]> Formats => new()
    {
        { ".png", Images.Png(64, 32) },
        { ".gif", Images.Gif(64, 32) },
        { ".jpg", Images.Jpeg(64, 32) },
        { ".webp", Images.WebPLossy(64, 32) }
    };

    [Theory, MemberData(nameof(Formats))]
    public void A_file_cut_anywhere_is_noticed(string extension, byte[] image)
    {
        int cuts = 0;
        for (int length = 0; length < image.Length; length++)
        {
            if (ImageHeader.Read(new MemoryStream(image[..length])) == null) continue;
            Assert.False(IsThere(image[..length], extension), $"{length} of {image.Length} bytes");
            cuts++;
        }
        Assert.True(cuts > 0);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Other_data_after_the_end_does_no_harm(string extension, byte[] image)
    {
        Assert.True(IsThere(image, extension));
        Assert.True(IsThere([.. image, .. new byte[500]], extension));
    }

    [Fact]
    public void The_end_of_an_embedded_preview_is_not_the_end_of_the_jpeg()
    {
        byte[] image = Images.Jpeg(64, 32, metadata: 3000);
        (image[10], image[11]) = (0xFF, 0xD9);
        Assert.True(IsThere(image, ".jpg"));
        Assert.False(IsThere(image[..^1], ".jpg"));
    }

    [Fact]
    public void A_png_with_an_impossible_chunk_is_cut_off_as_well()
    {
        byte[] image = Images.Png(64, 32);
        image[33] = 0xFF;
        Assert.False(IsThere(image, ".png"));
    }
}
