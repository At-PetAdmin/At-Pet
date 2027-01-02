using System.Collections.Immutable;

namespace AtPet.Core.Pets;

public sealed record AnimationClip(string Name, ImmutableArray<int> Frames, int FramesPerSecond);

public enum QuoteCategory { Poke, Done, Error, Cancel, Idle }

/// <summary>A validated pet. Every frame index is inside the sheet and there is at least one clip.</summary>
public sealed record PetDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string SheetPath { get; init; }
    public required PixelSize Sheet { get; init; }
    public required PixelSize Cell { get; init; }
    public required double Scale { get; init; }
    /// <summary>In manifest order.</summary>
    public required ImmutableArray<AnimationClip> Clips { get; init; }
    public required AnimationClip DefaultClip { get; init; }
    public required QuoteBook Quotes { get; init; }

    internal PixelPoint Origin { get; init; }
    public int Columns => (Sheet.Width - Origin.X) / Cell.Width;

    public AnimationClip? Find(string name) => Clips.FirstOrDefault(clip => clip.Name == name);

    public AnimationClip WalkClip(bool left)
    {
        string[] names = left ? ["walkLeft", "walk_left", "walk-left", "walk"]
                              : ["walkRight", "walk_right", "walk-right", "walk"];
        return names.Select(Find).FirstOrDefault(clip => clip != null) ?? DefaultClip;
    }

    /// <summary>Pixel rectangle of one frame inside the sheet.</summary>
    public PixelRect FrameBounds(int index) =>
        new(Origin.X + index % Columns * Cell.Width, Origin.Y + index / Columns * Cell.Height, Cell.Width, Cell.Height);
}
