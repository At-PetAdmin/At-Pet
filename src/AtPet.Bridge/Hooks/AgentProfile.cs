using System.Text;
using AtPet.Bridge.Json;

namespace AtPet.Bridge.Hooks;

/// <summary>
/// Where one Agent puts things in its hook payloads and what its hooks mean, read from Profiles/*.json. A profile
/// can extend another one: objects are merged, everything else replaces the inherited value.
/// </summary>
internal sealed class AgentProfile(JsObject json)
{
    public string Id { get; } = Text(json, "id") ?? throw new InvalidDataException("profile without id");
    /// <summary>The name At-Pet knows the Agent by.</summary>
    public string AgentApp { get; } = Text(json, "agentApp") ?? Text(json, "id")!;
    public string[] HookPaths => json["hook"] is JsObject hook && hook["paths"].IsTruthy ? Strings(hook["paths"]) : ["hook_event_name"];
    public string[] ToolNamePaths => Paths("toolName", "tool_name", "toolName");
    public JsObject Subagent => json["subagent"] is JsObject section ? section : [];
    /// <summary>Null when the Agent handles permissions on its own.</summary>
    public JsObject? Permission => json["permission"] is JsObject section ? section : null;

    public static AgentProfile Load(string name) => new(Read(name));

    /// <summary>The payload paths listed under <paramref name="key"/>.</summary>
    public string[] Paths(string key, params string[] fallback) => json[key].IsTruthy ? Strings(json[key]) : fallback;

    /// <summary>The rules for a hook, most important first. A single rule does not need an array.</summary>
    public IEnumerable<JsObject> Rules(string hook)
    {
        if (json["events"] is not JsObject events) yield break;
        if (events[hook] is JsObject single) yield return single;
        if (events[hook] is not List<JsValue> several) yield break;
        foreach (var item in several)
        {
            if (item is JsObject rule) yield return rule;
        }
    }

    public int Limit(string key, int fallback) => json["limits"] is JsObject limits && limits[key] is double limit ? (int)limit : fallback;

    public static string? Text(JsObject json, string key) => json[key] is string { Length: > 0 } text ? text : null;
    public static string[] Strings(JsValue list) => list is List<JsValue> items ? [.. items.Select(item => item.ToText())] : [];

    static JsObject Read(string name)
    {
        // Hook configurations are written by hand, and profiles used to be files on a case-insensitive disk.
        using var stream = typeof(AgentProfile).Assembly.GetManifestResourceStream($"profiles/{name.ToLowerInvariant()}.json")
            ?? throw new FileNotFoundException("unknown profile: " + name);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        if (JsonText.Parse(reader.ReadToEnd()) is not JsObject own) throw new InvalidDataException("profile is not an object: " + name);
        return Text(own, "extends") is { } parent ? Merge(Read(parent), own) : own;
    }

    static JsObject Merge(JsObject inherited, JsObject own)
    {
        foreach (var (key, value) in own)
            inherited[key] = value is JsObject section && inherited[key] is JsObject target ? Merge(target, section) : value;
        return inherited;
    }
}
