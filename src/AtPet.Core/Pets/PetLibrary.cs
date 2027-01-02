using System.Collections.Immutable;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using AtPet.Core.Settings;

namespace AtPet.Core.Pets;

public sealed record PetEntry(string Id, string DisplayName, bool IsBundled);

/// <summary>Why a pet or quote pack was rejected. Clients translate this; the message is for logs.</summary>
public enum PetProblem
{
    InvalidId, NotFound, ReadOnly, InvalidJson, InvalidSpriteName, SpriteMissing, UnsupportedImage, IncompleteImage,
    InvalidAtlasSize, TooLarge, LinkedPath, NoQuotes
}

public sealed class PetException(PetProblem problem, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public PetProblem Problem { get; } = problem;
}

/// <summary>
/// Bundled and imported pets. Throws <see cref="PetException"/> for bad content; I/O failures
/// surface as <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/>.
/// </summary>
public sealed partial class PetLibrary(AppPaths paths)
{
    public const string Clawd = "builtin-clawd";
    public const string DefaultPet = Clawd;

    const string ManifestName = "pet.json", QuotesName = "quotes.json";
    const long MaxText = 2 << 20, MaxSheet = 64 << 20;
    /// <summary>Folders being imported or deleted. No pet id starts with a dot.</summary>
    const string StagingPrefix = ".staging-";
    /// <summary>In escaped form, because the escaped id is also a file name below pet-quotes.</summary>
    const int MaxIdLength = 180;

    static readonly ImmutableArray<(PetEntry Pet, string Folder)> Bundled =
    [
        (new(Clawd, "Clawd", true), "clawd"),
        (new("default", "Octocat", true), ""), // Kept for saved settings and agent bindings.
        (new("builtin-chatgpt", "ChatGPT", true), "chatgpt"),
        (new("builtin-claude", "Claude", true), "claude"),
        (new("builtin-deepseek", "DeepSeek", true), "deepseek"),
        (new("builtin-gemini", "Gemini", true), "gemini")
    ];

    readonly Lock changes = new();

    public static bool IsBundled(string id) => Bundled.Any(entry => entry.Pet.Id == id);

    /// <summary>True for names that stay inside their folder and mean the same thing to every Windows API.</summary>
    public static bool IsSafeName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 255 && !name.EndsWith('.') && !name.EndsWith(' ') &&
        !name.Any(IsForbidden) && !DeviceName().IsMatch(name);

    static bool IsForbidden(char c) => char.IsControl(c) || "/\\:*?\"<>|".Contains(c);

    [GeneratedRegex(@"^(con|prn|aux|nul|conin\$|conout\$|(com|lpt)[0-9¹²³])\s*(\.|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DeviceName();

    public IReadOnlyList<PetEntry> List()
    {
        ImmutableArray<PetEntry> bundled = [.. Bundled.Select(entry => entry.Pet)];
        if (!Directory.Exists(paths.PetsDirectory) || PetFiles.IsLinked(paths.PetsDirectory)) return bundled;

        EnumerationOptions options = new() { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
        var ids = Directory.EnumerateDirectories(paths.PetsDirectory, "*", options).Select(folder => Path.GetFileName(folder))
            .Where(id => IsSafeName(id) && !id.StartsWith('.') && !IsBundled(id) &&
                File.Exists(Path.Combine(paths.PetsDirectory, id, ManifestName)))
            .Order(StringComparer.OrdinalIgnoreCase);

        // Copies of a pet share its name, so only the first shows it and the others show their numbered id.
        HashSet<string> taken = new(bundled.Select(pet => pet.DisplayName), StringComparer.CurrentCultureIgnoreCase);
        var custom = ids.Select(id => new PetEntry(id, TryReadName(id) is { } name && taken.Add(name) ? name : id, false)).ToList();
        return [.. bundled, .. custom.OrderBy(pet => pet.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
    }

    public PetDefinition Load(string id, AppLanguage language)
    {
        string folder = FolderOf(id);
        var root = PetJson.Parse(PetFiles.ReadText(Path.Combine(folder, ManifestName), MaxText, PetProblem.NotFound));
        return Define(id, folder, root) with { Quotes = ReadQuotes(id, folder, root, language) };
    }

    /// <summary>Both imports validate a staged copy first and return the new pet's id.</summary>
    public string ImportFolder(string folder)
    {
        if (!Directory.Exists(folder)) throw new PetException(PetProblem.NotFound, $"Folder not found: {folder}");
        PetFiles.RefuseLink(folder);
        return Import(Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder))), staging =>
        {
            string manifest = Path.Combine(staging, ManifestName), quotes = Path.Combine(folder, QuotesName);
            PetFiles.Copy(Path.Combine(folder, ManifestName), manifest, MaxText, PetProblem.NotFound);
            string sprite = PetManifest.SpriteOf(PetJson.Parse(File.ReadAllText(manifest)));
            PetFiles.Copy(Path.Combine(folder, sprite), Path.Combine(staging, sprite), MaxSheet, PetProblem.SpriteMissing);
            if (new FileInfo(quotes) is { Exists: true, Length: <= MaxText } && !PetFiles.IsLinked(quotes))
                PetFiles.Copy(quotes, Path.Combine(staging, QuotesName), MaxText, PetProblem.NotFound);
        });
    }

    public string ImportFiles(string manifestFile, string spriteFile)
    {
        var root = PetJson.Parse(PetFiles.ReadText(manifestFile, MaxText, PetProblem.NotFound));
        string sprite;
        using (var image = PetFiles.Open(spriteFile, MaxSheet, PetProblem.SpriteMissing))
            sprite = "spritesheet" + ReadHeader(image).Extension;
        return Import(Path.GetFileNameWithoutExtension(spriteFile), staging =>
        {
            File.WriteAllBytes(Path.Combine(staging, ManifestName), WithSprite(root, sprite));
            PetFiles.Copy(spriteFile, Path.Combine(staging, sprite), MaxSheet, PetProblem.SpriteMissing);
        });
    }

    public string ReadManifest(string id) =>
        PetFiles.ReadText(Path.Combine(FolderOf(id), ManifestName), MaxText, PetProblem.NotFound);

    public void SaveManifest(string id, string json)
    {
        if (IsBundled(id)) throw new PetException(PetProblem.ReadOnly, $"{id} is part of At-Pet");
        byte[] content = Encoding.UTF8.GetBytes(json);
        if (content.Length > MaxText) throw new PetException(PetProblem.TooLarge, "pet.json is too large");
        lock (changes)
        {
            string folder = FolderOf(id), manifest = Path.Combine(folder, ManifestName);
            if (!File.Exists(manifest)) throw new PetException(PetProblem.NotFound, $"No such pet: {id}");
            PetFiles.RefuseLink(manifest);
            Define(id, folder, PetJson.Parse(json));
            AtomicFile.Write(manifest, content);
        }
    }

    /// <summary>All or nothing: fails with an <see cref="IOException"/> while one of the pet's files is in use.</summary>
    /// <returns>False when there is no imported pet with this id.</returns>
    public bool Delete(string id)
    {
        if (!IsSafeName(id) || IsBundled(id)) return false;
        lock (changes)
        {
            string folder = Path.Combine(paths.PetsDirectory, id);
            if (!Directory.Exists(folder) || PetFiles.IsLinked(paths.PetsDirectory) || PetFiles.IsLinked(folder)) return false;
            string trash = NewStagingPath();
            PetFiles.TryMoveFolder(folder, trash);
            PetFiles.DeleteFolder(trash);
            try { ResetQuotes(id); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return true;
        }
    }

    /// <param name="petId">Null replaces the pack shared by all pets.</param>
    public void ImportQuotes(string file, string? petId)
    {
        if (petId != null && !IsSafeName(petId)) throw new PetException(PetProblem.InvalidId, $"Invalid pet id: {petId}");
        string text = PetFiles.ReadText(file, MaxText, PetProblem.NotFound);
        if (QuotePack.Parse(PetJson.Parse(text)).IsEmpty)
            throw new PetException(PetProblem.NoQuotes, "The file has no lines in a known category");

        string target = petId == null ? paths.GlobalQuotesFile : QuotesFileOf(petId);
        string folder = Path.GetDirectoryName(target)!;
        lock (changes)
        {
            Directory.CreateDirectory(folder);
            PetFiles.RefuseLink(folder);
            PetFiles.RefuseLink(target);
            AtomicFile.Write(target, Encoding.UTF8.GetBytes(text));
        }
    }

    public bool HasOwnQuotes(string petId) => IsSafeName(petId) && File.Exists(QuotesFileOf(petId));

    public bool ResetQuotes(string petId)
    {
        if (!HasOwnQuotes(petId) || PetFiles.IsLinked(QuotesFileOf(petId))) return false;
        File.Delete(QuotesFileOf(petId));
        return true;
    }

    string QuotesFileOf(string id) => Path.Combine(paths.PetQuotesDirectory, Uri.EscapeDataString(id) + ".json");

    string NewStagingPath() => Path.Combine(paths.PetsDirectory, StagingPrefix + Guid.NewGuid().ToString("N"));

    string FolderOf(string id)
    {
        if (!IsSafeName(id)) throw new PetException(PetProblem.InvalidId, $"Invalid pet id: {id}");
        if (IsBundled(id)) return Path.Combine(paths.BundledPetsDirectory, Bundled.First(entry => entry.Pet.Id == id).Folder);
        PetFiles.RefuseLink(paths.PetsDirectory);
        string folder = Path.Combine(paths.PetsDirectory, id);
        PetFiles.RefuseLink(folder);
        return folder;
    }

    string? TryReadName(string id)
    {
        try { return PetManifest.NameOf(PetJson.Parse(ReadManifest(id))); }
        catch (Exception ex) when (ex is PetException or IOException or UnauthorizedAccessException) { return null; }
    }

    static PetDefinition Define(string id, string folder, JsonElement root)
    {
        string path = Path.Combine(folder, PetManifest.SpriteOf(root));
        using var image = PetFiles.Open(path, MaxSheet, PetProblem.SpriteMissing);
        var sheet = ReadHeader(image).Size;
        // The original still has transparent padding. Keep the file intact and show the occupied area.
        bool clawdStill = id == Clawd && sheet == new PixelSize(2750, 1850);
        var manifest = PetManifest.Parse(root, sheet, minScale: clawdStill ? .05 : .25);
        clawdStill &= manifest.Cell == sheet;
        return new()
        {
            Id = id, Name = PetManifest.NameOf(root) ?? id, SheetPath = path, Sheet = sheet,
            Cell = clawdStill ? new PixelSize(1600, 900) : manifest.Cell,
            Origin = clawdStill ? new PixelPoint(540, 950) : default,
            Scale = manifest.Scale, Clips = manifest.Clips, DefaultClip = manifest.DefaultClip, Quotes = QuoteBook.Empty
        };
    }

    static ImageHeader ReadHeader(FileStream image)
    {
        var header = ImageHeader.Read(image) ??
            throw new PetException(PetProblem.UnsupportedImage, $"Not a readable PNG, JPEG, GIF, BMP or WebP image: {image.Name}");
        return ImageEnd.IsThere(image, header.Extension) ? header
            : throw new PetException(PetProblem.IncompleteImage, $"The end of the image is missing: {image.Name}");
    }

    QuoteBook ReadQuotes(string id, string folder, JsonElement root, AppLanguage language)
    {
        List<QuotePack> packs = [];
        foreach (string file in (string[])[QuotesFileOf(id), paths.GlobalQuotesFile, Path.Combine(folder, QuotesName)])
        {
            if (!File.Exists(file) || PetFiles.IsLinked(Path.GetDirectoryName(file)!)) continue;
            // A broken optional quote pack must not keep the pet off the desktop.
            try { packs.Add(QuotePack.Parse(PetJson.Parse(PetFiles.ReadText(file, MaxText, PetProblem.NotFound)))); }
            catch (Exception ex) when (ex is PetException or IOException or UnauthorizedAccessException) { }
        }
        var poke = QuotePack.ReadLines(root.Field("quotes"));
        return QuotePack.Resolve(packs, poke.IsEmpty ? QuotePack.ReadLines(root.Field("pokeQuotes")) : poke, language);
    }

    string Import(string fallbackName, Action<string> stage)
    {
        lock (changes)
        {
            Directory.CreateDirectory(paths.PetsDirectory);
            PetFiles.RefuseLink(paths.PetsDirectory);
            RemoveAbandonedStaging();
            string staging = NewStagingPath();
            try
            {
                Directory.CreateDirectory(staging);
                stage(staging);
                var root = PetJson.Parse(PetFiles.ReadText(Path.Combine(staging, ManifestName), MaxText, PetProblem.NotFound));
                Define(fallbackName, staging, root);
                return Publish(staging, PetManifest.NameOf(root) ?? fallbackName);
            }
            finally { PetFiles.DeleteFolder(staging); }
        }
    }

    /// <summary>The rename itself claims the id, so two imports can never end up in one folder.</summary>
    string Publish(string staging, string name)
    {
        string preferred = SafeId(name);
        for (int copy = 1; ; copy++)
        {
            string id = copy == 1 ? preferred : $"{preferred}-{copy}";
            string target = Path.Combine(paths.PetsDirectory, id);
            // File names ignore case, so "Default" would share its quote file with the bundled "default".
            if (Bundled.Any(entry => entry.Pet.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) || Path.Exists(target)) continue;
            if (PetFiles.TryMoveFolder(staging, target)) return id;
        }
    }

    static string SafeId(string name)
    {
        StringBuilder id = new();
        int left = MaxIdLength;
        foreach (var rune in name.EnumerateRunes())
        {
            string text = rune.IsBmp && IsForbidden((char)rune.Value) ? "-" : rune.ToString();
            left -= Uri.EscapeDataString(text).Length;
            if (left < 0) break;
            id.Append(text);
        }
        string safe = id.ToString().Trim(' ', '.');
        return IsSafeName(safe) ? safe : "custom-pet";
    }

    /// <summary>Left by a crash, or by deleting a pet whose files were still open.</summary>
    void RemoveAbandonedStaging()
    {
        foreach (string folder in Directory.EnumerateDirectories(paths.PetsDirectory, StagingPrefix + "*").ToList())
            if (DateTime.UtcNow - Directory.GetLastWriteTimeUtc(folder) > TimeSpan.FromHours(1)) PetFiles.DeleteFolder(folder);
    }

    static byte[] WithSprite(JsonElement root, string sprite)
    {
        if (root.ValueKind != JsonValueKind.Object)
            throw new PetException(PetProblem.InvalidJson, "pet.json must contain a JSON object");
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json, new() { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            foreach (var property in root.EnumerateObject())
                if (property.Name is not ("sprite" or "spriteSheet")) property.WriteTo(writer);
            writer.WriteString("sprite", sprite);
            writer.WriteEndObject();
        }
        return json.ToArray();
    }
}
