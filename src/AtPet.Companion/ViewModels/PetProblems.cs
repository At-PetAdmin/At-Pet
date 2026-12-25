using System.Text.Json;
using AtPet.Core.Pets;

namespace AtPet.Companion.ViewModels;

/// <summary>Explains to the user why a pet or quote file was not accepted.</summary>
internal static class PetProblems
{
    /// <summary>What <see cref="PetLibrary"/> throws for bad files, as opposed to bugs.</summary>
    public static bool IsExpected(Exception error) => error is PetException or IOException or UnauthorizedAccessException;

    public static string Describe(UiStrings strings, Exception error) => error switch
    {
        PetException { InnerException: JsonException { LineNumber: { } line } } => strings.Format("Problem_InvalidJsonAt", line + 1),
        PetException pet => strings.Get("Problem_" + pet.Problem),
        UnauthorizedAccessException => strings.Get("Problem_AccessDenied"),
        IOException => strings.Format("Problem_File", error.Message),
        _ => strings.Get("Problem_Picture")
    };
}
