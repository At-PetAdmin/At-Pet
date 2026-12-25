using AtPet.Companion.ViewModels;

namespace AtPet.Companion.Tests.ViewModels;

public sealed class UntrustedTextTests
{
    [Theory]
    [InlineData("echo \u202Emoc.elpmaxe\u202C", "echo [U+202E]moc.elpmaxe[U+202C]")]
    [InlineData("rm\u200B -rf", "rm[U+200B] -rf")]
    [InlineData("a\u2066b\u2069", "a[U+2066]b[U+2069]")]
    [InlineData("a\0b\u001Bc\u007Fd", "a[U+0000]b[U+001B]c[U+007F]d")]
    [InlineData("a\rb", "a[U+000D]b")]
    [InlineData("a\u2028b", "a[U+2028]b")]
    [InlineData("rm\u00A0-rf\u2003/", "rm[U+00A0]-rf[U+2003]/")]
    [InlineData("a\u3164b\u2800c", "a[U+3164]b[U+2800]c")]
    [InlineData("a\U000E0041b", "a[U+E0041]b")]
    [InlineData("\uFEFFa\uE000", "[U+FEFF]a[U+E000]")]
    [InlineData("a\uFE0F", "a[U+FE0F]")]
    [InlineData("a\u200Db", "a[U+200D]b")]
    public void Characters_nobody_can_see_are_named(string text, string shown)
    {
        var untrusted = UntrustedText.Of(text);
        Assert.Equal(shown, untrusted.Text);
        Assert.True(untrusted.HasRevealed);
    }

    [Theory]
    [InlineData("git commit -m \"fix\"\n\tgit push")]
    [InlineData("rm -rf ./build && echo done")]
    [InlineData("删除　整个文件夹？")]
    [InlineData("Grüße, naïve café, Ελληνικά, עברית, हिन्दी")]
    [InlineData("👍🏽 ❤️ 👩‍💻 👨‍👩‍👧 1️⃣ 🏳️‍🌈")]
    [InlineData("")]
    public void Ordinary_text_stays_as_it_is(string text)
    {
        var untrusted = UntrustedText.Of(text);
        Assert.Equal(text, untrusted.Text);
        Assert.False(untrusted.HasRevealed);
    }

    [Fact]
    public void Half_an_emoji_is_replaced_visibly() => Assert.Equal("a\uFFFDb", UntrustedText.Of("a\uD83Db").Text);

    [Fact]
    public void Windows_line_ends_are_ordinary() => Assert.Equal("a\nb", UntrustedText.Of("a\r\nb").Text);

    [Fact]
    public void Parts_tell_codes_from_text_that_only_looks_like_one()
    {
        var parts = UntrustedText.Of("[U+202E]\u202E").Parts;
        Assert.Equal([new("[U+202E]", false), new TextPart("[U+202E]", true)], parts);
    }

    [Fact]
    public void A_line_has_no_line_break() => Assert.Equal("Read[U+000A]Write", UntrustedText.Line("Read\nWrite"));

    [Fact]
    public void A_summary_joins_lines() => Assert.Equal("first second [U+202E]", UntrustedText.Summary("first\r\n\n\t second\t\u202E\n"));
}
