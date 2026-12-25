using System.Text;
using System.Text.Json;
using AtPet.Gateway.Http;

namespace AtPet.Gateway.Tests.Http;

public sealed class BodyReaderTests
{
    static string Read(byte[] json)
    {
        using var document = BodyReader.Parse(json);
        return document.RootElement.Text("a");
    }

    [Theory]
    [InlineData("""{"a":"\ud83d\ude00 ok"}""", "\ud83d\ude00 ok")]
    [InlineData("""{"a":"cut \ud83d"}""", "cut \ufffd")]
    [InlineData("""{"a":"\ude00 \ud83d x"}""", "\ufffd \ufffd x")]
    [InlineData("""{"a":"\ud83d\ud83d\ude00"}""", "\ufffd\ud83d\ude00")]
    [InlineData("""{"a":"C:\\ud83d\\"}""", """C:\ud83d\""")]
    [InlineData("""{"a":"\u0041\n"}""", "A")]
    public void Halved_emoji_become_replacement_characters(string json, string expected) =>
        Assert.Equal(expected, Read(Encoding.UTF8.GetBytes(json)));

    [Fact]
    public void Accepts_latin1_and_a_byte_order_mark()
    {
        Assert.Equal("caf\ufffd", Read(Encoding.Latin1.GetBytes("""{"a":"café"}""")));
        Assert.Equal("ok", Read([.. Encoding.UTF8.Preamble, .. """{"a":"ok"}"""u8]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("""{"a":1,}""")]
    [InlineData("""{"a":"\ud8"}""")]
    [InlineData("{} {}")]
    public void Refuses_what_is_not_json(string json) =>
        Assert.ThrowsAny<JsonException>(() => BodyReader.Parse(Encoding.UTF8.GetBytes(json)));
}
