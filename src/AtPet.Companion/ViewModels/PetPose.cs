using AtPet.Core.Pets;

namespace AtPet.Companion.ViewModels;

/// <summary>One picture of a pet. An index only means something together with its pet, so they are bound as one.</summary>
public sealed record PetPose(PetDefinition Pet, int SheetIndex)
{
    /// <summary>The first picture of an animation, or of the default one when the pet does not have it.</summary>
    internal static PetPose Of(PetDefinition pet, string animation) => new(pet, (pet.Find(animation) ?? pet.DefaultClip).Frames[0]);
}
