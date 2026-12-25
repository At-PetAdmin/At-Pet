namespace AtPet.Gateway.Setup;

/// <summary>
/// Writes a program path the way hooks need it. Every Agent passes them to a different shell, and cmd, Windows
/// PowerShell, PowerShell 7 and Git Bash all start a plain path with forward slashes. There is no such way for a path
/// with a space: PowerShell only prints a quoted one.
/// </summary>
internal static class ShellCommand
{
    /// <summary>All shells take the path as it is.</summary>
    public static bool IsPlain(string path) => path.All(c => char.IsLetterOrDigit(c) || c is '\\' or '/' or ':' or '.' or '-' or '_');

    /// <exception cref="SetupException">A shell would change the path, even within quotes.</exception>
    public static string Program(string path)
    {
        if (path.IndexOfAny(['"', '$', '`', '%', '!', '\r', '\n']) >= 0)
            throw new SetupException(SetupProblem.UnusablePath, path);
        string command = path.Replace('\\', '/');
        return IsPlain(path) ? command : $"\"{command}\"";
    }
}
