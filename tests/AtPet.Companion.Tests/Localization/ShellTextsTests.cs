using System.Collections;
using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using AtPet.Companion.Localization;
using AtPet.Core.Pets;

namespace AtPet.Companion.Tests.Localization;

/// <summary>A missing or mismatched text is only noticed when somebody looks at that page in that language.</summary>
public sealed partial class ShellTextsTests
{
    public static TheoryData<string> Files => ["Shell", "Stage"];

    static readonly string[] States = ["thinking", "tool", "tools", "permission", "work", "review", "done", "cancelled", "error"];

    [GeneratedRegex(@"\{\d+(:[^}]*)?\}")]
    private static partial Regex Placeholder();

    /// <summary>In XAML, <c>Strings.Get('Key')</c>.</summary>
    [GeneratedRegex(@"Strings\.Get\('(\w+)'\)")]
    private static partial Regex XamlKey();

    /// <summary>In code, any literal that looks like a key, because keys are often chosen by a condition.</summary>
    [GeneratedRegex(@"""((?:App|Shell|Dialog|Pets|Editor|Quotes|Problem|Clip|Gateway|Agents|Agent|Setup|Tasks|Tokens|Plugins|State|General|Prompt|Menu|Pet|Tray)_\w*)""")]
    private static partial Regex CodeKey();

    static Dictionary<string, string> Read(string file, string culture)
    {
        var resources = new ResourceManager("AtPet.Companion.Localization." + file, typeof(Texts).Assembly);
        var set = resources.GetResourceSet(CultureInfo.GetCultureInfo(culture), createIfNotExists: true, tryParents: culture == "en")!;
        return set.Cast<DictionaryEntry>().ToDictionary(entry => (string)entry.Key, entry => (string)entry.Value!);
    }

    static string Repository([CallerFilePath] string thisFile = "") => Path.GetFullPath("../../..", Path.GetDirectoryName(thisFile)!);

    static IEnumerable<(string File, string Key)> UsedKeys()
    {
        foreach (string project in (string[])["AtPet.Companion", "AtPet.WinUI"])
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(Repository(), "src", project), "*", SearchOption.AllDirectories))
            {
                var pattern = Path.GetExtension(file) switch { ".xaml" => XamlKey(), ".cs" => CodeKey(), _ => null };
                if (pattern == null) continue;
                foreach (Match match in pattern.Matches(File.ReadAllText(file))) yield return (Path.GetFileName(file), match.Groups[1].Value);
            }
        }
    }

    [Theory, MemberData(nameof(Files))]
    public void Both_languages_have_the_same_keys_and_placeholders(string file)
    {
        var (english, chinese) = (Read(file, "en"), Read(file, "zh-Hans"));
        Assert.Equal(english.Keys.Order(StringComparer.Ordinal), chinese.Keys.Order(StringComparer.Ordinal));
        foreach (var (key, text) in english)
        {
            Assert.False(string.IsNullOrWhiteSpace(text), key);
            Assert.False(string.IsNullOrWhiteSpace(chinese[key]), key);
            Assert.True(Placeholders(text).SequenceEqual(Placeholders(chinese[key])), $"{key} has other placeholders in Chinese.");
        }

        static IEnumerable<string> Placeholders(string text) => Placeholder().Matches(text).Select(match => match.Value).Order(StringComparer.Ordinal);
    }

    [Fact]
    public void Every_key_in_use_exists()
    {
        var known = Read("Shell", "en").Keys.Concat(Read("Stage", "en").Keys).ToHashSet();
        var used = UsedKeys().ToList();
        Assert.True(used.Count > 150, $"Only {used.Count} uses were found, so the search itself is broken.");
        // A key that ends with an underscore is completed at run time, which the test below covers.
        Assert.DoesNotContain(used, use => !use.Key.EndsWith('_') && !known.Contains(use.Key));
    }

    [Fact]
    public void Every_shell_text_is_used()
    {
        var used = UsedKeys().Select(use => use.Key).ToHashSet();
        string[] prefixes = [.. used.Where(key => key.EndsWith('_'))];
        Assert.DoesNotContain(Read("Shell", "en").Keys,
            key => !used.Contains(key) && !prefixes.Any(prefix => key.StartsWith(prefix, StringComparison.Ordinal)));
    }

    /// <summary>What the menu offers has the same name where it leads.</summary>
    [Theory]
    [InlineData("Menu_Tasks", "Shell_Tasks")]
    [InlineData("Menu_Roam", "General_Roam")]
    [InlineData("Menu_Gravity", "General_Gravity")]
    [InlineData("Menu_Sleep", "Clip_sleep")]
    public void The_menu_uses_the_words_of_the_pages(string menu, string page)
    {
        foreach (string culture in (string[])["en", "zh-Hans"])
            Assert.Equal(Read("Shell", culture)[page], Read("Stage", culture)[menu]);
    }

    [Fact]
    public void Texts_that_are_chosen_at_run_time_exist()
    {
        var known = Read("Shell", "en").Keys.ToHashSet();
        Assert.All(Enum.GetNames<PetProblem>(), problem => Assert.Contains("Problem_" + problem, known));
        Assert.All(States, state => Assert.Contains("State_" + state, known));
    }
}
