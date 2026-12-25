using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;

namespace AtPet.Gateway.Security;

/// <summary>Whoever sent a request. Several clients may report for the same Agent without seeing each other's requests.</summary>
internal sealed record ApiClient(string Id, string AgentKey, bool IsAdministrator)
{
    /// <summary>Everybody, when the user turned the key requirement off.</summary>
    public static ApiClient Anonymous { get; } = new("local", "", true);

    public bool MayActFor(string agentApp) => IsAdministrator || AgentCatalog.Normalize(agentApp) == AgentKey;
    public bool MayRead(AgentPrompt prompt) => IsAdministrator || prompt.ClientId == Id;
}

internal sealed record Credential(ApiClient Client, string Token);

internal sealed class Authenticator(ImmutableArray<Credential> credentials)
{
    const string Scheme = "Bearer ";
    readonly ImmutableArray<(ApiClient Client, byte[] Token)> entries =
        [.. credentials.Select(entry => (entry.Client, Encoding.UTF8.GetBytes(entry.Token)))];

    /// <summary>Compares against every token in constant time, so timing reveals neither a prefix nor a position.</summary>
    public ApiClient? Authenticate(string authorization)
    {
        if (!authorization.StartsWith(Scheme, StringComparison.Ordinal)) return null;
        byte[] candidate = Encoding.UTF8.GetBytes(authorization[Scheme.Length..]);
        ApiClient? match = null;
        foreach (var (client, token) in entries)
            if (CryptographicOperations.FixedTimeEquals(candidate, token)) match = client;
        return match;
    }
}
