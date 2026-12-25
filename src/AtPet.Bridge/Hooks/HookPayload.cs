using System.Globalization;
using AtPet.Bridge.Json;

namespace AtPet.Bridge.Hooks;

/// <summary>What the Agent wrote to the hook's standard input.</summary>
internal sealed class HookPayload(JsObject json)
{
    public JsObject Json => json;
    public JsValue this[string key] => json[key];

    /// <exception cref="System.Text.Json.JsonException">The text is not JSON.</exception>
    public static HookPayload Parse(string text) =>
        new(JsText.Trim(text) is { Length: > 0 } content && JsonText.Parse(content) is JsObject json ? json : []);

    /// <summary>Follows a path such as <c>tool_input.files[0].name</c>.</summary>
    public JsValue Get(string path)
    {
        JsValue current = json;
        foreach (string segment in path.Split('.'))
        {
            string[] parts = segment.Split('['); // "files[0]" is "files" and "0]"
            if (current is not JsObject members) return default;
            current = members[parts[0]];
            foreach (string part in parts.Skip(1))
            {
                if (current is not List<JsValue> items || !part.EndsWith(']')
                    || !int.TryParse(part.AsSpan(0, part.Length - 1), NumberStyles.None, CultureInfo.InvariantCulture, out int index)
                    || index >= items.Count) return default;
                current = items[index];
            }
        }
        return current;
    }

    /// <summary>The first path that leads to some text, or an empty string.</summary>
    public string First(params ReadOnlySpan<string> paths)
    {
        foreach (string path in paths)
        {
            if (Get(path).ToText() is { Length: > 0 } text) return text;
        }
        return "";
    }
}
