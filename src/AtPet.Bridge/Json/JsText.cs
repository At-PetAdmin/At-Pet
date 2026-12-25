using System.Globalization;

namespace AtPet.Bridge.Json;

/// <summary>Conventions shared with the JavaScript senders where .NET would do something else.</summary>
internal static class JsText
{
    public const double MaximumSafeInteger = 9007199254740991;

    // char.IsWhiteSpace disagrees on U+0085 and U+FEFF.
    const string WhiteSpace = "\t\n\v\f\r \u00A0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200A"
        + "\u2028\u2029\u202F\u205F\u3000\uFEFF";

    public static string Trim(string text) => text.AsSpan().Trim(WhiteSpace).ToString();

    /// <summary>Lowercase letters and digits only: the form in which hook and Agent names are compared.</summary>
    public static string Normalize(string? name) =>
        string.Concat((name ?? "").Where(char.IsAsciiLetterOrDigit).Select(char.ToLowerInvariant));

    public static string Cut(string text, int limit) => text.Length > limit ? text[..limit] : text;

    public static string Timestamp(DateTimeOffset time) =>
        time.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
}
