using AtPet.Core.Pets;
using AtPet.Gateway;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AtPet.Companion.ViewModels;

/// <summary>A row on the Tasks page. The pet next to it plays the part of the status icon.</summary>
/// <param name="key">What identifies this row while its contents change.</param>
public sealed partial class TaskItem(object key) : ObservableObject
{
    internal object Key { get; } = key;

    [ObservableProperty]
    public partial PetPose? Pose { get; private set; }

    [ObservableProperty]
    public partial string Title { get; private set; } = "";

    [ObservableProperty]
    public partial string State { get; private set; } = "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string Message { get; private set; } = "";

    [ObservableProperty]
    public partial string Detail { get; private set; } = "";

    [ObservableProperty]
    public partial string Time { get; private set; } = "";

    /// <summary>What a screen reader says for the whole row.</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = "";

    public bool HasMessage => Message != "";

    internal void Show(AgentSession session, PetDefinition pet, UiStrings strings)
    {
        string state = session.ActiveToolCount > 1 ? strings.Format("State_tools", session.ActiveToolCount) : StateOf(session.Animation, strings);
        Show(pet, session.Animation, UntrustedText.Line(session.AgentApp), state, session.Message, session.UpdatedAt,
            session.IsSubagent ? strings.Get("Tasks_Subagent") : "", UntrustedText.Line(session.Model), Session(session.SessionId, strings));
    }

    internal void Show(AgentPrompt prompt, PetDefinition pet, UiStrings strings)
    {
        string state = prompt switch
        {
            { Kind: PromptKind.Question } => strings.Get("Tasks_Question"),
            { ToolName: "" } => strings.Get("Tasks_Permission"),
            _ => strings.Format("Tasks_PermissionFor", UntrustedText.Line(prompt.ToolName))
        };
        Show(pet, "permission", UntrustedText.Line(prompt.AgentApp), state, prompt.Message, prompt.CreatedAt, Session(prompt.SessionId, strings));
    }

    internal void Show(TaskResult result, PetDefinition pet, UiStrings strings) =>
        Show(pet, result.Animation, UntrustedText.Line(result.AgentApp), StateOf(result.Animation, strings), result.Message, result.UpdatedAt,
            Session(result.SessionId, strings));

    void Show(PetDefinition pet, string animation, string agent, string state, string message, DateTimeOffset time, params string[] details)
    {
        Pose = PetPose.Of(pet, animation);
        (Title, State, Message, Time) = (agent, state, UntrustedText.Summary(message), UiStrings.Time(time));
        Detail = string.Join(" · ", details.Where(detail => detail != ""));
        Summary = string.Join(", ", ((string[])[Title, State, Message, Time]).Where(part => part != ""));
    }

    static string StateOf(string animation, UiStrings strings) =>
        strings.Find("State_" + animation) ?? UntrustedText.Line(animation);

    static string Session(string id, UiStrings strings) => id == "" ? "" : strings.Format("Tasks_Session", UntrustedText.Line(id));
}
