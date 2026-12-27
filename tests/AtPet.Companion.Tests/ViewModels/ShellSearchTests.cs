using AtPet.Companion.Tests.ViewModels.Support;
using AtPet.Companion.ViewModels;
using AtPet.Core.Settings;
using AtPet.Gateway;

namespace AtPet.Companion.Tests.ViewModels;

public sealed class ShellSearchTests
{
    static void Run(Action<ShellViewModel> test) => UiLoop.Run(async ui =>
    {
        await using var shell = await TestShell.OpenAsync(ui);
        test(shell.Shell);
    });

    [Theory, InlineData(""), InlineData("   ")]
    public void Suggests_nothing_without_a_text(string text) => Run(shell => Assert.Empty(shell.Search(text)));

    [Fact]
    public void Finds_usage_and_bundled_plugins_in_both_languages() => Run(shell =>
    {
        Assert.Equal(ShellPage.Tokens, shell.Search("Tokens").First().Page);
        Assert.Equal(ShellPage.Plugins, shell.Search("Plugins").First().Page);
        Assert.Equal(["mimocode", "opencode"], shell.Agents.Plugins.Select(item => item.Key).Order());
        shell.General.Language = (int)AppLanguage.Chinese;
        Assert.Equal(ShellPage.Tokens, shell.Search("上传").First().Page);
        Assert.Equal(ShellPage.Plugins, shell.Search("插件").First().Page);
    });

    [Fact]
    public void Finds_every_agent_on_its_page() => Run(shell =>
    {
        foreach (var agent in AgentCatalog.All)
            Assert.Contains(shell.Search(agent.DisplayName), found => found.Name == agent.DisplayName && found.Page == ShellPage.Agents);
    });

    [Fact]
    public void Finds_a_pet_and_says_which_one() => Run(shell =>
    {
        var pet = shell.Pets.Pets.Single(pet => pet.IsCurrent);
        Assert.Contains(shell.Search(pet.Name), found => found.Pet == pet && found.Page == ShellPage.Pets);
    });

    [Fact]
    public void Ignores_case_and_surrounding_spaces() => Run(shell =>
        Assert.Equal("Claude Code", shell.Search("  cLaUdE c ").First().Name));

    [Fact]
    public void The_start_of_a_name_comes_before_a_later_word_and_the_middle_of_one() => Run(shell =>
    {
        string[] order = ["Command Code", "Claude Code", "ZCode"];
        Assert.Equal(order, shell.Search("co").Select(found => found.Name).Where(order.Contains));
    });

    [Fact]
    public void Finds_settings_in_the_language_of_the_window() => Run(shell =>
    {
        Assert.Equal(ShellPage.General, shell.Search("updates").First().Page);
        Assert.Equal(ShellPage.General, shell.Search("language").Single().Page);
        Assert.Equal(ShellPage.General, shell.Search("theme").Single().Page);
        Assert.Equal(ShellPage.Agents, shell.Search("port").First(found => found.Name == shell.Strings.Get("Gateway_Port")).Page);
        shell.General.Language = (int)AppLanguage.Chinese;
        Assert.Equal(new SearchResult("语言", "通用", ShellPage.General), shell.Search("语言").Single());
        Assert.Equal(new SearchResult("主题", "通用", ShellPage.General), shell.Search("主题").Single());
    });

    [Fact]
    public void Says_so_when_nothing_matches() => Run(shell =>
    {
        var only = shell.Search("zebra crossing").Single();
        Assert.Null(only.Page);
        Assert.Contains("zebra crossing", only.Name);
        Assert.Equal(only.Name, only.ToString());
    });

    [Fact]
    public void The_list_stays_short() => Run(shell => Assert.InRange(shell.Search("e").Count, 2, 8));
}
