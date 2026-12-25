using AtPet.Companion.ViewModels;
using AtPet.Core;

namespace AtPet.Companion.Tests.ViewModels;

public sealed class PromptPlacementTests
{
    static readonly PixelRect Area = new(0, 0, 1920, 1040);
    static readonly PixelSize Window = new(480, 400);

    [Fact]
    public void Goes_above_the_pet_when_there_is_room() =>
        Assert.Equal(new(860, 292), PromptPlacement.Choose(Area, new(1000, 700, 200, 296), Window, 8));

    [Fact]
    public void Stays_on_the_display_above_a_pet_in_the_corner() =>
        Assert.Equal(new(1440, 292), PromptPlacement.Choose(Area, new(1720, 700, 200, 296), Window, 8));

    [Fact]
    public void Goes_beside_a_pet_near_the_top_on_the_side_with_more_room()
    {
        Assert.Equal(new(208, 0), PromptPlacement.Choose(Area, new(0, 0, 200, 296), Window, 8));
        Assert.Equal(new(1232, 0), PromptPlacement.Choose(Area, new(1720, 0, 200, 296), Window, 8));
    }

    [Fact]
    public void Goes_to_the_corner_without_a_pet() =>
        Assert.Equal(new(1432, 632), PromptPlacement.Choose(Area, null, Window, 8));

    [Fact]
    public void Works_on_a_display_left_of_the_primary_one()
    {
        var left = new PixelRect(-2560, -200, 2560, 1400);
        Assert.Equal(new(-2560, 492), PromptPlacement.Choose(left, new(-2500, 900, 200, 296), Window, 8));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(700, 300)]
    [InlineData(1720, 744)]
    [InlineData(0, 744)]
    public void Never_covers_the_pet(int x, int y)
    {
        var pet = new PixelRect(x, y, 200, 296);
        var corner = PromptPlacement.Choose(Area, pet, Window, 8);
        bool overlaps = corner.X < pet.Right && corner.X + Window.Width > pet.X && corner.Y < pet.Bottom && corner.Y + Window.Height > pet.Y;
        Assert.False(overlaps);
    }
}
