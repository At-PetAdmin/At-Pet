namespace AtPet.Companion.ViewModels;

/// <summary>Something the search box in the title bar leads to.</summary>
/// <param name="Place">Where it is, in the words of the navigation.</param>
/// <param name="Page">Null when this only says that nothing was found.</param>
/// <param name="Pet">The pet to select. Anything else has <paramref name="Name"/> as its header on the page.</param>
public sealed record SearchResult(string Name, string Place, ShellPage? Page, PetItem? Pet = null)
{
    /// <summary>What a screen reader says.</summary>
    public override string ToString() => Place == "" ? Name : $"{Name}, {Place}";
}

/// <summary>Finds pets, Agents and settings by name, in the language of the window.</summary>
internal static class ShellSearch
{
    const int MostResults = 8;

    static readonly string[] GatewaySettings =
        ["Gateway_Title", "Gateway_Receive", "Gateway_Forward", "Gateway_Subagents", "Gateway_Key", "Gateway_Port"];

    static readonly string[] GeneralSettings =
        ["General_Roam", "General_WindowDocking", "General_Gravity", "General_Theme", "General_Language", "General_Data"];

    public static IReadOnlyList<SearchResult> Find(ShellViewModel shell, string text)
    {
        text = text.Trim();
        if (text == "") return [];
        // Names that start with the text come first. OrderBy keeps the order of the pages otherwise.
        SearchResult[] found =
        [
            .. Everything(shell)
                .Select(result => (Result: result, Rank: Rank(result.Name, text)))
                .Where(match => match.Rank != null)
                .OrderBy(match => match.Rank)
                .Select(match => match.Result)
                .Take(MostResults)
        ];
        return found is [] ? [new(shell.Strings.Format("Shell_SearchNothing", text), "", null)] : found;
    }

    static IEnumerable<SearchResult> Everything(ShellViewModel shell)
    {
        var strings = shell.Strings;
        string pets = strings.Get("Shell_Pets"), agents = strings.Get("Shell_Agents"), general = strings.Get("Shell_General");
        yield return new(strings.Get("Shell_Tokens"), "", ShellPage.Tokens);
        yield return new(strings.Get("Shell_Plugins"), "", ShellPage.Plugins);
        foreach (var pet in shell.Pets.Pets) yield return new(pet.Name, pets, ShellPage.Pets, pet);
        foreach (var agent in shell.Agents.All) yield return new(agent.Name, agents, ShellPage.Agents);
        foreach (string key in GatewaySettings) yield return new(strings.Get(key), agents, ShellPage.Agents);
        foreach (string key in GeneralSettings) yield return new(strings.Get(key), general, ShellPage.General);
        yield return new(strings.Get("General_Updates"), general, ShellPage.General);
    }

    /// <summary>0 for the start of the name, 1 for the start of a later word, 2 for anywhere else.</summary>
    static int? Rank(string name, string text)
    {
        int? best = null;
        for (int at = 0; (at = name.IndexOf(text, at, StringComparison.OrdinalIgnoreCase)) >= 0; at++)
        {
            int rank = at == 0 ? 0 : char.IsLetterOrDigit(name[at - 1]) ? 2 : 1;
            if (best == null || rank < best) best = rank;
        }
        return best;
    }
}
