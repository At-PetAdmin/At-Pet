namespace AtPet.Bridge.Hooks;

/// <summary>
/// The profile and the hook can also be given by position, as in <c>hook zcode PreToolUse</c>. Unknown options are
/// ignored so that an older bridge survives a newer hook configuration.
/// </summary>
internal sealed record HookArguments
{
    public const string Usage = "hook --profile <id> [--hook <HookName>] [--url <base>] [--print] [--strict] [--capture <file>]";

    public string Profile { get; init; } = "";
    public string Hook { get; init; } = "";
    public string Url { get; init; } = "";
    public string CaptureFile { get; init; } = "";
    public bool Print { get; init; }
    public bool Strict { get; init; }

    public static HookArguments Parse(ReadOnlySpan<string> args)
    {
        var result = new HookArguments();
        List<string> positional = [];
        for (int index = 0; index < args.Length; index++)
        {
            string value = index + 1 < args.Length ? args[index + 1] : "";
            switch (args[index])
            {
                case "--profile": result = result with { Profile = value }; index++; break;
                case "--hook": result = result with { Hook = value }; index++; break;
                case "--url": result = result with { Url = value }; index++; break;
                case "--capture": result = result with { CaptureFile = value }; index++; break;
                case "--print": result = result with { Print = true }; break;
                case "--strict": result = result with { Strict = true }; break;
                case ['-', '-', ..]: break;
                case var argument: positional.Add(argument); break;
            }
        }
        if (result.Profile == "") result = result with { Profile = positional.ElementAtOrDefault(0) ?? "" };
        if (result.Hook == "") result = result with { Hook = positional.ElementAtOrDefault(1) ?? "" };
        return result;
    }
}
