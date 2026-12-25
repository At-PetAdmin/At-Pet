namespace AtPet.Companion;

/// <summary>The client's UI thread. Everything in this assembly runs on it unless stated otherwise.</summary>
public interface IUiThread
{
    void Post(Action action);
}

public enum ShellPage { Pets, Agents, Tasks, General, Tokens, Plugins }

/// <summary>Windows the companion logic can ask the client to open.</summary>
public interface IShell
{
    void Open(ShellPage page);
    void Quit();
}
