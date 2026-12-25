namespace AtPet.Gateway;

public enum SetupProblem
{
    /// <summary>The Agent's configuration is no JSON object.</summary>
    InvalidConfiguration,
    /// <summary>It has hooks, but not in the form the Agent expects.</summary>
    UnexpectedHooks,
    /// <summary>A file or folder is a link. Replacing it would detach what it points to.</summary>
    Link,
    /// <summary>A file could not be read or written.</summary>
    Inaccessible,
    /// <summary>A shell would misread the path of the bridge.</summary>
    UnusablePath
}

/// <summary>An Agent could not be set up. Clients explain <see cref="Problem"/> in the user's language.</summary>
/// <param name="path">Null when it is the configuration of the Agent.</param>
public sealed class SetupException(SetupProblem problem, string? path = null, Exception? inner = null)
    : Exception($"{problem}: {path ?? "the configuration"}", inner)
{
    public SetupProblem Problem { get; } = problem;
    public string? Path { get; } = path;
}
