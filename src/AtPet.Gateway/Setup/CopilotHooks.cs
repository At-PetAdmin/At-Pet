using System.Text.Json.Nodes;

namespace AtPet.Gateway.Setup;

/// <summary>
/// At-Pet's own file among the hooks of GitHub Copilot, https://docs.github.com/en/copilot/reference/hooks-configuration.
/// </summary>
internal static class CopilotHooks
{
    public static string Create(string command, IEnumerable<string> events) => HookConfiguration.Format(new()
    {
        ["version"] = 1,
        ["hooks"] = new JsonObject(events.Select(name => KeyValuePair.Create<string, JsonNode?>(name, new JsonArray(new JsonObject
        {
            ["type"] = "command",
            ["powershell"] = CommandLine(command, name),
            ["timeoutSec"] = HookConfiguration.TimeoutOf(name)
        }))))
    }, "\n");

    /// <summary>
    /// Copilot does not tell a hook its name. It also refuses every tool whose preToolUse hook fails, which must not
    /// happen when the bridge is gone because the user removed At-Pet.
    /// </summary>
    static string CommandLine(string command, string eventName) => $"try {{ & {command} --hook {eventName} }} catch {{ }}; exit 0";
}
