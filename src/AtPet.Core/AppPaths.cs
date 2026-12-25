namespace AtPet.Core;

/// <summary>
/// Where At-Pet keeps its files. The credential location is a contract with every sender under
/// <c>integrations/</c> (see client-auth.mjs) and must not move.
/// </summary>
public sealed record AppPaths
{
    /// <summary>Set this to run against a disposable profile. Both roots move below it.</summary>
    public const string HomeVariable = "AT_PET_HOME";

    public required string DataDirectory { get; init; }
    public required string CredentialsDirectory { get; init; }
    public required string BundledPetsDirectory { get; init; }

    public string SettingsFile => Path.Combine(DataDirectory, "settings.json");
    public string LegacySettingsFile => Path.Combine(DataDirectory, "v2", "desktop.json");
    public string PetsDirectory => Path.Combine(DataDirectory, "pets");
    public string PetQuotesDirectory => Path.Combine(DataDirectory, "pet-quotes");
    public string GlobalQuotesFile => Path.Combine(DataDirectory, "quotes.json");
    public string LogsDirectory => Path.Combine(DataDirectory, "logs");

    public static AppPaths Resolve(string bundledPets)
    {
        string? home = Environment.GetEnvironmentVariable(HomeVariable);
        bool isolated = Path.IsPathFullyQualified(home ?? "");
        string roaming = isolated ? Path.Combine(home!, "Roaming") : Folder(Environment.SpecialFolder.ApplicationData);
        string local = isolated ? Path.Combine(home!, "Local") : Folder(Environment.SpecialFolder.LocalApplicationData);
        return new()
        {
            DataDirectory = Path.Combine(roaming, "Ni-ShuWu", "At-Pet"),
            CredentialsDirectory = Path.Combine(local, "Ni-ShuWu", "At-Pet", "api-security"),
            BundledPetsDirectory = bundledPets
        };

        static string Folder(Environment.SpecialFolder folder) => Environment.GetFolderPath(folder);
    }
}
