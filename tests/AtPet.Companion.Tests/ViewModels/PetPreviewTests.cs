using AtPet.Companion.Tests.ViewModels.Support;
using AtPet.Companion.ViewModels;
using AtPet.Core;
using AtPet.Core.Behavior;
using AtPet.Core.Pets;
using AtPet.Core.Settings;
using Microsoft.Extensions.Time.Testing;

namespace AtPet.Companion.Tests.ViewModels;

public sealed class PetPreviewTests : IDisposable
{
    sealed class HugeDisplay : IDisplayMap
    {
        public Display Primary { get; } = new(new(0, 0, 4000, 4000), 1);
        public Display Nearest(PixelPoint point) => Primary;
    }

    readonly TestProfile profile = new();
    readonly SettingsService settings;
    readonly UiStrings strings;
    readonly PetDefinition pet;
    readonly PetPreview preview;

    public PetPreviewTests()
    {
        (settings, strings) = profile.OpenSettings();
        pet = new PetLibrary(profile.Paths).Load(PetLibrary.DefaultPet, AppLanguage.English);
        preview = new(pet, settings, strings);
    }

    public void Dispose()
    {
        settings.DisposeAsync().AsTask().GetAwaiter().GetResult();
        profile.Dispose();
    }

    [Fact]
    public void Offers_every_animation_by_name_and_starts_with_the_usual_one()
    {
        Assert.Equal(["Idle", "Sleep", "Using a tool", "Thinking", "Waiting for permission", "Done", "wiggle"], preview.Clips.Select(clip => clip.Label));
        Assert.Equal("Idle", preview.Clip.Label);
        Assert.Equal(new(pet, 0), preview.Pose);
    }

    [Fact]
    public void Plays_until_it_is_paused()
    {
        int drawn = 0;
        preview.PropertyChanged += (_, e) => drawn += e.PropertyName == nameof(PetPreview.Pose) ? 1 : 0;
        Assert.Equal(TimeSpan.FromMilliseconds(125), preview.FrameTime);
        preview.Advance(preview.FrameTime);
        Assert.Equal(1, preview.Pose.SheetIndex);

        preview.TogglePlayingCommand.Execute(null);
        preview.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, preview.Pose.SheetIndex);
        Assert.Equal(1, drawn);
    }

    [Fact]
    public void Another_animation_starts_at_its_first_frame_with_its_own_speed()
    {
        preview.Advance(preview.FrameTime);
        preview.Clip = preview.Clips[1];
        Assert.Equal(3, preview.Pose.SheetIndex);
        Assert.Equal(4, preview.Speed);
        // What a ComboBox reports while its list is being replaced.
        preview.Clip = null!;
        Assert.Equal("Sleep", preview.Clip.Label);
    }

    [Fact]
    public void Speed_belongs_to_one_animation_and_can_be_reset()
    {
        Assert.False(preview.ResetSpeedCommand.CanExecute(null));
        preview.Speed = 24.2;
        Assert.Equal("24 fps", preview.SpeedText);
        Assert.Equal(24, settings.Current.FpsOf(pet.Id, pet.DefaultClip));
        preview.Clip = preview.Clips[1];
        Assert.Equal("4 fps", preview.SpeedText);
        Assert.False(preview.ResetSpeedCommand.CanExecute(null));

        preview.Clip = preview.Clips[0];
        Assert.True(preview.ResetSpeedCommand.CanExecute(null));
        preview.ResetSpeedCommand.Execute(null);
        Assert.Equal(8, preview.Speed);
        Assert.Empty(settings.Current.ClipFps);
    }

    [Fact]
    public void Size_belongs_to_the_pet_and_can_be_reset()
    {
        preview.Size = 150;
        Assert.Equal("150%", preview.SizeText);
        Assert.Equal(150, settings.Current.SizeOf(pet.Id));
        Assert.True(preview.ResetSizeCommand.CanExecute(null));
        preview.ResetSizeCommand.Execute(null);
        Assert.Equal(100, preview.Size);
        Assert.Empty(settings.Current.SizePercent);
    }

    [Theory]
    [InlineData(10, 10, 100)]
    [InlineData(10, 10, 50)]
    [InlineData(10, 10, 200)]
    [InlineData(0.25, 10, 100)]
    [InlineData(8, 100, 120)]
    public void Is_as_large_as_on_the_desktop(double scale, int cell, int percent)
    {
        var other = pet with { Scale = scale, Cell = new(cell, cell), Sheet = new(1000, 1000) };
        settings.Update(s => s with { SizePercent = s.SizePercent.SetItem(pet.Id, percent) });
        using var actor = new PetActor(other, settings, new HugeDisplay(), new FakeTimeProvider(), new Random(1));
        var shown = new PetPreview(other, settings, strings);
        Assert.Equal(actor.Frame.Bounds.Height - actor.Frame.SpeechHeight, shown.DisplayHeight, 1d);
    }
}
