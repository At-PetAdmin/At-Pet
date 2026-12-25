using System.Collections.Immutable;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using AtPet.Bridge.Json;

namespace AtPet.Bridge.Packing;

internal sealed record PackedPet(string Folder, int AnimationCount, int Width, int Height, ImmutableArray<string> Omitted);

/// <summary>Builds a pet folder, a preview page and a zip file from one picture per action.</summary>
internal static class PetPacker
{
    const int CellWidth = 160, CellHeight = 192;
    const string SheetName = "spritesheet.png", ManifestName = "pet.json";

    /// <summary>In the order of the rows in the sprite sheet.</summary>
    static readonly ImmutableArray<(string Name, int FramesPerSecond)> Actions =
    [
        ("idle", 4), ("walk", 8), ("sleep", 2), ("interact", 6), ("thinking", 4), ("work", 6),
        ("review", 4), ("tool", 6), ("done", 6), ("error", 6), ("cancelled", 4), ("permission", 4)
    ];

    /// <summary>Four frames side by side.</summary>
    sealed record Strip(string Name, int FramesPerSecond, RgbaImage[] Frames);

    /// <param name="partial">Allows missing actions other than idle.</param>
    /// <exception cref="InvalidDataException">The input cannot become a pet. Nothing was written.</exception>
    public static PackedPet Pack(string actionsFolder, string output, string name, bool pixelArt, bool partial)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new InvalidDataException("empty pet name");
        if (Path.Exists(output)) throw new InvalidDataException($"{output} already exists, choose a fresh output directory");

        var files = Directory.EnumerateFiles(actionsFolder, "*.png").ToDictionary(file => Path.GetFileNameWithoutExtension(file));
        string[] unknown = [.. files.Keys.Except(Actions.Select(action => action.Name)).Order(StringComparer.Ordinal)];
        if (unknown.Length > 0) throw new InvalidDataException("unexpected PNGs in action directory: " + string.Join(", ", unknown));
        string[] missing = [.. Actions.Select(action => action.Name).Except(files.Keys).Order(StringComparer.Ordinal)];
        if (missing.Contains("idle") || missing.Length > 0 && !partial)
            throw new InvalidDataException("missing actions: " + string.Join(", ", missing));

        Strip[] strips = [.. Actions.Where(action => files.ContainsKey(action.Name)).SelectMany(action =>
            Expand(new(action.Name, action.FramesPerSecond, ActionSheet.Split(files[action.Name], CellWidth, pixelArt))))];
        var sheet = Arrange(strips);

        string folder = Path.Combine(output, "pet");
        Directory.CreateDirectory(folder);
        using (var file = File.Create(Path.Combine(folder, SheetName))) PngWriter.Write(file, sheet);
        File.WriteAllText(Path.Combine(folder, ManifestName), CreateManifest(name.Trim(), strips));
        File.WriteAllText(Path.Combine(output, "preview.html"), CreatePreview(strips));
        using (var archive = ZipFile.Open(Path.Combine(output, "pet.zip"), ZipArchiveMode.Create))
        {
            foreach (string file in (string[])[ManifestName, SheetName])
                archive.CreateEntryFromFile(Path.Combine(folder, file), "pet/" + file, CompressionLevel.NoCompression);
        }
        return new(folder, strips.Length, sheet.Width, sheet.Height, [.. missing]);
    }

    /// <summary>Mirrors the walk frame by frame, so that the feet touch the ground at the same moment in both directions.</summary>
    static Strip[] Expand(Strip strip) => strip.Name != "walk" ? [strip] :
    [
        strip with { Name = "walkRight" },
        strip with { Name = "walkLeft", Frames = [.. strip.Frames.Select(frame => frame.Mirror())] }
    ];

    /// <summary>One row for each strip, with the feet at the bottom of the cell and room for hats above.</summary>
    static RgbaImage Arrange(Strip[] strips)
    {
        var sheet = new RgbaImage(ActionSheet.FrameCount * CellWidth, strips.Length * CellHeight);
        foreach (var (row, strip) in strips.Index())
        {
            foreach (var (column, frame) in strip.Frames.Index())
                sheet.Paste(frame, column * CellWidth, (row + 1) * CellHeight - frame.Height);
        }
        return sheet;
    }

    /// <summary>Written like the bundled pets, one animation to a line, because people edit this file by hand.</summary>
    static string CreateManifest(string name, Strip[] strips)
    {
        var animations = strips.Index().Select(entry =>
            $$"""    "{{entry.Item.Name}}": { "row": {{entry.Index}}, "frames": {{entry.Item.Frames.Length}}, "fps": {{entry.Item.FramesPerSecond}} }""");
        return $$"""
            {
              "name": {{JsonText.Write(name)}},
              "sprite": "{{SheetName}}",
              "cell": [{{CellWidth}}, {{CellHeight}}],
              "scale": 1.25,
              "fps": 6,
              "defaultAnimation": "idle",
              "animations": {
            {{string.Join(",\n", animations)}}
              }
            }

            """;
    }

    static string CreatePreview(Strip[] strips)
    {
        var page = new StringBuilder($$"""
            <!doctype html><meta charset="utf-8"><title>At-Pet preview</title>
            <style>
            body{display:flex;flex-wrap:wrap;gap:16px;font:16px system-ui;text-align:center}
            i{display:block;width:{{CellWidth}}px;height:{{CellHeight}}px;background:#eee url(pet/{{SheetName}});
            animation:play 1s steps({{ActionSheet.FrameCount}}) infinite}
            i:hover{background-color:#222}
            @keyframes play{
            from{background-position-x:0}
            to{background-position-x:-{{ActionSheet.FrameCount * CellWidth}}px}
            }
            </style>
            """);
        foreach (var (row, strip) in strips.Index())
        {
            string seconds = ((double)strip.Frames.Length / strip.FramesPerSecond).ToString(CultureInfo.InvariantCulture);
            page.Append($"""<div>{strip.Name}<i style="background-position-y:-{row * CellHeight}px;animation-duration:{seconds}s"></i></div>""");
        }
        return page.ToString();
    }
}
