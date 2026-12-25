using System.Buffers.Text;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace AtPet.Bridge.Json;

/// <summary>JSON.parse and JSON.stringify.</summary>
internal static class JsonText
{
    /// <summary>Deeper than any real payload, shallow enough for the recursion below.</summary>
    const int MaximumDepth = 500;

    /// <exception cref="JsonException">The text is not one JSON value.</exception>
    public static JsValue Parse(string text)
    {
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(text), new JsonReaderOptions { MaxDepth = MaximumDepth });
        reader.Read();
        var value = ReadValue(ref reader);
        reader.Read(); // rejects anything after the value
        return value;
    }

    static JsValue ReadValue(ref Utf8JsonReader reader)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String: return ReadString(ref reader);
            case JsonTokenType.True: return true;
            case JsonTokenType.False: return false;
            case JsonTokenType.Number:
                // JavaScript reads an oversized number as Infinity, which has no text and is written as null.
                return reader.TryGetDouble(out double number) && double.IsFinite(number) ? number : default(JsValue);
            case JsonTokenType.StartArray:
                List<JsValue> items = [];
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray) items.Add(ReadValue(ref reader));
                return items;
            case JsonTokenType.StartObject:
                var members = new JsObject();
                while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
                {
                    string key = ReadString(ref reader);
                    reader.Read();
                    members[key] = ReadValue(ref reader);
                }
                return members;
            default: return default;
        }
    }

    // Utf8JsonReader.GetString refuses half of a surrogate pair, which is what an Agent sends after cutting a
    // string in the middle of an emoji.
    static string ReadString(ref Utf8JsonReader reader)
    {
        var raw = reader.ValueSpan;
        if (!reader.ValueIsEscaped) return Encoding.UTF8.GetString(raw);
        var text = new StringBuilder(raw.Length);
        while (raw.IndexOf((byte)'\\') is >= 0 and var escape)
        {
            text.Append(Encoding.UTF8.GetString(raw[..escape]));
            byte kind = raw[escape + 1];
            int length = 2;
            if (kind == 'u')
            {
                Utf8Parser.TryParse(raw.Slice(escape + 2, 4), out ushort code, out _, 'x');
                text.Append((char)code);
                length = 6;
            }
            else
            {
                text.Append(kind switch
                {
                    (byte)'b' => '\b', (byte)'f' => '\f', (byte)'n' => '\n', (byte)'r' => '\r', (byte)'t' => '\t',
                    _ => (char)kind
                });
            }
            raw = raw[(escape + length)..];
        }
        return text.Append(Encoding.UTF8.GetString(raw)).ToString();
    }

    public static string Write(JsValue value)
    {
        var text = new StringBuilder();
        WriteValue(text, value);
        return text.ToString();
    }

    static void WriteValue(StringBuilder text, JsValue value)
    {
        switch (value)
        {
            case string content: WriteString(text, content); break;
            case double number: text.Append(FormatNumber(number)); break;
            case bool flag: text.Append(flag ? "true" : "false"); break;
            case List<JsValue> items:
                text.Append('[');
                for (int index = 0; index < items.Count; index++)
                {
                    if (index > 0) text.Append(',');
                    WriteValue(text, items[index]);
                }
                text.Append(']');
                break;
            case JsObject members:
                char separator = '{';
                foreach (var (key, member) in members)
                {
                    text.Append(separator);
                    WriteString(text, key);
                    text.Append(':');
                    WriteValue(text, member);
                    separator = ',';
                }
                text.Append(separator == '{' ? "{}" : "}");
                break;
            case null: text.Append("null"); break;
        }
    }

    static void WriteString(StringBuilder text, string content)
    {
        text.Append('"');
        for (int index = 0; index < content.Length; index++)
        {
            char c = content[index];
            switch (c)
            {
                case '"': text.Append("\\\""); break;
                case '\\': text.Append(@"\\"); break;
                case '\b': text.Append(@"\b"); break;
                case '\f': text.Append(@"\f"); break;
                case '\n': text.Append(@"\n"); break;
                case '\r': text.Append(@"\r"); break;
                case '\t': text.Append(@"\t"); break;
                default:
                    if (index + 1 < content.Length && char.IsSurrogatePair(c, content[index + 1])) text.Append(c).Append(content[++index]);
                    else if (c < ' ' || char.IsSurrogate(c)) text.Append($"\\u{(int)c:x4}");
                    else text.Append(c);
                    break;
            }
        }
        text.Append('"');
    }

    /// <summary>The shortest digits that read back as the same number, laid out by JavaScript's rules.</summary>
    static string FormatNumber(double number)
    {
        if (number == 0) return "0"; // also for -0
        string text = number.ToString(CultureInfo.InvariantCulture);
        int mark = text.IndexOf('E');
        if (mark < 0) return text;

        int exponent = int.Parse(text.AsSpan(mark + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        if (exponent is < -6 or > 20) return $"{text[..mark]}e{(exponent < 0 ? '-' : '+')}{Math.Abs(exponent)}";

        string sign = number < 0 ? "-" : "";
        string digits = text[sign.Length..mark].Replace(".", "");
        return exponent < 0 ? $"{sign}0.{new string('0', -exponent - 1)}{digits}"
            : digits.Length <= exponent + 1 ? sign + digits.PadRight(exponent + 1, '0')
            : $"{sign}{digits[..(exponent + 1)]}.{digits[(exponent + 1)..]}";
    }
}
