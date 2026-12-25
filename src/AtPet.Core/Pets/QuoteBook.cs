using System.Collections.Immutable;

namespace AtPet.Core.Pets;

/// <summary>The lines one pet can say, already resolved for a language.</summary>
public sealed class QuoteBook(ImmutableDictionary<QuoteCategory, ImmutableArray<string>> lines)
{
    public static QuoteBook Empty { get; } = new(ImmutableDictionary<QuoteCategory, ImmutableArray<string>>.Empty);

    public ImmutableArray<string> this[QuoteCategory category] => lines.GetValueOrDefault(category, []);

    /// <summary>Picks a random line, avoiding an immediate repeat when there is a choice.</summary>
    public string? Pick(QuoteCategory category, Random random, string? avoid = null)
    {
        var all = this[category];
        if (all.IsEmpty) return null;
        var fresh = all.Where(line => line != avoid).ToArray();
        return fresh.Length == 0 ? all[0] : fresh[random.Next(fresh.Length)];
    }
}
