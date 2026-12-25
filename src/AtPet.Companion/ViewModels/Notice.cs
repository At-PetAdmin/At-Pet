namespace AtPet.Companion.ViewModels;

public enum NoticeKind { Success, Warning, Error }

/// <summary>The outcome of something the user just did.</summary>
public sealed record Notice(NoticeKind Kind, string Title, string Detail = "");
