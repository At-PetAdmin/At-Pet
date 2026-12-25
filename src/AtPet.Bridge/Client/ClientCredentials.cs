using System.Text.Json;
using AtPet.Bridge.Json;
using AtPet.Core;

namespace AtPet.Bridge.Client;

/// <summary>Finds the token At-Pet issued for one Agent.</summary>
internal static class ClientCredentials
{
    /// <returns>Null when there is none, including when only an administrator credential would match.</returns>
    public static string? Find(string agentApp, CommandHost host)
    {
        string key = JsText.Normalize(agentApp);
        return host.Setting("AT_PET_API_TOKEN_" + key.ToUpperInvariant()) ?? host.Setting("AT_PET_API_TOKEN")
            ?? FindInStore(key, StorePath(host));
    }

    // Not AppPaths.Resolve: asking Windows for its known folders loads the shell, which a hook has no time for.
    static string StorePath(CommandHost host)
    {
        if (host.Setting("AT_PET_CREDENTIALS") is { } file) return file;
        string root = host.Setting(AppPaths.HomeVariable) is { } home && Path.IsPathFullyQualified(home)
            ? Path.Combine(home, "Local")
            : host.Setting("LOCALAPPDATA") ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(root, "Ni-ShuWu", "At-Pet", "api-security", "clients.json");
    }

    static string? FindInStore(string key, string path)
    {
        JsValue store;
        try
        {
            store = JsonText.Parse(File.ReadAllText(path));
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
        if (store is not JsObject root || root["version"] is not 1.0 || root["clients"] is not List<JsValue> clients) return null;
        foreach (var entry in clients)
        {
            if (entry is JsObject client && client["id"] is string id && id == key
                && client["agentKey"] is string agentKey && agentKey == key && !client["administrator"].IsTruthy)
                return client["token"] is string { Length: > 0 } token ? token : null;
        }
        return null;
    }
}
