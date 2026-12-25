using System.Collections.Immutable;
using System.Text.Json;
using AtPet.Gateway.Http;

namespace AtPet.Gateway.Prompts;

internal static class PromptReader
{
    static readonly ImmutableArray<string> RiskyPhrases =
        ["rm -rf", "remove-item", "delete", "drop table", "format disk", "overwrite", "chmod 777", "sudo "];

    /// <summary>More than anybody reads in a small window, and still quick to lay out.</summary>
    public const int MaxDescription = 20_000;

    public static AgentPrompt Read(JsonElement body, PromptKind kind, string clientId, string agentApp, string sessionId,
        string toolName, string description, DateTimeOffset now)
    {
        string shown = description.Truncate(MaxDescription);
        bool isCut = shown.Length < description.Length;
        return new(Guid.NewGuid().ToString(), kind, clientId, AgentCatalog.DisplayNameOf(agentApp), sessionId,
            toolName.Truncate(160), body.Text("title").Truncate(160), shown,
            body.Text("header").Truncate(160), body.Text("question").Truncate(2000), ReadChoices(body), now,
            kind == PromptKind.Permission && (isCut || IsDangerous(body, toolName, description)))
        {
            DescriptionLength = description.Length
        };
    }

    static ImmutableArray<string> ReadChoices(JsonElement body) =>
        body.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array
            ? [.. choices.EnumerateArray().Take(20).Where(choice => choice.ValueKind == JsonValueKind.String)
                .Select(choice => choice.GetString()!.Trim().Truncate(200)).Where(choice => choice != "")]
            : [];

    /// <summary>A hint for the prompt window, not a security boundary: the user decides either way.</summary>
    static bool IsDangerous(JsonElement body, string toolName, string description) =>
        body.IsTrue("dangerous") || body.IsTrue("isDangerous")
        || body.Text("riskLevel").Equals("high", StringComparison.OrdinalIgnoreCase)
        || toolName.Contains("shell", StringComparison.OrdinalIgnoreCase)
        || toolName.ToLowerInvariant() is "bash" or "terminal" or "cmd"
        || RiskyPhrases.Any(phrase => description.Contains(phrase, StringComparison.OrdinalIgnoreCase)
            || body.Text("command").Contains(phrase, StringComparison.OrdinalIgnoreCase)
            || body.Text("input").Contains(phrase, StringComparison.OrdinalIgnoreCase));
}
