using System.Collections.Immutable;
using System.ComponentModel;
using AtPet.Core.Pets;
using AtPet.Gateway;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtPet.Companion.ViewModels;

/// <summary>An answer the Agent offers. The last one of a question stands for the user's own words and has no value.</summary>
public sealed record PromptChoice(string Label, string? Value);

/// <summary>
/// One request of an Agent. It is answered at most once, and only by a button that was visible long enough to
/// be pressed on purpose.
/// </summary>
public sealed partial class PromptViewModel : ObservableObject, IDisposable
{
    public const int MaxAnswer = 4000;
    static readonly TimeSpan Guard = TimeSpan.FromSeconds(1);

    readonly AgentPrompt prompt;
    readonly Func<PromptAnswer, bool> decide;
    readonly IUiThread ui;
    readonly TimeProvider time;
    ITimer? guard;
    bool isDecided;

    public PromptViewModel(CompanionHost host, AgentPrompt prompt, IUiThread ui)
        : this(prompt, PetFor(host, prompt), new(host.Texts, host.Settings), answer => host.Decide(prompt.RequestId, answer), ui, TimeProvider.System) { }

    /// <param name="decide">Passes the answer on. False means that nobody waits for it any more.</param>
    internal PromptViewModel(AgentPrompt prompt, PetDefinition pet, UiStrings strings, Func<PromptAnswer, bool> decide, IUiThread ui, TimeProvider time)
    {
        (this.prompt, Strings, this.decide, this.ui, this.time) = (prompt, strings, decide, ui, time);
        Pose = PetPose.Of(pet, IsPermission ? "permission" : "thinking");
        Description = UntrustedText.Of(prompt.Message);
        Choices = CreateChoices();
        if (IsQuestion && !HasChoices) Choice = Choices[0];
        strings.PropertyChanged += OnLanguageChanged;
    }

    public UiStrings Strings { get; }
    public PetPose Pose { get; }
    public bool IsPermission => prompt.Kind == PromptKind.Permission;
    public bool IsQuestion => !IsPermission;

    public string Title => Strings.Get(IsPermission ? "Prompt_PermissionTitle" : "Prompt_QuestionTitle");
    public string Heading => IsQuestion ? Strings.Format("Prompt_Asks", Agent)
        : prompt.ToolName == "" ? Strings.Format("Prompt_WantsPermission", Agent)
        : Strings.Format("Prompt_WantsTool", Agent, UntrustedText.Line(prompt.ToolName));
    public string Topic => UntrustedText.Line(IsPermission ? prompt.Title : prompt.Header);
    public bool HasTopic => Topic != "";

    /// <summary>What the Agent wants to do, or its question.</summary>
    public UntrustedText Description { get; }
    public bool HasDescription => Description.Text != "";
    public string DescriptionName => Strings.Get(IsPermission ? "Prompt_Details" : "Prompt_Question");

    public string Origin => prompt.SessionId == "" ? Strings.Format("Prompt_Client", UntrustedText.Line(prompt.ClientId))
        : Strings.Format("Prompt_ClientAndSession", UntrustedText.Line(prompt.ClientId), UntrustedText.Line(prompt.SessionId));

    public bool IsDangerous => prompt.IsDangerous;
    public bool HasHiddenCharacters => Description.HasRevealed;
    /// <summary>The window does not show all that the user would allow.</summary>
    public bool IsCut => prompt.DescriptionLength > prompt.Description.Length;
    public string CutText => Strings.Format("Prompt_CutText", prompt.Description.Length, prompt.DescriptionLength);
    /// <summary>There is nothing to judge the request by.</summary>
    public bool HasNoDetails => IsPermission && !HasDescription;

    public ImmutableArray<PromptChoice> Choices { get; private set; }
    public bool HasChoices => Choices.Length > 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOwnAnswer)), NotifyCanExecuteChangedFor(nameof(AcceptCommand))]
    public partial PromptChoice? Choice { get; set; }

    /// <summary>Whether the text box counts.</summary>
    public bool IsOwnAnswer => IsQuestion && Choice is { Value: null };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AnswerLength)), NotifyCanExecuteChangedFor(nameof(AcceptCommand))]
    public partial string Answer { get; set; } = "";

    public string AnswerLength => Strings.Format("Prompt_AnswerLength", Answer.Length, MaxAnswer);

    public string AcceptText => Strings.Get(IsPermission ? "Prompt_AllowOnce" : "Prompt_Send");
    public string RefuseText => Strings.Get(IsPermission ? "Prompt_Deny" : "Prompt_Cancel");

    /// <summary>False for a moment after the prompt appeared, while a click may still have been meant for something else.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AcceptCommand)), NotifyCanExecuteChangedFor(nameof(RefuseCommand))]
    public partial bool IsReady { get; private set; }

    /// <summary>Answered, so the window can close.</summary>
    public event Action? Decided;

    bool CanAccept => IsReady && !isDecided && (IsPermission || ReplyText != "");
    bool CanRefuse => IsReady && !isDecided;
    string ReplyText => (IsOwnAnswer ? Answer : Choice?.Value ?? "").Trim();

    /// <summary>Call when the prompt has become visible.</summary>
    public void Appeared() =>
        guard ??= time.CreateTimer(_ => ui.Post(() => IsReady = true), null, Guard, Timeout.InfiniteTimeSpan);

    [RelayCommand(CanExecute = nameof(CanAccept))]
    void Accept() => Decide(IsPermission ? new AllowOnce() : new Reply(ReplyText.ReplaceLineEndings("\n")));

    [RelayCommand(CanExecute = nameof(CanRefuse))]
    void Refuse() => Decide(new Refuse());

    /// <summary>The Agent no longer waits, so closing the window must not answer.</summary>
    public void Withdraw() => isDecided = true;

    /// <summary>The window is closed. Without an answer, that refuses the request.</summary>
    public void Dispose()
    {
        if (!isDecided)
        {
            isDecided = true;
            decide(new Refuse());
        }
        guard?.Dispose();
        Strings.PropertyChanged -= OnLanguageChanged;
        Strings.Dispose();
    }

    string Agent => UntrustedText.Line(prompt.AgentApp);

    void Decide(PromptAnswer answer)
    {
        if (isDecided) return;
        isDecided = true;
        decide(answer);
        Decided?.Invoke();
    }

    static PetDefinition PetFor(CompanionHost host, AgentPrompt prompt)
    {
        var settings = host.Settings.Current;
        if (settings.AgentPets.TryGetValue(AgentCatalog.Normalize(prompt.AgentApp), out string? id))
        {
            try { return host.Library.Load(id, settings.Language); }
            catch (Exception error) when (PetProblems.IsExpected(error)) { }
        }
        return host.Stage.Main.Actor.Pet;
    }

    ImmutableArray<PromptChoice> CreateChoices() => IsPermission ? []
        : [.. prompt.Choices.Select(choice => new PromptChoice(UntrustedText.Line(choice), choice)), new(Strings.Get("Prompt_OwnAnswer"), null)];

    void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        int chosen = Choice is { } choice ? Choices.IndexOf(choice) : -1;
        Choices = CreateChoices();
        OnPropertyChanged(string.Empty);
        // A list that gets new items drops its selection, and the two-way binding has just cleared the choice as well.
        Choice = chosen < 0 ? null : Choices[chosen];
    }
}
