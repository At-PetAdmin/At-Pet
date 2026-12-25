using System.Text.Json;
using AtPet.Bridge.Json;

namespace AtPet.Bridge.Tests.Json;

/// <summary>Expected values were printed by Node's JSON.stringify(JSON.parse(text)).</summary>
public sealed class JsonTextTests
{
    [Theory]
    [InlineData("-0", "0")]
    [InlineData("1.50", "1.5")]
    [InlineData("1e3", "1000")]
    [InlineData("100000000000000000000", "100000000000000000000")]
    [InlineData("1E21", "1e+21")]
    [InlineData("-1.25e+22", "-1.25e+22")]
    [InlineData("123456789012345678", "123456789012345680")]
    [InlineData("1234567890123456.7", "1234567890123456.8")]
    [InlineData("0.000001", "0.000001")]
    [InlineData("-0.0000015", "-0.0000015")]
    [InlineData("0.0000001", "1e-7")]
    [InlineData("5e-324", "5e-324")]
    [InlineData("1.7976931348623157e308", "1.7976931348623157e+308")]
    [InlineData("1e999", "null")]
    public void Numbers_are_written_like_JavaScript(string json, string expected) =>
        Assert.Equal(expected, JsonText.Write(JsonText.Parse(json)));

    [Theory]
    [InlineData("""  { "b" : 1 , "a" : [ true , null , { } , [ ] ] }  """, """{"b":1,"a":[true,null,{},[]]}""")]
    [InlineData("""{"z":1,"10":2,"2":3,"01":4,"a":5,"z":6}""", """{"2":3,"10":2,"z":6,"01":4,"a":5}""")]
    [InlineData(""" "\u0000\u001f\u007f\b\f\n\r\t\/\"\\" """, "\"\\u0000\\u001f\u007f\\b\\f\\n\\r\\t/\\\"\\\\\"")]
    [InlineData(""" "\u6f22\u2028<b>&'+\ud83d\ude00" """, "\"漢\u2028<b>&'+😀\"")]
    [InlineData(""" "half \ud83d, \ude00 other" """, """ "half \ud83d, \ude00 other" """)]
    public void Structure_and_text_are_written_like_JavaScript(string json, string expected) =>
        Assert.Equal(expected.Trim(' '), JsonText.Write(JsonText.Parse(json)));

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("""{"a":1,}""")]
    [InlineData("{'a':1}")]
    [InlineData("""{"a":1} x""")]
    [InlineData("01")]
    [InlineData("\"\t\"")]
    public void Anything_but_one_value_is_refused(string json) => Assert.ThrowsAny<JsonException>(() => JsonText.Parse(json));

    [Fact]
    public void Absurd_nesting_is_an_error_and_not_a_crash() =>
        Assert.ThrowsAny<JsonException>(() => JsonText.Parse(new string('[', 100_000)));

    [Theory]
    [InlineData("PreToolUse", "pretooluse")]
    [InlineData("tool.execute.after", "toolexecuteafter")]
    [InlineData("  GitHub-Copilot_2 ", "githubcopilot2")]
    [InlineData("漢字", "")]
    [InlineData(null, "")]
    public void Names_are_compared_without_case_and_punctuation(string? name, string expected) =>
        Assert.Equal(expected, JsText.Normalize(name));

    [Theory]
    [InlineData(""" "  hi \ufeff\u00a0" """, "hi")]
    [InlineData(""" "\u0085x\u0085" """, "\u0085x\u0085")]
    [InlineData("7", "7")]
    [InlineData("true", "true")]
    [InlineData("""{ "a" : 1 }""", """{"a":1}""")]
    [InlineData("[]", "[]")]
    [InlineData("null", "")]
    public void Values_have_a_compact_text(string json, string expected) => Assert.Equal(expected, JsonText.Parse(json).ToText());
}
