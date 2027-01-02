using AtPet.Core.Pets;
using AtPet.Core.Settings;
using AtPet.Core.Tests.Support;

namespace AtPet.Core.Tests.Pets;

public sealed class BundledPetsTests : IDisposable
{
    readonly TestProfile profile = new();

    public void Dispose() => profile.Dispose();

    [Fact]
    public void The_catalog_lists_them_first()
    {
        Assert.Equal(["Clawd", "Octocat", "ChatGPT", "Claude", "DeepSeek", "Gemini"], profile.Library.List().Select(pet => pet.DisplayName));
        Assert.All(profile.Library.List(), pet => Assert.True(pet.IsBundled && PetLibrary.IsBundled(pet.Id)));
    }

    [Fact]
    public void Fresh_profiles_use_the_local_Clawd_still_and_keep_the_old_id_for_Octocat()
    {
        var pet = profile.Library.Load(new AppSettings().SelectedPet, AppLanguage.English);
        Assert.Equal("builtin-clawd", pet.Id);
        Assert.Equal(new PixelRect(540, 950, 1600, 900), pet.FrameBounds(0));
        Assert.Equal("Octocat", profile.Library.Load("default", AppLanguage.English).Name);
        Assert.All(Enum.GetValues<QuoteCategory>(), category => Assert.NotEmpty(pet.Quotes[category]));
    }

    [Theory]
    [InlineData("builtin-clawd", "Clawd", 1600, 900, .1, "idle", "idle")]
    [InlineData("default", "Octocat", 160, 192, 1.25, "walk", "walk")]
    [InlineData("builtin-chatgpt", "ChatGPT", 192, 208, 1, "walkLeft", "walkRight")]
    [InlineData("builtin-claude", "Claude", 192, 208, 1, "walkLeft", "walkRight")]
    [InlineData("builtin-deepseek", "DeepSeek", 192, 208, 1, "walkLeft", "walkRight")]
    [InlineData("builtin-gemini", "Gemini", 192, 208, 1, "walkLeft", "walkRight")]
    public void Every_shipped_pet_loads(string id, string name, int width, int height, double scale, string left, string right)
    {
        var pet = profile.Library.Load(id, AppLanguage.English);
        Assert.Equal((id, name, new PixelSize(width, height), scale), (pet.Id, pet.Name, pet.Cell, pet.Scale));
        Assert.Equal((left, right, "idle"), (pet.WalkClip(left: true).Name, pet.WalkClip(left: false).Name, pet.DefaultClip.Name));
        Assert.True(File.Exists(pet.SheetPath));
        foreach (string clip in (string[])["sleep", "interact", "tool", "done", "work", "review", "thinking", "error", "cancelled", "permission"])
            Assert.NotNull(pet.Find(clip));
        var last = pet.FrameBounds(pet.Clips.Max(clip => clip.Frames.Max()));
        Assert.True(last.Right <= pet.Sheet.Width && last.Bottom <= pet.Sheet.Height);
    }

    [Fact]
    public void Quotes_follow_the_language()
    {
        var english = profile.Library.Load("builtin-claude", AppLanguage.English).Quotes;
        var chinese = profile.Library.Load("builtin-claude", AppLanguage.Chinese).Quotes;
        foreach (var category in Enum.GetValues<QuoteCategory>())
        {
            Assert.All(english[category], line => Assert.True(line.All(char.IsAscii)));
            Assert.All(chinese[category], line => Assert.Contains(line, c => c > 0x3000));
            Assert.True(english[category].Length >= 3 && chinese[category].Length >= 3);
        }
    }

    [Fact]
    public void They_are_read_only()
    {
        Assert.False(profile.Library.Delete("builtin-claude"));
        var error = Assert.Throws<PetException>(() => profile.Library.SaveManifest("default", profile.Library.ReadManifest("default")));
        Assert.Equal(PetProblem.ReadOnly, error.Problem);
    }
}
