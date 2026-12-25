using System.IO.Compression;
using AtPet.Bridge.Packing;
using AtPet.Bridge.Tests.Support;
using AtPet.Core;
using AtPet.Core.Pets;
using AtPet.Core.Settings;

namespace AtPet.Bridge.Tests.Packing;

public sealed class PackCommandTests : IDisposable
{
    const int Side = 64;
    static readonly string[] AllActions =
        ["idle", "walk", "sleep", "interact", "thinking", "work", "review", "tool", "done", "error", "cancelled", "permission"];

    readonly TemporaryFolder folder = new();
    readonly TestHost host = new();

    public PackCommandTests() => Directory.CreateDirectory(folder["actions"]);
    public void Dispose() => folder.Dispose();

    /// <summary>Four bars that lean to the left of their cell and grow from frame to frame.</summary>
    static RgbaImage DrawSheet(byte alpha = 255, bool identical = false, int margin = 4)
    {
        var sheet = new RgbaImage(Side, Side);
        const int Half = Side / 2;
        for (int frame = 0; frame < 4; frame++)
        {
            int width = identical ? 6 : 6 + frame * 2;
            for (int y = margin; y < Half - margin; y++)
            {
                for (int x = margin; x < margin + width; x++)
                    ((ReadOnlySpan<byte>)[(byte)(identical ? 60 : frame * 60), 90, 200, alpha]).CopyTo(sheet.Row(frame / 2 * Half + y)[((frame % 2 * Half + x) * 4)..]);
            }
        }
        return sheet;
    }

    void Save(string action, RgbaImage sheet)
    {
        using var file = File.Create(Path.Combine(folder["actions"], action + ".png"));
        PngWriter.Write(file, sheet);
    }

    int Pack(params string[] options) => PackCommand.Run([folder["actions"], folder["output"], "--name", "栗子 \"🐿\"", .. options], host.Host);

    [Fact]
    public void A_complete_pack_can_be_imported()
    {
        foreach (string action in AllActions) Save(action, DrawSheet());
        Assert.Equal(0, Pack());
        Assert.Equal($"{Path.Combine(folder["output"], "pet")}: 13 actions, 640x2496\n", host.Output);

        ZipFile.ExtractToDirectory(folder["output/pet.zip"], folder["unzipped"]);
        var library = new PetLibrary(new AppPaths { DataDirectory = folder["data"], CredentialsDirectory = folder["none"], BundledPetsDirectory = folder["none"] });
        var pet = library.Load(library.ImportFolder(folder["unzipped/pet"]), AppLanguage.Chinese);
        Assert.Equal("栗子 \"🐿\"", pet.Name);
        Assert.Equal((new PixelSize(640, 2496), new PixelSize(160, 192), 1.25, "idle"), (pet.Sheet, pet.Cell, pet.Scale, pet.DefaultClip.Name));
        Assert.Equal(["idle", "walkRight", "walkLeft", .. AllActions[2..]], pet.Clips.Select(clip => clip.Name));
        Assert.Equal([4, 8, 8, 2, 6, 4, 6, 4, 6, 6, 6, 4, 4], pet.Clips.Select(clip => clip.FramesPerSecond));
        Assert.Equal(Enumerable.Range(0, 52), pet.Clips.SelectMany(clip => clip.Frames));
        Assert.Contains("background-position-y:-2304px;animation-duration:1s", File.ReadAllText(folder["output/preview.html"]));
    }

    [Theory]
    [InlineData()]
    [InlineData("--pixel")]
    public void Walking_left_mirrors_each_frame(params string[] options)
    {
        Save("idle", DrawSheet());
        Save("walk", DrawSheet());
        Assert.Equal(0, Pack(["--partial", .. options]));
        Assert.EndsWith("Omitted: cancelled, done, error, interact, permission, review, sleep, thinking, tool, work\n", host.Output);

        var sheet = PngReader.Read(File.ReadAllBytes(folder["output/pet/spritesheet.png"]));
        Assert.Equal((640, 576), (sheet.Width, sheet.Height));
        for (int frame = 0; frame < 4; frame++)
        {
            var right = sheet.Crop(frame * 160, 192, 160, 192);
            Assert.Equal(right.Pixels, sheet.Crop(frame * 160, 384, 160, 192).Mirror().Pixels);
            Assert.Equal(sheet.Crop(frame * 160, 0, 160, 192).Pixels, right.Pixels);
            Assert.All(right.Pixels.Take(32 * 160 * 4), value => Assert.Equal(0, value)); // feet at the bottom, room above
        }
    }

    [Fact]
    public void Missing_and_unexpected_actions_are_listed()
    {
        Save("walk", DrawSheet());
        Assert.Equal(2, Pack("--partial"));
        Assert.Contains("missing actions: cancelled, done, error, idle, interact", host.Error);
        Save("idle", DrawSheet());
        Assert.Equal(2, Pack());
        Save("jump", DrawSheet());
        Assert.Equal(2, Pack("--partial"));
        Assert.Contains("unexpected PNGs in action directory: jump", host.Error);
        Assert.False(Path.Exists(folder["output"]));
    }

    [Theory]
    [InlineData("frame 1 is empty or nearly invisible", 63, 4, false)]
    [InlineData("frame 1 has an opaque background or artwork that touches the edge", 255, 0, false)]
    [InlineData("all four frames are identical", 255, 4, true)]
    public void Pictures_that_would_not_animate_are_refused(string reason, byte alpha, int margin, bool identical)
    {
        Save("idle", DrawSheet(alpha, identical, margin));
        AssertRefused(reason);
    }

    [Theory]
    [InlineData(Side, Side + 2)]
    [InlineData(Side + 1, Side + 1)]
    public void Pictures_without_a_square_grid_are_refused(int width, int height)
    {
        Save("idle", new(width, height));
        AssertRefused("expected an even square PNG with a 2x2 grid");
    }

    void AssertRefused(string reason)
    {
        Assert.Equal(2, Pack("--partial"));
        Assert.Contains("idle.png: " + reason, host.Error);
        Assert.False(Path.Exists(folder["output"]));
    }

    [Fact]
    public void An_existing_output_is_never_touched()
    {
        Save("idle", DrawSheet());
        Directory.CreateDirectory(folder["output"]);
        Assert.Equal(2, Pack("--partial"));
        Assert.Contains("already exists", host.Error);
        Assert.Empty(Directory.EnumerateFileSystemEntries(folder["output"]));
    }

    [Theory]
    [InlineData("usage", "a", "b")]
    [InlineData("usage", "a", "--name", "x")]
    [InlineData("--name", "a", "b", "--name")]
    [InlineData("--fast", "a", "b", "--name", "x", "--fast")]
    [InlineData("empty pet name", "a", "b", "--name", "  ")]
    [InlineData("missing", "missing", "b", "--name", "x")]
    public void Bad_command_lines_are_explained(string expected, params string[] args)
    {
        Assert.Equal(2, PackCommand.Run(args, host.Host));
        Assert.Contains(expected, host.Error);
    }
}
