namespace AtPet.Gateway.Http;

internal enum Endpoint
{
    Health, GatewayStatus, State, EventStream, Animation, Say, Summon,
    Event, NativeEvent, Permission, Question, PermissionById, QuestionById,
    Unknown
}

/// <param name="Argument">The Agent of a native event, or the id of a prompt.</param>
internal readonly record struct ApiRoute(Endpoint Endpoint, string Argument = "")
{
    public bool RequiresAdministrator => Endpoint is
        Endpoint.State or Endpoint.EventStream or Endpoint.Animation or Endpoint.Say or Endpoint.Summon;

    /// <summary>As in the Allow header. OPTIONS works everywhere.</summary>
    public string Methods => Endpoint switch
    {
        Endpoint.Health or Endpoint.GatewayStatus or Endpoint.State or Endpoint.EventStream => "GET, OPTIONS",
        Endpoint.PermissionById or Endpoint.QuestionById => "GET, DELETE, OPTIONS",
        _ => "POST, OPTIONS"
    };

    public static ApiRoute Parse(string path) => path.Split('/') switch
    {
        ["", "health"] => new(Endpoint.Health),
        ["", "state"] => new(Endpoint.State),
        ["", "events"] => new(Endpoint.EventStream),
        ["", "animation"] => new(Endpoint.Animation),
        ["", "say"] => new(Endpoint.Say),
        ["", "summon"] => new(Endpoint.Summon),
        ["", "agent-event", .. var agent] when agent.Length > 0 => new(Endpoint.NativeEvent, string.Join('/', agent)),
        ["", "agent"] => new(Endpoint.GatewayStatus),
        ["", "agent", "native", .. var agent] when agent.Length > 0 => new(Endpoint.NativeEvent, string.Join('/', agent)),
        ["", "agent", .. var rest] => Submission(rest) ?? new(Endpoint.Unknown),
        ["", .. var rest] => Submission(rest) ?? new(Endpoint.Unknown),
        _ => new(Endpoint.Unknown)
    };

    /// <summary>These exist both at the root, where the first senders expected them, and below /agent.</summary>
    static ApiRoute? Submission(ReadOnlySpan<string> segments) => segments switch
    {
        ["event"] => new(Endpoint.Event),
        ["permission"] => new(Endpoint.Permission),
        ["question"] => new(Endpoint.Question),
        ["permission", var id] => new(Endpoint.PermissionById, id),
        ["question", var id] => new(Endpoint.QuestionById, id),
        _ => null
    };
}
