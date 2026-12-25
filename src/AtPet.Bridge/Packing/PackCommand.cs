namespace AtPet.Bridge.Packing;

/// <summary><c>pack-pet actionsDir outputDir --name name [--pixel] [--partial]</c></summary>
internal static class PackCommand
{
    public const string Usage = "pack-pet <actionsDir> <outputDir> --name <name> [--pixel] [--partial]";

    public static int Run(string[] args, CommandHost host)
    {
        string? name = null;
        bool pixelArt = false, partial = false;
        List<string> folders = [];
        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--name" when index + 1 < args.Length: name = args[++index]; break;
                case "--pixel": pixelArt = true; break;
                case "--partial": partial = true; break;
                case ['-', '-', ..] option: return Fail("unknown or incomplete option " + option);
                case var folder: folders.Add(folder); break;
            }
        }
        if (name == null || folders is not [var actions, var output]) return Fail("usage: atpet-bridge " + Usage);
        try
        {
            var pet = PetPacker.Pack(actions, output, name, pixelArt, partial);
            host.Write($"{pet.Folder}: {pet.AnimationCount} actions, {pet.Width}x{pet.Height}\n");
            if (!pet.Omitted.IsEmpty) host.Write($"Omitted: {string.Join(", ", pet.Omitted)}\n");
            return 0;
        }
        catch (Exception problem) when (problem is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return Fail(problem.Message);
        }

        int Fail(string message)
        {
            host.WriteError("atpet-bridge pack-pet: " + message);
            return 2;
        }
    }
}
