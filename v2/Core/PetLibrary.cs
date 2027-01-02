using System.Text.Json;
using System.Text.Json.Nodes;

namespace AtPet;

public record Clip(string Name, int[] Frames, int Fps);

public sealed record Pet(string Id, string Name, string Sprite, int Width, int Height,
    double Scale, string Default, IReadOnlyDictionary<string, Clip> Clips, string[] Quotes,
    IReadOnlyDictionary<string, string[]>? QuoteCategories = null, int DefaultFps = 8)
{
    public Clip Walk(bool left)
    {
        string[] names = left ? ["walkLeft", "walk_left", "walk-left", "walk"]
                              : ["walkRight", "walk_right", "walk-right", "walk"];
        foreach (var name in names)
            if (Clips.TryGetValue(name, out var clip)) return clip;
        return Clips[Default];
    }

    public string[] QuotesFor(string category)
    {
        string key = PetLibrary.CanonicalQuoteCategory(category) ?? category;
        if (QuoteCategories != null && QuoteCategories.TryGetValue(key, out var lines) && lines.Length > 0)
            return lines;
        return key == "poke" ? Quotes : [];
    }

    public string? PickQuote(string category, string? avoid = null)
    {
        var lines = QuotesFor(category);
        if (lines.Length == 0) return null;
        if (lines.Length == 1) return lines[0];
        var pool = avoid != null ? lines.Where(x => x != avoid).ToArray() : lines;
        if (pool.Length == 0) pool = lines;
        return pool[Random.Shared.Next(pool.Length)];
    }
}

public sealed class PetLibrary(string assets, string data)
{
    public const string ClawdId = "builtin-clawd";
    public const string DefaultId = ClawdId;

    private static readonly Dictionary<string, string> Bundled = new()
    {
        [ClawdId] = "clawd",
        ["default"] = "", ["builtin-chatgpt"] = "chatgpt", ["builtin-claude"] = "claude",
        ["builtin-deepseek"] = "deepseek", ["builtin-gemini"] = "gemini"
    };
    private static readonly string[] Rows = ["idle", "walk", "sleep", "thinking", "work", "review",
        "error", "done", "cancelled", "tool", "interact", "permission"];
    private static readonly string[] Categories = ["poke", "done", "error", "cancel", "idle"];
    private static readonly Dictionary<string, string> CategoryAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["poke"] = "poke", ["poked"] = "poke", ["interact"] = "poke", ["click"] = "poke",
        ["done"] = "done", ["completed"] = "done", ["completion"] = "done", ["finished"] = "done",
        ["error"] = "error", ["failed"] = "error", ["failure"] = "error",
        ["cancel"] = "cancel", ["cancelled"] = "cancel", ["canceled"] = "cancel", ["aborted"] = "cancel",
        ["idle"] = "idle", ["waiting"] = "idle", ["random"] = "idle"
    };

    private readonly string library = Path.Combine(data, "pets");

    public static bool IsBundled(string id) => Bundled.ContainsKey(id);

    public static string? CanonicalQuoteCategory(string? name) =>
        name != null && CategoryAliases.TryGetValue(name.Trim(), out var canonical) ? canonical : null;

    public static bool SafeName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 255 && !name.EndsWith('.') &&
        !name.EndsWith(' ') && !name.Any(c => char.IsControl(c) || c is '/' or '\\' or ':' or '\0') &&
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    private static bool Linked(string path) =>
        File.Exists(path) || Directory.Exists(path)
            ? (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0
            : false;

    public string? CustomConfigPath(string id)
    {
        if (!SafeName(id) || IsBundled(id)) return null;
        string path = Path.Combine(library, id, "pet.json");
        return File.Exists(path) && !Linked(library) && !Linked(Path.Combine(library, id)) && !Linked(path)
            ? path : null;
    }

    public string PetQuotesPath(string id) =>
        Path.Combine(data, "pet-quotes", Uri.EscapeDataString(id) + ".json");

    public string GlobalQuotesPath => Path.Combine(data, "quotes.json");

    public string? BundledQuotesPath(string id) =>
        Bundled.TryGetValue(id, out var sub) ? Path.Combine(assets, sub, "quotes.json") : null;

    public (bool Exists, int QuoteCount, int LanguageCount) InspectQuotePack(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || Linked(path)) return (false, 0, 0);
        var parent = Path.GetDirectoryName(path);
        if (parent != null && Linked(parent)) return (false, 0, 0);
        try
        {
            var parsed = ParseQuotePack(ReadJson(path));
            int languages = 0, quotes = 0;
            foreach (var cats in parsed.Values)
            {
                int langTotal = cats.Values.Sum(lines => lines.Length);
                if (langTotal > 0)
                {
                    languages++;
                    quotes += langTotal;
                }
            }
            return (true, quotes, languages);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return (true, 0, 0);
        }
    }

    public string? CustomPetName(string id)
    {
        var configPath = CustomConfigPath(id);
        if (configPath == null) return null;
        try
        {
            return ReadJson(configPath).Text("name") ?? id;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return id;
        }
    }

    public (string? SpritePath, int Width, int Height) PeekPortrait(string id)
    {
        if (!SafeName(id)) return (null, 0, 0);
        bool bundled = Bundled.TryGetValue(id, out var sub);
        string dir = bundled ? Path.Combine(assets, sub!) : Path.Combine(library, id);
        if ((!bundled && Linked(library)) || !Directory.Exists(dir) || Linked(dir)) return (null, 0, 0);
        try
        {
            var root = ReadJson(Path.Combine(dir, "pet.json"));
            var file = root.Text("sprite") ?? root.Text("spriteSheet");
            if (!SafeName(file)) return (null, 0, 0);
            string sprite = Path.Combine(dir, file!);
            if (!File.Exists(sprite) || Linked(sprite) || new FileInfo(sprite).Length > 64 * 1024 * 1024)
                return (null, 0, 0);
            var cell = root.Field("cell");
            bool pair = cell.ValueKind == JsonValueKind.Array && cell.GetArrayLength() >= 2;
            int w = root.Field("frameWidth").Number();
            if (w <= 0) w = (pair ? cell[0] : cell.Field("width")).Number();
            if (w <= 0) w = 128;
            int h = root.Field("frameHeight").Number();
            if (h <= 0) h = (pair ? cell[1] : cell.Field("height")).Number();
            if (h <= 0) h = 128;
            return (sprite, Math.Clamp(w, 1, 4096), Math.Clamp(h, 1, 4096));
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return (null, 0, 0);
        }
    }

    public IEnumerable<string> Ids()
    {
        foreach (var id in Bundled.Keys) yield return id;
        if (!Directory.Exists(library) || Linked(library)) yield break;
        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
        foreach (var folder in Directory.EnumerateDirectories(library, "*", options).Order())
        {
            var id = Path.GetFileName(folder);
            if (SafeName(id) && !Bundled.ContainsKey(id) && File.Exists(Path.Combine(folder, "pet.json")))
                yield return id;
        }
    }

    static JsonElement ReadJson(string path)
    {
        if (Linked(path)) throw new InvalidDataException("Linked file");
        using var stream = File.OpenRead(path);
        if (stream.Length > 2 * 1024 * 1024) throw new InvalidDataException("Oversized definition");
        using var reader = new StreamReader(stream);
        using var doc = JsonDocument.Parse(reader.ReadToEnd());
        return doc.RootElement.Clone();
    }

    // Validate the atlas header before decoding the full bitmap.
    public Pet Load(string id, string language, Func<string, (int Width, int Height)> dimensions)
    {
        if (!SafeName(id)) throw new InvalidDataException("Invalid pet id");
        var bundled = Bundled.TryGetValue(id, out var sub);
        var dir = bundled ? Path.Combine(assets, sub!) : Path.Combine(library, id);
        if ((!bundled && Linked(library)) || Linked(dir)) throw new InvalidDataException("Linked directory");
        return LoadFromDirectory(id, dir, language, dimensions);
    }

    Pet LoadFromDirectory(string id, string dir, string language, Func<string, (int Width, int Height)> dimensions)
    {
        var root = ReadJson(Path.Combine(dir, "pet.json"));
        var file = root.Text("sprite") ?? root.Text("spriteSheet");
        if (!SafeName(file)) throw new InvalidDataException("Invalid sprite filename");
        var sprite = Path.Combine(dir, file!);
        if (!File.Exists(sprite) || Linked(sprite) || new FileInfo(sprite).Length > 64 * 1024 * 1024)
            throw new InvalidDataException("Invalid sprite file");

        var cell = root.Field("cell");
        bool pair = cell.ValueKind == JsonValueKind.Array && cell.GetArrayLength() >= 2;
        int Dimension(string key, int index)
        {
            int value = root.Field("frame" + key).Number();
            if (value <= 0) value = (pair ? cell[index] : cell.Field(key.ToLowerInvariant())).Number();
            return value > 0 ? value : 128;
        }
        int w = Dimension("Width", 0), h = Dimension("Height", 1);
        var (sw, sh) = dimensions(sprite);
        if (w > 4096 || h > 4096 || sw < w || sh < h || (long)sw * sh > 32_000_000)
            throw new InvalidDataException("Invalid atlas size");
        int columns = sw / w, total = columns * (sh / h);
        var scale = root.Field("scale");
        double factor = scale.ValueKind == JsonValueKind.Number ? scale.GetDouble() :
            cell.ValueKind == JsonValueKind.Undefined ? 4 : 1;
        int fps = root.Field("fps").Number(8);
        Dictionary<string, Clip> clips = new();
        void Add(string name, IEnumerable<int> indices, int rate)
        {
            var valid = indices.Take(256).Where(i => i >= 0 && i < total).ToArray();
            if (name.Length is > 0 and <= 128 && valid.Length > 0)
                clips[name] = new(name, valid, Math.Clamp(rate, 1, 30));
        }
        IEnumerable<int> Range(long first, long count)
        {
            if (first < 0 || first >= total || count <= 0) return [];
            return Enumerable.Range((int)first, (int)Math.Min(count, 256));
        }
        var animations = root.Field("animations");
        if (animations.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in animations.EnumerateObject())
            {
                var name = property.Name;
                var spec = property.Value;
                var frames = spec.Field("frames");
                var start = spec.Field("start");
                var end = spec.Field("end");
                int first = start.Number();
                var indices = frames.ValueKind == JsonValueKind.Array
                    ? frames.EnumerateArray().Select(x => x.Number(-1))
                    : start.ValueKind != JsonValueKind.Undefined || end.ValueKind != JsonValueKind.Undefined
                        ? Range(first, (long)end.Number(first) - first + 1)
                        : Range((long)spec.Field("row").Number() * columns, frames.Number(1));
                Add(name, indices, spec.Field("fps").Number(fps));
            }
        }
        var rows = root.Field("row_counts");
        if (clips.Count == 0 && rows.ValueKind == JsonValueKind.Array)
            for (int i = 0; i < Math.Min(Rows.Length, rows.GetArrayLength()); i++)
                Add(Rows[i], Range(i * columns, rows[i].Number()), fps);
        if (clips.Count == 0) Add("idle", [0], fps);
        var initial = root.Text("defaultAnimation") ?? "idle";
        if (!clips.ContainsKey(initial)) initial = clips.ContainsKey("idle") ? "idle" : clips.Keys.First();
        var quoteMap = ResolveQuotes(id, dir, language, root);
        // High-resolution bundled artwork can use a smaller display scale than imported sheets.
        return new(id, root.Text("name") ?? id, sprite, w, h, Math.Clamp(factor, IsBundled(id) ? .05 : .25, 8),
            initial, clips, quoteMap["poke"], quoteMap, Math.Clamp(fps, 1, 30));
    }

    static string NormalizeLanguage(string? lang) =>
        string.IsNullOrWhiteSpace(lang) ? "" : lang.Trim().Replace('-', '_').ToLowerInvariant();

    static string[] ExtractLines(JsonElement value)
    {
        IEnumerable<JsonElement> items = value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : [value];
        List<string> result = [];
        HashSet<string> seen = [];
        foreach (var v in items)
        {
            string? raw = v.ValueKind == JsonValueKind.String ? v.GetString() : v.Text("text");
            if (string.IsNullOrWhiteSpace(raw)) continue;
            foreach (var part in raw.Replace("\r\n", "\n").Split('\n'))
            {
                var line = part.Trim();
                if (line.Length > 0 && seen.Add(line)) result.Add(line);
            }
        }
        return [.. result];
    }

    static Dictionary<string, Dictionary<string, string[]>> ParseQuotePack(JsonElement pack)
    {
        Dictionary<string, Dictionary<string, string[]>> langs = new(StringComparer.Ordinal);
        if (pack.ValueKind != JsonValueKind.Object) return langs;
        foreach (var langProp in pack.EnumerateObject())
        {
            if (langProp.Value.ValueKind != JsonValueKind.Object) continue;
            string langKey = NormalizeLanguage(langProp.Name);
            if (langKey.Length == 0) continue;
            if (!langs.TryGetValue(langKey, out var cats)) langs[langKey] = cats = new(StringComparer.Ordinal);
            foreach (var catProp in langProp.Value.EnumerateObject())
            {
                var canonical = CanonicalQuoteCategory(catProp.Name);
                if (canonical == null) continue;
                var lines = ExtractLines(catProp.Value);
                if (lines.Length == 0) continue;
                if (cats.TryGetValue(canonical, out var existing))
                    cats[canonical] = existing.Concat(lines).Distinct(StringComparer.Ordinal).ToArray();
                else
                    cats[canonical] = lines;
            }
        }
        return langs;
    }

    static string[] PickFromPack(Dictionary<string, Dictionary<string, string[]>> pack, string language, string category)
    {
        if (pack.Count == 0) return [];
        string norm = NormalizeLanguage(language);
        int sep = norm.IndexOf('_');
        string baseLang = sep > 0 ? norm[..sep] : norm;
        string[] order = [norm, baseLang, "en", "zh_cn"];
        foreach (var key in order)
        {
            if (key.Length > 0 && pack.TryGetValue(key, out var cats) &&
                cats.TryGetValue(category, out var lines) && lines.Length > 0)
                return lines;
        }
        foreach (var cats in pack.Values)
        {
            if (cats.TryGetValue(category, out var lines) && lines.Length > 0)
                return lines;
        }
        return [];
    }

    Dictionary<string, string[]> ResolveQuotes(string id, string dir, string language, JsonElement root)
    {
        string[] files = [PetQuotesPath(id), GlobalQuotesPath, Path.Combine(dir, "quotes.json")];
        List<Dictionary<string, Dictionary<string, string[]>>> packs = [];
        foreach (var path in files)
        {
            try
            {
                var parent = Path.GetDirectoryName(path);
                if (!File.Exists(path) || (parent != null && Linked(parent))) continue;
                var parsed = ParseQuotePack(ReadJson(path));
                if (parsed.Count > 0) packs.Add(parsed);
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
            {
                // A broken optional quote pack must not prevent loading the sprite.
            }
        }
        Dictionary<string, string[]> resolved = new(StringComparer.Ordinal);
        foreach (var cat in Categories)
        {
            string[] chosen = [];
            foreach (var pack in packs)
            {
                chosen = PickFromPack(pack, language, cat);
                if (chosen.Length > 0) break;
            }
            if (chosen.Length == 0 && cat == "poke")
            {
                chosen = ExtractLines(root.Field("quotes"));
                if (chosen.Length == 0) chosen = ExtractLines(root.Field("pokeQuotes"));
            }
            resolved[cat] = chosen;
        }
        return resolved;
    }

    public static void ValidateQuotePack(string path)
    {
        var parsed = ParseQuotePack(ReadJson(path));
        if (!parsed.Values.Any(c => c.Values.Any(l => l.Length > 0)))
            throw new InvalidDataException("Quote pack contains no valid lines");
    }

    public void ImportQuotePack(string sourcePath, string? petId = null)
    {
        ValidateQuotePack(sourcePath);
        string dest = petId != null
            ? (SafeName(petId) ? PetQuotesPath(petId) : throw new InvalidDataException("Invalid pet id"))
            : GlobalQuotesPath;
        string dir = Path.GetDirectoryName(dest)!;
        Directory.CreateDirectory(dir);
        if (Linked(dir) || Linked(dest)) throw new InvalidDataException("Linked quote path");
        string temp = dest + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.Copy(sourcePath, temp, overwrite: true);
            File.Move(temp, dest, overwrite: true);
        }
        finally
        {
            try { File.Delete(temp); } catch { }
        }
    }

    public bool ResetPetQuotes(string petId)
    {
        if (!SafeName(petId)) return false;
        string path = PetQuotesPath(petId);
        if (!File.Exists(path) || Linked(path)) return false;
        File.Delete(path);
        return true;
    }

    string UniquePetId(string preferred)
    {
        string cleaned = new(preferred.Trim().Select(c =>
            char.IsControl(c) || c is '/' or '\\' or ':' || Path.GetInvalidFileNameChars().Contains(c) ? '-' : c).ToArray());
        cleaned = cleaned.Trim(' ', '.');
        if (!SafeName(cleaned)) cleaned = "custom-pet";
        string candidate = cleaned;
        for (int n = 2; IsBundled(candidate) || Directory.Exists(Path.Combine(library, candidate)); n++)
            candidate = $"{cleaned}-{n}";
        return candidate;
    }

    public string ImportFolder(string sourceDir, Func<string, (int Width, int Height)> dimensions)
    {
        if (!Directory.Exists(sourceDir) || Linked(sourceDir))
            throw new InvalidDataException("Invalid pet folder");
        var root = ReadJson(Path.Combine(sourceDir, "pet.json"));
        var spriteName = root.Text("sprite") ?? root.Text("spriteSheet");
        if (!SafeName(spriteName)) throw new InvalidDataException("Invalid sprite filename");
        var spriteSource = Path.Combine(sourceDir, spriteName!);
        if (!File.Exists(spriteSource) || Linked(spriteSource) || new FileInfo(spriteSource).Length > 64 * 1024 * 1024)
            throw new InvalidDataException("Invalid sprite file");

        Directory.CreateDirectory(library);
        if (Linked(library)) throw new InvalidDataException("Linked library directory");
        string id = UniquePetId(root.Text("name") ?? Path.GetFileName(sourceDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
        string staging = Path.Combine(library, ".import-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(staging);
            File.Copy(Path.Combine(sourceDir, "pet.json"), Path.Combine(staging, "pet.json"));
            File.Copy(spriteSource, Path.Combine(staging, spriteName!));
            string quotesSrc = Path.Combine(sourceDir, "quotes.json");
            if (File.Exists(quotesSrc) && !Linked(quotesSrc) && new FileInfo(quotesSrc).Length <= 2 * 1024 * 1024)
                File.Copy(quotesSrc, Path.Combine(staging, "quotes.json"));
            LoadFromDirectory(id, staging, "en", dimensions);
            Directory.Move(staging, Path.Combine(library, id));
            return id;
        }
        catch
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
            throw;
        }
    }

    public string ImportFiles(string configPath, string spritePath, Func<string, (int Width, int Height)> dimensions)
    {
        if (!File.Exists(configPath) || Linked(configPath) || !File.Exists(spritePath) || Linked(spritePath))
            throw new InvalidDataException("Missing or linked source file");
        if (new FileInfo(configPath).Length > 2 * 1024 * 1024 || new FileInfo(spritePath).Length > 64 * 1024 * 1024)
            throw new InvalidDataException("Oversized source file");
        var node = JsonNode.Parse(File.ReadAllText(configPath)) as JsonObject
            ?? throw new InvalidDataException("pet.json must be a JSON object");
        string ext = Path.GetExtension(spritePath);
        if (string.IsNullOrWhiteSpace(ext) || !SafeName("spritesheet" + ext)) ext = ".png";
        string targetSprite = "spritesheet" + ext.ToLowerInvariant();
        node["sprite"] = targetSprite;
        node.Remove("spriteSheet");

        Directory.CreateDirectory(library);
        if (Linked(library)) throw new InvalidDataException("Linked library directory");
        string preferred = node["name"]?.GetValue<string>() is { Length: > 0 } n
            ? n : Path.GetFileNameWithoutExtension(spritePath);
        string id = UniquePetId(preferred);
        string staging = Path.Combine(library, ".import-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(staging);
            File.WriteAllText(Path.Combine(staging, "pet.json"),
                node.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            File.Copy(spritePath, Path.Combine(staging, targetSprite));
            LoadFromDirectory(id, staging, "en", dimensions);
            Directory.Move(staging, Path.Combine(library, id));
            return id;
        }
        catch
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
            throw;
        }
    }

    public void SavePetConfig(string id, string jsonText, Func<string, (int Width, int Height)> dimensions)
    {
        string configPath = CustomConfigPath(id) ?? throw new InvalidDataException("Cannot edit bundled or missing pet");
        if (jsonText.Length > 2 * 1024 * 1024) throw new InvalidDataException("Oversized definition");
        string dir = Path.GetDirectoryName(configPath)!;
        string staging = Path.Combine(library, ".edit-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(staging);
            File.WriteAllText(Path.Combine(staging, "pet.json"), jsonText);
            var root = ReadJson(Path.Combine(staging, "pet.json"));
            var spriteName = root.Text("sprite") ?? root.Text("spriteSheet");
            if (!SafeName(spriteName)) throw new InvalidDataException("Invalid sprite filename");
            var spriteSrc = Path.Combine(dir, spriteName!);
            if (!File.Exists(spriteSrc) || Linked(spriteSrc)) throw new InvalidDataException("Sprite file not found");
            File.Copy(spriteSrc, Path.Combine(staging, spriteName!));
            LoadFromDirectory(id, staging, "en", dimensions);
            string temp = configPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, jsonText);
                File.Move(temp, configPath, overwrite: true);
            }
            finally
            {
                try { File.Delete(temp); } catch { }
            }
        }
        finally
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
        }
    }

    public bool DeletePet(string id)
    {
        if (!SafeName(id) || IsBundled(id) || Linked(library)) return false;
        string dir = Path.Combine(library, id);
        if (!Directory.Exists(dir) || Linked(dir)) return false;
        Directory.Delete(dir, recursive: true);
        ResetPetQuotes(id);
        return true;
    }
}

internal static class JsonFields
{
    public static JsonElement Field(this JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var field) ? field : default;

    public static string? Text(this JsonElement value, string key) =>
        value.Field(key) is { ValueKind: JsonValueKind.String } s && !string.IsNullOrWhiteSpace(s.GetString())
            ? s.GetString() : null;

    public static int Number(this JsonElement value, int fallback = 0) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int n) ? n : fallback;
}
