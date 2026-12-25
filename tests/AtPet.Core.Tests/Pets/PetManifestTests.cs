using AtPet.Core.Pets;

namespace AtPet.Core.Tests.Pets;

public sealed class PetManifestTests
{
    static PetManifest Parse(string json, int width = 128, int height = 144) =>
        PetManifest.Parse(PetJson.Parse(json), new(width, height));

    static PetProblem ProblemOf(Action action) => Assert.Throws<PetException>(action).Problem;

    static int[] FramesOf(PetManifest manifest, string clip) => [.. manifest.Clips.Single(item => item.Name == clip).Frames];

    [Fact]
    public void Reads_rows_ranges_and_frame_lists()
    {
        var manifest = Parse("""
            {"cell":[32,48],"fps":6,"animations":{
              "row":{"row":1,"frames":3},"range":{"start":1,"end":3,"fps":35},"list":{"frames":[-1,2,5,12]},
              "from":{"start":4},"to":{"end":2},"empty":{}}}
            """);
        Assert.Equal(new PixelSize(32, 48), manifest.Cell);
        Assert.Equal([4, 5, 6], FramesOf(manifest, "row"));
        Assert.Equal([1, 2, 3], FramesOf(manifest, "range"));
        Assert.Equal([2, 5], FramesOf(manifest, "list"));
        Assert.Equal([4], FramesOf(manifest, "from"));
        Assert.Equal([0, 1, 2], FramesOf(manifest, "to"));
        Assert.Equal([0], FramesOf(manifest, "empty"));
        Assert.Equal(["row", "range", "list", "from", "to", "empty"], manifest.Clips.Select(clip => clip.Name));
        Assert.Equal([6, 30, 6], manifest.Clips.Take(3).Select(clip => clip.FramesPerSecond));
    }

    [Fact]
    public void Row_counts_name_the_rows_in_their_fixed_order()
    {
        var manifest = Parse("""{"cell":{"width":32,"height":48},"row_counts":[3,4,1],"fps":6}""");
        Assert.Equal(["idle", "walk", "sleep"], manifest.Clips.Select(clip => clip.Name));
        Assert.Equal([4, 5, 6, 7], FramesOf(manifest, "walk"));
        Assert.All(manifest.Clips, clip => Assert.Equal(6, clip.FramesPerSecond));
    }

    [Fact]
    public void Row_counts_are_ignored_next_to_usable_animations() =>
        Assert.Equal(["wave"], Parse("""{"cell":[32,48],"row_counts":[3],"animations":{"wave":{}}}""").Clips.Select(clip => clip.Name));

    [Theory]
    [InlineData("""{"frameWidth":32,"frameHeight":48,"cell":[64,64]}""", 32, 48)]
    [InlineData("""{"frameWidth":0,"cell":[64,48]}""", 64, 48)]
    [InlineData("""{"cell":{"width":64.0,"height":4.8e1}}""", 64, 48)]
    [InlineData("""{"cell":"big"}""", 128, 128)]
    [InlineData("{}", 128, 128)]
    public void Cell_size_comes_from_the_first_usable_source(string json, int width, int height) =>
        Assert.Equal(new PixelSize(width, height), Parse(json).Cell);

    [Theory]
    [InlineData("""{"cell":[32.5,32]}""")]
    [InlineData("""{"cell":[1e300,32]}""")]
    [InlineData("""{"cell":[32,99999999999]}""")]
    [InlineData("""{"cell":[129,32]}""")]
    [InlineData("""{"frameHeight":145}""")]
    public void Cells_that_cannot_match_the_sheet_are_rejected(string json) =>
        Assert.Equal(PetProblem.InvalidAtlasSize, ProblemOf(() => Parse(json)));

    [Theory]
    [InlineData("""{"cell":[32,32]}""", 8000, 4001)]
    [InlineData("""{"cell":[32,32]}""", 100_000, 100_000)]
    [InlineData("""{"cell":[4097,32]}""", 5000, 100)]
    public void Huge_sheets_and_cells_are_rejected(string json, int width, int height) =>
        Assert.Equal(PetProblem.InvalidAtlasSize, ProblemOf(() => Parse(json, width, height)));

    [Theory]
    [InlineData("{}", 4)]
    [InlineData("""{"cell":[32,32]}""", 1)]
    [InlineData("""{"scale":1.25}""", 1.25)]
    [InlineData("""{"scale":0}""", .25)]
    [InlineData("""{"scale":1e999}""", 8)]
    public void Scale_has_a_default_and_limits(string json, double expected) => Assert.Equal(expected, Parse(json).Scale);

    [Fact]
    public void Absurd_numbers_drop_frames_instead_of_failing()
    {
        var manifest = Parse("""
            {"cell":[32,48],"fps":1e999,"animations":{
              "fraction":{"frames":[0.5,1.0,1e1,1e300,-1e300,"2",null]},
              "far":{"row":999999999999,"frames":4},"farther":{"start":-5,"end":3},"backwards":{"start":3,"end":1},
              "half":{"row":0,"frames":2.5},"long":{"start":0,"end":1e18,"fps":-3},"slow":{"fps":7.6}}}
            """);
        Assert.Equal(["fraction", "long", "slow"], manifest.Clips.Select(clip => clip.Name));
        Assert.Equal([1, 10], FramesOf(manifest, "fraction"));
        Assert.Equal(Enumerable.Range(0, 12), FramesOf(manifest, "long"));
        Assert.Equal([30, 1, 8], manifest.Clips.Select(clip => clip.FramesPerSecond));
    }

    [Fact]
    public void Clips_are_limited_in_length_and_name()
    {
        string list = string.Join(',', Enumerable.Repeat("1", 300)), name = new('n', 129);
        var manifest = Parse($$$"""{"cell":[32,48],"animations":{"many":{"frames":[{{{list}}}]},"":{},"{{{name}}}":{} } }""");
        Assert.Equal(256, Assert.Single(manifest.Clips).Frames.Length);
    }

    [Theory]
    [InlineData("""{"defaultAnimation":"b","animations":{"a":{},"b":{}}}""", "b")]
    [InlineData("""{"defaultAnimation":"missing","animations":{"a":{},"idle":{}}}""", "idle")]
    [InlineData("""{"animations":{"a":{},"b":{}}}""", "a")]
    [InlineData("""{"animations":{"a":{"start":99}}}""", "idle")]
    [InlineData("""{"animations":[]}""", "idle")]
    public void There_is_always_a_default_clip(string json, string expected)
    {
        var manifest = Parse(json);
        Assert.Equal(expected, manifest.DefaultClip.Name);
        Assert.Contains(manifest.DefaultClip, manifest.Clips);
    }

    [Theory]
    [InlineData("""{"sprite":"a.png"}""", "a.png")]
    [InlineData("""{"spriteSheet":"b.png"}""", "b.png")]
    [InlineData("""{"sprite":" ","spriteSheet":"b.png"}""", "b.png")]
    public void Sprite_has_two_spellings(string json, string expected) =>
        Assert.Equal(expected, PetManifest.SpriteOf(PetJson.Parse(json)));

    [Theory]
    [InlineData("{}", PetProblem.InvalidSpriteName)]
    [InlineData("""{"sprite":7}""", PetProblem.InvalidSpriteName)]
    [InlineData("""{"sprite":"../outside.png"}""", PetProblem.InvalidSpriteName)]
    [InlineData("""{"sprite":"C:\\outside.png"}""", PetProblem.InvalidSpriteName)]
    [InlineData("""{"sprite":"nul.png"}""", PetProblem.InvalidSpriteName)]
    [InlineData("[]", PetProblem.InvalidJson)]
    [InlineData("null", PetProblem.InvalidJson)]
    public void Unsafe_sprites_are_rejected(string json, PetProblem expected) =>
        Assert.Equal(expected, ProblemOf(() => PetManifest.SpriteOf(PetJson.Parse(json))));

    [Theory]
    [InlineData("")]
    [InlineData("{invalid")]
    [InlineData("""{"name":"\ud800"}""")]
    [InlineData("""{"\udc00":1}""")]
    public void Broken_json_is_reported_as_such(string json) =>
        Assert.Equal(PetProblem.InvalidJson, ProblemOf(() => PetJson.Parse(json)));

    [Fact]
    public void Names_are_reduced_to_one_short_line()
    {
        Assert.Equal("Big Cat", PetManifest.NameOf(PetJson.Parse("""{"name":" Big\nCat\t"}""")));
        Assert.Null(PetManifest.NameOf(PetJson.Parse("""{"name":"\u0001"}""")));
        Assert.Null(PetManifest.NameOf(PetJson.Parse("""{"name":12}""")));
        Assert.Equal(100, PetManifest.NameOf(PetJson.Parse($$"""{"name":"{{new string('x', 500)}}"}"""))!.Length);
    }
}
