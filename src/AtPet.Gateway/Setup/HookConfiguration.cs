using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AtPet.Gateway.Setup;

/// <summary>
/// The <c>hooks</c> object Claude Code introduced and several Agents adopted: event name to a list of groups,
/// each with its own list of handlers. Everything that is not At-Pet's stays as it is.
/// </summary>
internal static partial class HookConfiguration
{
    static readonly JsonDocumentOptions Strict = new() { AllowDuplicateProperties = false };

    /// <summary>Makes <paramref name="command"/> the only At-Pet sender, once for each event.</summary>
    /// <returns>The new content, or null when nothing has to change.</returns>
    /// <exception cref="SetupException">The content is not a configuration this can be merged into.</exception>
    public static string? Merge(string? content, string command, IEnumerable<string> events, string? agentKey = null)
    {
        var original = Parse(content);
        var merged = original.DeepClone().AsObject();
        if (!merged.ContainsKey("hooks")) merged["hooks"] = new JsonObject();
        if (merged["hooks"] is not JsonObject hooks) throw new SetupException(SetupProblem.UnexpectedHooks);

        // Also covers events an earlier version subscribed to and this one does not.
        var positions = hooks.Where(entry => entry.Value is JsonArray)
            .ToDictionary(entry => entry.Key, entry => RemoveOwnHandlers(entry.Value!.AsArray()));
        foreach (string name in events)
        {
            if (!hooks.ContainsKey(name)) hooks[name] = new JsonArray();
            if (hooks[name] is not JsonArray groups) throw new SetupException(SetupProblem.UnexpectedHooks);
            groups.Insert(positions.GetValueOrDefault(name) ?? groups.Count, CreateGroup(command, TimeoutOf(name, agentKey)));
        }
        return JsonNode.DeepEquals(original, merged) ? null : Format(merged, content?.Contains("\r\n") ?? false ? "\r\n" : "\n");
    }

    static JsonObject Parse(string? content)
    {
        if (content is null) return [];
        try
        {
            return JsonNode.Parse(content, documentOptions: Strict) as JsonObject
                ?? throw new SetupException(SetupProblem.InvalidConfiguration);
        }
        catch (JsonException error) { throw new SetupException(SetupProblem.InvalidConfiguration, inner: error); }
    }

    static JsonObject CreateGroup(string command, int timeout) => new()
    {
        ["hooks"] = new JsonArray(new JsonObject
        {
            ["type"] = "command",
            ["command"] = command,
            ["timeout"] = timeout
        })
    };

    /// <summary>Codex limits SessionEnd and Interrupt to three seconds.</summary>
    public static int TimeoutOf(string eventName, string? agentKey = null) => eventName switch
    {
        "PermissionRequest" => 600,
        "SessionEnd" => 3,
        "Interrupt" when agentKey == "openaicodex" => 3,
        _ => 10
    };

    /// <returns>Where At-Pet's first own group was, so that repeating the setup does not reorder anything.</returns>
    static int? RemoveOwnHandlers(JsonArray groups)
    {
        int? position = null;
        for (int i = groups.Count - 1; i >= 0; i--)
        {
            if (groups[i] is not JsonObject group || group["hooks"] is not JsonArray handlers) continue;
            if (handlers.RemoveAll(IsOwnHandler) == 0 || handlers.Count > 0) continue;
            groups.RemoveAt(i);
            position = i;
        }
        return position;
    }

    static bool IsOwnHandler(JsonNode? handler) => handler is JsonObject
        && (handler["command"] is JsonValue command && command.TryGetValue(out string? line) && OwnCommand().IsMatch(line)
            || handler["url"] is JsonValue url && url.TryGetValue(out string? address) && OwnAddress().IsMatch(address));

    /// <summary>
    /// Every way At-Pet has ever been called from a hook: the bridge program, the Node launchers setup used to
    /// generate, and the Node bridges the documentation told users to enter by hand.
    /// </summary>
    [GeneratedRegex("""
        [/\\]atpet-bridge(\.exe)?["']?\s+hook\s
        | [/\\]agent-bridge[/\\]at-pet-[a-z-]+\.mjs
        | [/\\](agent-bridge|openai-codex|workbuddy|command-code)[/\\]bridge\.mjs["']?\s+
            (--profile\s+)?(claude-code|openai-codex|workbuddy|command-code|qwen-code|qoder)\b
        """, RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant)]
    private static partial Regex OwnCommand();

    /// <summary>HTTP hooks from integrations/claude-code.</summary>
    [GeneratedRegex(
        @"^http://(127\.0\.0\.1|localhost|\[::1\])(:\d+)?/(agent-event|agent/native)/", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OwnAddress();

    internal static string Format(JsonObject configuration, string newLine)
    {
        using var buffer = new MemoryStream();
        // Relaxed, because the user reads and edits this file.
        var options = new JsonWriterOptions { Indented = true, NewLine = newLine, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        using (var writer = new Utf8JsonWriter(buffer, options)) configuration.WriteTo(writer);
        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length) + newLine;
    }
}
