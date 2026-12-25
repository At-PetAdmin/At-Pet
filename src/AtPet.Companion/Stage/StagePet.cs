using AtPet.Core.Behavior;

namespace AtPet.Companion.Stage;

/// <summary>Main is the user's pet; Summoned joined via "summon all"; Agent represents a bound Agent or subagent.</summary>
public enum PetRole { Main, Summoned, Agent }

public sealed class StagePet(string key, PetRole role, PetActor actor)
{
    public string Key { get; } = key;
    public PetRole Role { get; } = role;
    public PetActor Actor { get; } = actor;
}
