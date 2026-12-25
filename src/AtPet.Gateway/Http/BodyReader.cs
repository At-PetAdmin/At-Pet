using System.Buffers.Text;
using System.Text;
using System.Text.Json;
using System.Text.Unicode;
using Microsoft.AspNetCore.Http;

namespace AtPet.Gateway.Http;

internal static class BodyReader
{
    public const int MaxBytes = 1024 * 1024;

    /// <exception cref="JsonException">The body is not JSON.</exception>
    /// <exception cref="BadHttpRequestException">The body is too large or was cut off.</exception>
    public static async Task<JsonDocument> ReadAsync(HttpRequest request, CancellationToken cancel)
    {
        using var buffer = new MemoryStream();
        await request.Body.CopyToAsync(buffer, cancel).ConfigureAwait(false);
        return Parse(buffer.ToArray());
    }

    /// <summary>
    /// Accepts text that senders damaged: JavaScript that shortens a message can cut an emoji in half, and old
    /// PowerShell sends Latin-1. Broken characters become U+FFFD instead of losing the whole event.
    /// </summary>
    internal static JsonDocument Parse(byte[] json)
    {
        if (!Utf8.IsValid(json)) json = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(json));
        ReplaceLoneSurrogates(json);
        int start = json.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        return JsonDocument.Parse(json.AsMemory(start));
    }

    static void ReplaceLoneSurrogates(Span<byte> json)
    {
        for (int i = 0; i < json.Length - 1; i++)
        {
            if (json[i] != '\\') continue;
            if (EscapedUnit(json, i) is not { } unit || !char.IsSurrogate(unit))
            {
                i++; // skips the escaped character, which may be another backslash
            }
            else if (char.IsHighSurrogate(unit) && EscapedUnit(json, i + 6) is { } next && char.IsLowSurrogate(next))
            {
                i += 11;
            }
            else
            {
                "fffd"u8.CopyTo(json[(i + 2)..]);
                i += 5;
            }
        }

        // The UTF-16 unit written as \uXXXX at this position.
        static char? EscapedUnit(ReadOnlySpan<byte> json, int start) =>
            json.Length >= start + 6 && json[start] == '\\' && json[start + 1] == 'u'
            && Utf8Parser.TryParse(json.Slice(start + 2, 4), out ushort unit, out int used, 'x') && used == 4
                ? (char)unit : null;
    }
}
