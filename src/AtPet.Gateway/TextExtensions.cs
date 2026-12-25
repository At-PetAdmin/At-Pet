namespace AtPet.Gateway;

internal static class TextExtensions
{
    /// <summary>Shortens without cutting a surrogate pair in half.</summary>
    public static string Truncate(this string text, int length) =>
        text.Length <= length ? text
        : length > 0 && char.IsHighSurrogate(text[length - 1]) ? text[..(length - 1)]
        : text[..length];
}
