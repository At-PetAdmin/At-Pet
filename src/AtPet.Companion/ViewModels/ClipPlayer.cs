using AtPet.Core.Pets;

namespace AtPet.Companion.ViewModels;

/// <summary>Plays one animation of the settings preview. The caller supplies the time.</summary>
internal sealed class ClipPlayer(AnimationClip clip)
{
    double position;

    public int SheetIndex => clip.Frames[(int)position];

    /// <summary>Keeps its place when the rate changes, so that dragging the speed slider does not make it jump.</summary>
    public void Advance(TimeSpan elapsed, int framesPerSecond) =>
        position = (position + elapsed.TotalSeconds * framesPerSecond) % clip.Frames.Length;
}
