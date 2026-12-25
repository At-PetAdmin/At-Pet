using System.Collections.Immutable;
using AtPet.Core.Pets;
using AtPet.Core.Settings;

namespace AtPet.Core.Tests.Pets;

public sealed class QuotePackTests
{
    static QuotePack Pack(string json) => QuotePack.Parse(PetJson.Parse(json));

    static QuoteBook Resolve(AppLanguage language, params string[] packs) => QuotePack.Resolve([.. packs.Select(Pack)], [], language);

    [Theory]
    [InlineData("poked", QuoteCategory.Poke)]
    [InlineData("interact", QuoteCategory.Poke)]
    [InlineData(" Click ", QuoteCategory.Poke)]
    [InlineData("COMPLETED", QuoteCategory.Done)]
    [InlineData("completion", QuoteCategory.Done)]
    [InlineData("finished", QuoteCategory.Done)]
    [InlineData("failed", QuoteCategory.Error)]
    [InlineData("failure", QuoteCategory.Error)]
    [InlineData("cancelled", QuoteCategory.Cancel)]
    [InlineData("canceled", QuoteCategory.Cancel)]
    [InlineData("aborted", QuoteCategory.Cancel)]
    [InlineData("waiting", QuoteCategory.Idle)]
    [InlineData("random", QuoteCategory.Idle)]
    public void Categories_have_aliases(string name, QuoteCategory category) =>
        Assert.Equal(["x"], Resolve(AppLanguage.English, $$$"""{"en":{"{{{name}}}":["x"]}}""")[category]);

    [Fact]
    public void Lines_come_from_texts_objects_and_lists()
    {
        var book = Resolve(AppLanguage.English,
            """{"en":{"poke":[" a ","b\r\nc\n\n",{"text":"d"},{"other":"x"},7,null,"a"],"done":"single","idle":{"text":"object"},"error":[]}}""");
        Assert.Equal(["a", "b", "c", "d"], book[QuoteCategory.Poke]);
        Assert.Equal(["single"], book[QuoteCategory.Done]);
        Assert.Equal(["object"], book[QuoteCategory.Idle]);
        Assert.Empty(book[QuoteCategory.Error]);
    }

    [Fact]
    public void Spellings_of_a_language_and_category_are_merged() =>
        Assert.Equal(["a", "b", "c"], Resolve(AppLanguage.Chinese,
            """{"zh-CN":{"done":["a"],"finished":["b"]},"ZH_cn":{"done":["b","c"]}}""")[QuoteCategory.Done]);

    [Theory]
    [InlineData(AppLanguage.Chinese, """{"en":{"idle":["en"]},"zh":{"idle":["zh"]},"zh_CN":{"idle":["cn"]}}""", "cn")]
    [InlineData(AppLanguage.Chinese, """{"fr":{"idle":["fr"]},"en":{"idle":["en"]},"zh":{"idle":["zh"]}}""", "zh")]
    [InlineData(AppLanguage.Chinese, """{"fr":{"idle":["fr"]},"en":{"idle":["en"]}}""", "en")]
    [InlineData(AppLanguage.English, """{"zh-cn":{"idle":["cn"]},"en":{"idle":["en"]}}""", "en")]
    [InlineData(AppLanguage.English, """{"fr":{"idle":["fr"]},"zh-cn":{"idle":["cn"]}}""", "cn")]
    [InlineData(AppLanguage.English, """{"de":{"done":["x"]},"fr":{"idle":["fr"]},"it":{"idle":["it"]}}""", "fr")]
    public void Missing_languages_fall_back(AppLanguage language, string json, string expected) =>
        Assert.Equal([expected], Resolve(language, json)[QuoteCategory.Idle]);

    [Fact]
    public void Earlier_packs_win_for_each_category()
    {
        ImmutableArray<string> manifest = ["manifest"];
        var book = QuotePack.Resolve([Pack("""{"zh_CN":{"poke":["own"]}}"""), Pack("""{"en":{"poke":["all"],"idle":["all idle"]}}""")],
            manifest, AppLanguage.English);
        Assert.Equal(["own"], book[QuoteCategory.Poke]);
        Assert.Equal(["all idle"], book[QuoteCategory.Idle]);
        Assert.Equal(manifest, QuotePack.Resolve([Pack("""{"en":{"idle":["x"]}}""")], manifest, AppLanguage.English)[QuoteCategory.Poke]);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""{"en":["x"]}""")]
    [InlineData("""{"en":{"unknown":["x"]}}""")]
    [InlineData("""{"en":{"poke":["  "]}}""")]
    [InlineData("""{" ":{"poke":["x"]}}""")]
    public void Packs_without_lines_are_empty(string json) => Assert.True(Pack(json).IsEmpty);

    [Fact]
    public void Picking_avoids_an_immediate_repeat()
    {
        var book = Resolve(AppLanguage.English, """{"en":{"poke":["a","b","c"],"done":["only"]}}""");
        Random random = new(3);
        string? last = null;
        HashSet<string?> seen = [];
        for (int i = 0; i < 100; i++)
        {
            string? line = book.Pick(QuoteCategory.Poke, random, last);
            Assert.NotEqual(last, line);
            seen.Add(last = line);
        }
        Assert.Equal(3, seen.Count);
        Assert.Equal("only", book.Pick(QuoteCategory.Done, random, "only"));
        Assert.Null(book.Pick(QuoteCategory.Error, random));
    }
}
