using AtPet.Core.Pets;

namespace AtPet.Core.Tests;

public sealed class GeometryTests
{
    static readonly PixelRect Secondary = new(-1920, -100, 1920, 1080);

    [Theory]
    [InlineData(50, -200, 200, 240, -200, -100)]
    [InlineData(-3000, 2000, 200, 240, -1920, 740)]
    [InlineData(-500, 300, 200, 240, -500, 300)]
    [InlineData(-500, 300, 5000, 5000, -1920, -100)]
    public void Items_are_kept_inside_an_area(int x, int y, int width, int height, int expectedX, int expectedY) =>
        Assert.Equal(new PixelPoint(expectedX, expectedY), Secondary.Clamp(new(x, y), new(width, height)));

    [Fact]
    public void Frames_are_cut_from_the_sheet_row_by_row()
    {
        AnimationClip clip = new("idle", [0], 8);
        // The sheet has a margin on the right that is narrower than a cell.
        PetDefinition pet = new()
        {
            Id = "cat", Name = "cat", SheetPath = "", Sheet = new(110, 60), Cell = new(32, 20), Scale = 1,
            Clips = [clip], DefaultClip = clip, Quotes = QuoteBook.Empty
        };
        Assert.Equal(new PixelRect(64, 0, 32, 20), pet.FrameBounds(2));
        Assert.Equal(new PixelRect(32, 20, 32, 20), pet.FrameBounds(4));
    }
}
