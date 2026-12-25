namespace AtPet.Core;

internal static class TextExtensions
{
    /// <summary>Cuts to at most <paramref name="length"/> UTF-16 units without splitting a surrogate pair.</summary>
    public static string Truncate(this string text, int length)
    {
        if (text.Length <= length) return text;
        return text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];
    }
}
