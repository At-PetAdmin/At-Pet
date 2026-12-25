using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace AtPet.Companion.ViewModels;

/// <param name="IsRevealed">The text names a character that would otherwise be invisible, such as [U+202E].</param>
public readonly record struct TextPart(string Text, bool IsRevealed);

/// <summary>
/// Text from an Agent, prepared for display. Characters that are invisible or change the order of others could
/// make a command look like a different one, so they are replaced by their code.
/// </summary>
public sealed class UntrustedText
{
    const int ZeroWidthJoiner = 0x200D, EmojiStyle = 0xFE0F, KeycapMark = 0x20E3, IdeographicSpace = 0x3000;

    UntrustedText(ImmutableArray<TextPart> parts) =>
        (Parts, Text) = (parts, string.Concat(parts.Select(part => part.Text)));

    public ImmutableArray<TextPart> Parts { get; }
    public string Text { get; }
    public bool HasRevealed => Parts.Any(part => part.IsRevealed);

    /// <summary>Keeps line breaks and tabs.</summary>
    public static UntrustedText Of(string text) => Reveal(text.Replace("\r\n", "\n"), "\n\t");

    /// <summary>For names and headings, where a line break has no business.</summary>
    public static string Line(string text) => Reveal(text, "").Text;

    /// <summary>For lists, where a line break is only noise.</summary>
    public static string Summary(string text) => Line(string.Join(' ', text.Split((char[])['\r', '\n', '\t'],
        StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)));

    static UntrustedText Reveal(string text, string allowed)
    {
        // Enumerating runes would replace half a surrogate pair by U+FFFD, which is visible and harmless.
        Rune[] runes = [.. text.EnumerateRunes()];
        var parts = ImmutableArray.CreateBuilder<TextPart>();
        var plain = new StringBuilder();
        for (int i = 0; i < runes.Length; i++)
        {
            var rune = runes[i];
            if (!IsDeceptive(rune) || rune.IsBmp && allowed.Contains((char)rune.Value) || IsPartOfEmoji(runes, i))
            {
                plain.Append(rune.ToString());
                continue;
            }
            Flush();
            parts.Add(new($"[U+{rune.Value:X4}]", true));
        }
        Flush();
        return new(parts.ToImmutable());

        void Flush()
        {
            if (plain.Length == 0) return;
            parts.Add(new(plain.ToString(), false));
            plain.Clear();
        }
    }

    static bool IsDeceptive(Rune rune) => rune.Value switch
    {
        ' ' or IdeographicSpace => false,
        // Not in a telling category, but drawn as nothing: fillers, joiners, variation selectors and a blank pattern.
        0x034F or 0x115F or 0x1160 or 0x17B4 or 0x17B5 or 0x2800 or 0x3164 or 0xFFA0 => true,
        >= 0x180B and <= 0x180F or >= 0xFE00 and <= EmojiStyle or >= 0xE0100 and <= 0xE01EF => true,
        _ => Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format
            or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.SpaceSeparator
            or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned
    };

    /// <summary>Many ordinary emoji contain a variation selector or are joined from several.</summary>
    static bool IsPartOfEmoji(Rune[] runes, int at)
    {
        var next = at + 1 < runes.Length ? runes[at + 1] : default;
        if (at == 0) return false;
        return runes[at].Value switch
        {
            EmojiStyle => IsSymbol(runes[at - 1]) || next.Value == KeycapMark,
            ZeroWidthJoiner => IsSymbol(next) && (IsSymbol(runes[at - 1]) || runes[at - 1].Value == EmojiStyle),
            _ => false
        };
    }

    // Skin tones are modifier symbols.
    static bool IsSymbol(Rune rune) => !rune.IsAscii &&
        Rune.GetUnicodeCategory(rune) is UnicodeCategory.OtherSymbol or UnicodeCategory.ModifierSymbol or UnicodeCategory.MathSymbol;
}
