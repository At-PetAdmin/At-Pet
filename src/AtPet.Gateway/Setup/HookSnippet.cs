using System.Collections.Immutable;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace AtPet.Gateway.Setup;

/// <summary>
/// Complete hooks for the user to paste. docs/integrations.md says where, and shows the same text. Its line ends do not
/// depend on how this file was checked out.
/// </summary>
internal static class HookSnippet
{
    public static string Create(HookFormat format, string command, ImmutableArray<string> events) => (format switch
    {
        HookFormat.Kimi => Kimi(command, events),
        HookFormat.ZCode => $$"""
            {
              "hooks": {
                "enabled": true,
                "events": {
            {{Events(command, events, "      ")}}
                }
              }
            }
            """,
        _ => $$"""
            {
              "hooks": {
            {{Events(command, events, "    ")}}
              }
            }
            """
    }).ReplaceLineEndings("\n");

    /// <summary>For Agents that start a script of their hook package and nothing else.</summary>
    public static string Script(string bridge, string profile, string url) => $$"""
        import { spawnSync } from "node:child_process"

        spawnSync({{Quote(bridge.Replace('\\', '/'))}}, ["hook", "--profile", "{{profile}}", "--url", "{{url}}"], { stdio: "inherit", windowsHide: true })
        """.ReplaceLineEndings("\n");

    /// <summary>One line for each hook, which is easier to read than what <see cref="HookConfiguration"/> writes.</summary>
    static string Events(string command, ImmutableArray<string> events, string indent) => string.Join(",\n", events.Select(name =>
        $$"""{{indent}}"{{name}}": [{ "hooks": [{ "type": "command", "command": {{Quote(command)}}, "timeout": {{HookConfiguration.TimeoutOf(name)}} }] }]"""));

    static string Kimi(string command, ImmutableArray<string> events) => string.Join("\n\n", events.Select(name => $"""
        [[hooks]]
        event = "{name}"
        command = '{command}'
        timeout = {HookConfiguration.TimeoutOf(name)}
        """));

    static string Quote(string text) => $"\"{JsonEncodedText.Encode(text, JavaScriptEncoder.UnsafeRelaxedJsonEscaping)}\"";
}
