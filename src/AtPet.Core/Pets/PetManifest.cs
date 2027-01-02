using System.Collections.Immutable;
using System.Text.Json;

namespace AtPet.Core.Pets;

/// <summary>The part of pet.json that describes the sheet, checked against the real image size.</summary>
internal sealed record PetManifest(PixelSize Cell, double Scale, ImmutableArray<AnimationClip> Clips, AnimationClip DefaultClip)
{
    const int DefaultCell = 128, MaxCell = 4096, DefaultFps = 8;
    const int MaxFrames = 256, MaxClipName = 128, MaxPetName = 100;
    const long MaxPixels = 32_000_000;

    /// <summary>What each sheet row means when a manifest only has row_counts.</summary>
    static readonly string[] RowNames =
        ["idle", "walk", "sleep", "thinking", "work", "review", "error", "done", "cancelled", "tool", "interact", "permission"];

    public static string? NameOf(JsonElement root)
    {
        string name = string.Concat((root.Text("name") ?? "").Select(c => char.IsControl(c) ? ' ' : c)).Trim();
        return name.Length > 0 ? name.Truncate(MaxPetName) : null;
    }

    public static string SpriteOf(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            throw new PetException(PetProblem.InvalidJson, "pet.json must contain a JSON object");
        string? sprite = root.Text("sprite") ?? root.Text("spriteSheet");
        return PetLibrary.IsSafeName(sprite) ? sprite!
            : throw new PetException(PetProblem.InvalidSpriteName, $"Not a plain file name: {sprite}");
    }

    public static PetManifest Parse(JsonElement root, PixelSize sheet, double minScale = .25)
    {
        var cell = ReadCell(root);
        if (cell.Width > MaxCell || cell.Height > MaxCell || sheet.Width < cell.Width || sheet.Height < cell.Height ||
            (long)sheet.Width * sheet.Height > MaxPixels)
            throw new PetException(PetProblem.InvalidAtlasSize,
                $"A {sheet.Width}x{sheet.Height} sheet cannot hold {cell.Width}x{cell.Height} cells");

        double scale = root.Field("scale").Number() ?? (root.Field("cell").IsMissing ? 4 : 1);
        var clips = ReadClips(root, sheet.Width / cell.Width, sheet.Height / cell.Height);
        var initial = clips.GetValueOrDefault(root.Text("defaultAnimation") ?? "idle")
            ?? clips.GetValueOrDefault("idle") ?? clips.GetAt(0).Value;
        return new(cell, Math.Clamp(scale, minScale, 8), [.. clips.Values], initial);
    }

    static PixelSize ReadCell(JsonElement root)
    {
        var cell = root.Field("cell");
        bool isPair = cell.ValueKind == JsonValueKind.Array && cell.GetArrayLength() >= 2;
        return new(Dimension(root.Field("frameWidth"), isPair ? cell[0] : cell.Field("width")),
            Dimension(root.Field("frameHeight"), isPair ? cell[1] : cell.Field("height")));

        static int Dimension(params ReadOnlySpan<JsonElement> sources)
        {
            foreach (var source in sources)
            {
                if (source.ValueKind != JsonValueKind.Number) continue;
                int size = source.Integer() ??
                    throw new PetException(PetProblem.InvalidAtlasSize, $"Cell size {source} is not a whole number");
                if (size > 0) return size;
            }
            return DefaultCell;
        }
    }

    static OrderedDictionary<string, AnimationClip> ReadClips(JsonElement root, int columns, int rows)
    {
        OrderedDictionary<string, AnimationClip> clips = [];
        int total = columns * rows;
        int defaultFps = Rate(root.Field("fps"), DefaultFps);

        var animations = root.Field("animations");
        if (animations.ValueKind == JsonValueKind.Object)
            foreach (var animation in animations.EnumerateObject())
                Add(animation.Name, ReadFrames(animation.Value, columns, total), Rate(animation.Value.Field("fps"), defaultFps));

        var counts = root.Field("row_counts");
        if (clips.Count == 0 && counts.ValueKind == JsonValueKind.Array)
            foreach (var (row, (name, count)) in RowNames.Zip(counts.EnumerateArray()).Index())
                Add(name, Span((long)row * columns, count.Integer(), total), defaultFps);

        if (clips.Count == 0) Add("idle", [0], defaultFps);
        return clips;

        void Add(string name, IEnumerable<int> frames, int fps)
        {
            ImmutableArray<int> valid = [.. frames.Take(MaxFrames).Where(index => index >= 0 && index < total)];
            if (name.Length is > 0 and <= MaxClipName && valid.Length > 0) clips[name] = new(name, valid, fps);
        }
    }

    static IEnumerable<int> ReadFrames(JsonElement animation, int columns, int total)
    {
        JsonElement frames = animation.Field("frames"), start = animation.Field("start"), end = animation.Field("end");
        if (frames.ValueKind == JsonValueKind.Array)
            return frames.EnumerateArray().Select(index => index.Integer() ?? -1);
        if (start.IsMissing && end.IsMissing)
            return Span((long?)IntegerOr(animation.Field("row"), 0) * columns, IntegerOr(frames, 1), total);
        int? first = IntegerOr(start, 0);
        return Span(first, (long?)(end.IsMissing ? first : end.Integer()) - first + 1, total);

        static int? IntegerOr(JsonElement value, int missing) => value.IsMissing ? missing : value.Integer();
    }

    static IEnumerable<int> Span(long? first, long? count, int total) =>
        first >= 0 && first < total && count > 0
            ? Enumerable.Range((int)first, (int)Math.Min(count.Value, MaxFrames)) : [];

    static int Rate(JsonElement value, int missing) =>
        value.Number() is { } fps ? (int)Math.Clamp(Math.Round(fps), 1, 30) : missing;
}
