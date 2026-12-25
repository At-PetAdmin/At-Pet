using Microsoft.AspNetCore.Http;

namespace AtPet.Gateway.Http;

/// <param name="Body">One of the types in <see cref="WireJson"/>, or null for an empty response.</param>
internal sealed record ApiResponse(int Status, object? Body)
{
    public static ApiResponse Accepted { get; } = new(StatusCodes.Status202Accepted, new AcceptedBody(true));
    /// <summary>Tells Claude Code that At-Pet has nothing to add, so it continues on its own.</summary>
    public static ApiResponse NoOpinion { get; } = new(StatusCodes.Status200OK, new HookBody());
    public static ApiResponse Ok(object body) => new(StatusCodes.Status200OK, body);
    public static ApiResponse Error(int status, string error) => new(status, new ErrorBody(error));
}
