using System.Collections.Immutable;
using System.Text.Json;
using AtPet.Core.Settings;

namespace AtPet.Core.Pets;

/// <summary>One quote file: language, then category, then lines.</summary>
internal sealed class QuotePack
{
    static readonly Dictionary<string, QuoteCategory> Categories = new(StringComparer.OrdinalIgnoreCase)
    {
        ["poke"] = QuoteCategory.Poke, ["poked"] = QuoteCategory.Poke, ["interact"] = QuoteCategory.Poke,
        ["click"] = QuoteCategory.Poke,
        ["done"] = QuoteCategory.Done, ["completed"] = QuoteCategory.Done, ["completion"] = QuoteCategory.Done,
        ["finished"] = QuoteCategory.Done,
        ["error"] = QuoteCategory.Error, ["failed"] = QuoteCategory.Error, ["failure"] = QuoteCategory.Error,
        ["cancel"] = QuoteCategory.Cancel, ["cancelled"] = QuoteCategory.Cancel, ["canceled"] = QuoteCategory.Cancel,
        ["aborted"] = QuoteCategory.Cancel,
        ["idle"] = QuoteCategory.Idle, ["waiting"] = QuoteCategory.Idle, ["random"] = QuoteCategory.Idle
    };

    readonly OrderedDictionary<(string Language, QuoteCategory Category), ImmutableArray<string>> lines = [];

    public bool IsEmpty => lines.Count == 0;

    public static QuotePack Parse(JsonElement root)
    {
        QuotePack pack = new();
        if (root.ValueKind != JsonValueKind.Object) return pack;
        foreach (var language in root.EnumerateObject())
        {
            string tag = language.Name.Trim().Replace('-', '_').ToLowerInvariant();
            if (tag.Length == 0 || language.Value.ValueKind != JsonValueKind.Object) continue;
            foreach (var property in language.Value.EnumerateObject())
                if (Categories.TryGetValue(property.Name.Trim(), out var category) &&
                    ReadLines(property.Value) is { Length: > 0 } found)
                    pack.lines[(tag, category)] =
                        [.. pack.lines.GetValueOrDefault((tag, category), []).Union(found)];
        }
        return pack;
    }

    /// <summary>A text, an object with "text", or a list of either. Every line of a text counts on its own.</summary>
    public static ImmutableArray<string> ReadLines(JsonElement value)
    {
        IEnumerable<JsonElement> items = value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : [value];
        return [.. items
            .Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() : item.Text("text"))
            .SelectMany(text => (text ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Distinct()];
    }

    /// <summary>The first pack that has a category wins, in whatever language it offers.</summary>
    /// <param name="poke">Lines from pet.json, for pets without a quote file.</param>
    public static QuoteBook Resolve(IReadOnlyList<QuotePack> packs, ImmutableArray<string> poke, AppLanguage language)
    {
        var book = ImmutableDictionary.CreateBuilder<QuoteCategory, ImmutableArray<string>>();
        if (poke.Length > 0) book[QuoteCategory.Poke] = poke;
        foreach (var category in Enum.GetValues<QuoteCategory>())
            if (packs.Select(pack => pack.Find(language, category)).FirstOrDefault(found => !found.IsDefault) is { IsDefault: false } best)
                book[category] = best;
        return new(book.ToImmutable());
    }

    ImmutableArray<string> Find(AppLanguage language, QuoteCategory category)
    {
        string[] preferred = language == AppLanguage.Chinese ? ["zh_cn", "zh", "en"] : ["en", "zh_cn"];
        foreach (string tag in preferred)
            if (lines.TryGetValue((tag, category), out var found)) return found;
        return lines.FirstOrDefault(entry => entry.Key.Category == category).Value;
    }
}
