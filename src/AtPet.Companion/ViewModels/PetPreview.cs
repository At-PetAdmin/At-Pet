using System.Collections.Immutable;
using AtPet.Core.Pets;
using AtPet.Core.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtPet.Companion.ViewModels;

/// <summary>An animation in the picker.</summary>
public sealed partial class ClipChoice : ObservableObject
{
    readonly UiStrings strings;

    internal ClipChoice(AnimationClip clip, UiStrings strings) => (Clip, this.strings) = (clip, strings);

    internal AnimationClip Clip { get; }

    /// <summary>Pets can bring animations At-Pet has no name for.</summary>
    public string Label => strings.Find("Clip_" + Clip.Name) ?? Clip.Name;

    internal void Relocalize() => OnPropertyChanged(nameof(Label));
}

/// <summary>Plays the selected pet inside the settings window. The pet on the desktop does not take part.</summary>
public sealed partial class PetPreview : ObservableObject
{
    const int DefaultSize = 100;

    readonly SettingsService settings;
    readonly UiStrings strings;
    ClipPlayer player;

    internal PetPreview(PetDefinition pet, SettingsService settings, UiStrings strings)
    {
        (Pet, this.settings, this.strings) = (pet, settings, strings);
        Clips = [.. pet.Clips.Select(clip => new ClipChoice(clip, strings))];
        player = new(pet.DefaultClip);
        Clip = Clips.First(choice => choice.Clip == pet.DefaultClip);
    }

    public PetDefinition Pet { get; }
    public ImmutableArray<ClipChoice> Clips { get; }

    public ClipChoice Clip
    {
        get;
        set
        {
            // A ComboBox reports null while its list is being replaced.
            if (value is null || !SetProperty(ref field, value)) return;
            player = new(value.Clip);
            OnPropertyChanged(string.Empty);
            ResetSpeedCommand.NotifyCanExecuteChanged();
        }
    }

    [ObservableProperty]
    public partial bool IsPlaying { get; private set; } = true;

    public PetPose Pose => new(Pet, player.SheetIndex);
    public TimeSpan FrameTime => TimeSpan.FromSeconds(1d / Fps);

    /// <summary>Frames per second of the chosen animation.</summary>
    public double Speed
    {
        get => Fps;
        set
        {
            string key = AppSettings.ClipKey(Pet.Id, Clip.Clip.Name);
            int fps = (int)Math.Round(value);
            if (fps == Fps) return;
            settings.Update(s => s with
            {
                ClipFps = fps == Clip.Clip.FramesPerSecond ? s.ClipFps.Remove(key) : s.ClipFps.SetItem(key, fps)
            });
            OnPropertyChanged(nameof(Speed));
            OnPropertyChanged(nameof(SpeedText));
            ResetSpeedCommand.NotifyCanExecuteChanged();
        }
    }

    public string SpeedText => strings.Format("Pets_SpeedValue", Fps);

    /// <summary>Percent.</summary>
    public double Size
    {
        get => Percent;
        set
        {
            int percent = (int)Math.Round(value);
            if (percent == Percent) return;
            settings.Update(s => s with
            {
                SizePercent = percent == DefaultSize ? s.SizePercent.Remove(Pet.Id) : s.SizePercent.SetItem(Pet.Id, percent)
            });
            OnPropertyChanged(nameof(Size));
            OnPropertyChanged(nameof(SizeText));
            OnPropertyChanged(nameof(DisplayWidth));
            OnPropertyChanged(nameof(DisplayHeight));
            ResetSizeCommand.NotifyCanExecuteChanged();
        }
    }

    public string SizeText => strings.Format("Pets_SizeValue", Percent);

    /// <summary>As large as on the desktop, in device-independent pixels.</summary>
    public double DisplayWidth => OnDesktop(Pet.Cell.Width);
    public double DisplayHeight => OnDesktop(Pet.Cell.Height);

    int Fps => settings.Current.FpsOf(Pet.Id, Clip.Clip);
    int Percent => settings.Current.SizeOf(Pet.Id);
    bool HasOwnSpeed => Fps != Clip.Clip.FramesPerSecond;
    bool HasOwnSize => Percent != DefaultSize;

    public void Advance(TimeSpan elapsed)
    {
        if (!IsPlaying) return;
        int before = player.SheetIndex;
        player.Advance(elapsed, Fps);
        if (player.SheetIndex != before) OnPropertyChanged(nameof(Pose));
    }

    [RelayCommand]
    void TogglePlaying() => IsPlaying = !IsPlaying;

    [RelayCommand(CanExecute = nameof(HasOwnSpeed))]
    void ResetSpeed() => Speed = Clip.Clip.FramesPerSecond;

    [RelayCommand(CanExecute = nameof(HasOwnSize))]
    void ResetSize() => Size = DefaultSize;

    internal void Relocalize()
    {
        foreach (var clip in Clips) clip.Relocalize();
        OnPropertyChanged(string.Empty);
    }

    /// <summary>The limits are those of PetActor.</summary>
    double OnDesktop(int cell) => Math.Clamp(cell * Pet.Scale, 80, 480) * Percent / 100;
}
