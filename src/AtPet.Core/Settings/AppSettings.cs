using System.Collections.Immutable;
using System.Globalization;
using AtPet.Core.Pets;

namespace AtPet.Core.Settings;

public enum AppLanguage { English, Chinese }
public enum AppTheme { System, Light, Dark }

/// <summary>Everything the user can change. Immutable: edit with <see cref="SettingsService.Update"/>.</summary>
public sealed record AppSettings
{
    public const int DefaultPort = 8765;

    public int Version { get; init; } = 1;
    public string SelectedPet { get; init; } = PetLibrary.DefaultPet;
    public AppLanguage Language { get; init; } = SystemLanguage;
    public AppTheme Theme { get; init; } = AppTheme.System;

    public bool FreeMovement { get; init; } = true;
    public bool WindowDocking { get; init; } = true;
    public bool Gravity { get; init; }
    public double GravityScale { get; init; } = 1;
    public ImmutableSortedDictionary<string, int> SizePercent { get; init; } = Map<int>.Empty;
    /// <summary>Keyed by <see cref="ClipKey"/>.</summary>
    public ImmutableSortedDictionary<string, int> ClipFps { get; init; } = Map<int>.Empty;

    public int ApiPort { get; init; } = DefaultPort;
    public bool RequireApiKey { get; init; } = true;
    public bool GatewayEnabled { get; init; } = true;
    public bool ForwardPermissions { get; init; } = true;
    public bool ShowSubagents { get; init; }
    public ImmutableSortedSet<string> MutedAgents { get; init; } = NoNames;
    /// <summary>Agent key to the pet that represents it.</summary>
    public ImmutableSortedDictionary<string, string> AgentPets { get; init; } = Map<string>.Empty;

    public static AppLanguage SystemLanguage =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? AppLanguage.Chinese : AppLanguage.English;

    public int SizeOf(string petId) => Math.Clamp(SizePercent.GetValueOrDefault(petId, 100), 50, 200);

    public int FpsOf(string petId, AnimationClip clip) =>
        Math.Clamp(ClipFps.GetValueOrDefault(ClipKey(petId, clip.Name), clip.FramesPerSecond), 1, 30);

    public static string ClipKey(string petId, string clip) =>
        Uri.EscapeDataString(petId) + "/" + Uri.EscapeDataString(clip);

    internal static double ClampGravity(double scale) => double.IsFinite(scale) ? Math.Clamp(scale, .1, 3) : 1;

    /// <summary>Repairs, one by one, values that a hand-edited or imported file may contain.</summary>
    internal AppSettings Sanitize() => this with
    {
        Version = 1,
        SelectedPet = PetLibrary.IsSafeName(SelectedPet) ? SelectedPet : PetLibrary.DefaultPet,
        Language = Enum.IsDefined(Language) ? Language : SystemLanguage,
        Theme = Enum.IsDefined(Theme) ? Theme : AppTheme.System,
        GravityScale = ClampGravity(GravityScale),
        SizePercent = Map<int>.Of(SizePercent, (pet, _) => PetLibrary.IsSafeName(pet), size => Math.Clamp(size, 50, 200)),
        ClipFps = Map<int>.Of(ClipFps, (clip, _) => clip.Length > 0, fps => Math.Clamp(fps, 1, 30)),
        ApiPort = ApiPort is >= 1024 and <= 65535 ? ApiPort : DefaultPort,
        MutedAgents = NoNames.Union((MutedAgents ?? NoNames).Where(agent => !string.IsNullOrWhiteSpace(agent))),
        AgentPets = Map<string>.Of(AgentPets, (agent, pet) => agent.Length > 0 && PetLibrary.IsSafeName(pet), pet => pet)
    };

    static ImmutableSortedSet<string> NoNames { get; } = ImmutableSortedSet.Create<string>(StringComparer.Ordinal);

    /// <summary>Keys are identifiers, while the default comparer would match them by the rules of the user's culture.</summary>
    static class Map<T>
    {
        public static ImmutableSortedDictionary<string, T> Empty { get; } =
            ImmutableSortedDictionary.Create<string, T>(StringComparer.Ordinal);

        public static ImmutableSortedDictionary<string, T> Of(ImmutableSortedDictionary<string, T>? stored,
            Func<string, T, bool> isValid, Func<T, T> clamp) =>
            Empty.AddRange((stored ?? Empty).Where(entry => isValid(entry.Key, entry.Value))
                .Select(entry => KeyValuePair.Create(entry.Key, clamp(entry.Value))));
    }
}
