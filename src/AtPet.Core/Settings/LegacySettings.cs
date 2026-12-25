using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace AtPet.Core.Settings;

/// <summary>v2/desktop.json as written by the At-Pet 2.0 betas. Imported once and never written.</summary>
internal sealed record LegacySettings
{
    public string? Selected { get; init; }
    public bool FreeMovement { get; init; } = true;
    public bool Gravity { get; init; }
    public double GravityScale { get; init; } = 1;
    public int ApiPort { get; init; } = AppSettings.DefaultPort;
    public bool AuthenticationRequired { get; init; } = true;
    public bool ShowSubagents { get; init; }
    public bool? AgentGateway { get; init; }
    public bool? PermissionForwarding { get; init; }
    public Dictionary<string, bool>? MonitorAgents { get; init; }
    public Dictionary<string, string>? AgentPets { get; init; }
    public string? Language { get; init; }
    public Dictionary<string, int>? SizePercent { get; init; }
    public Dictionary<string, int>? AnimationFps { get; init; }

    public AppSettings Convert()
    {
        AppSettings defaults = new();
        return defaults with
        {
            SelectedPet = Selected ?? defaults.SelectedPet,
            Language = Language switch { "zh_CN" => AppLanguage.Chinese, null => defaults.Language, _ => AppLanguage.English },
            FreeMovement = FreeMovement,
            Gravity = Gravity,
            GravityScale = GravityScale,
            SizePercent = defaults.SizePercent.AddRange(SizePercent ?? []),
            ClipFps = defaults.ClipFps.AddRange(AnimationFps ?? []),
            ApiPort = ApiPort,
            RequireApiKey = AuthenticationRequired,
            GatewayEnabled = AgentGateway ?? defaults.GatewayEnabled,
            ForwardPermissions = PermissionForwarding ?? defaults.ForwardPermissions,
            ShowSubagents = ShowSubagents,
            MutedAgents = [.. (MonitorAgents ?? []).Where(agent => !agent.Value).Select(agent => agent.Key)],
            AgentPets = defaults.AgentPets.AddRange(AgentPets ?? [])
        };
    }
}

[JsonSerializable(typeof(LegacySettings))]
internal sealed partial class LegacySettingsJson : JsonSerializerContext;
