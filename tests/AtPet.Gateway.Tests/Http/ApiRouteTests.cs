using AtPet.Gateway.Http;

namespace AtPet.Gateway.Tests.Http;

public sealed class ApiRouteTests
{
    [Theory]
    [InlineData("/health", Endpoint.Health)]
    [InlineData("/agent", Endpoint.GatewayStatus)]
    [InlineData("/state", Endpoint.State)]
    [InlineData("/events", Endpoint.EventStream)]
    [InlineData("/animation", Endpoint.Animation)]
    [InlineData("/say", Endpoint.Say)]
    [InlineData("/summon", Endpoint.Summon)]
    [InlineData("/event", Endpoint.Event)]
    [InlineData("/agent/event", Endpoint.Event)]
    [InlineData("/permission", Endpoint.Permission)]
    [InlineData("/agent/permission", Endpoint.Permission)]
    [InlineData("/question", Endpoint.Question)]
    [InlineData("/agent/question", Endpoint.Question)]
    [InlineData("/permission/1-2", Endpoint.PermissionById, "1-2")]
    [InlineData("/agent/permission/1-2", Endpoint.PermissionById, "1-2")]
    [InlineData("/question/1-2", Endpoint.QuestionById, "1-2")]
    [InlineData("/agent/question/1-2", Endpoint.QuestionById, "1-2")]
    [InlineData("/permission/", Endpoint.PermissionById)]
    [InlineData("/agent-event/claude-code", Endpoint.NativeEvent, "claude-code")]
    [InlineData("/agent/native/claude-code", Endpoint.NativeEvent, "claude-code")]
    [InlineData("/agent-event/", Endpoint.NativeEvent)]
    [InlineData("/agent-event", Endpoint.Unknown)]
    [InlineData("/agent/native", Endpoint.Unknown)]
    [InlineData("/agent/", Endpoint.Unknown)]
    [InlineData("/agent/state", Endpoint.Unknown)]
    [InlineData("/agent/health", Endpoint.Unknown)]
    [InlineData("/agent/permission/1/2", Endpoint.Unknown)]
    [InlineData("/permission/1/2", Endpoint.Unknown)]
    [InlineData("/State", Endpoint.Unknown)]
    [InlineData("//event", Endpoint.Unknown)]
    [InlineData("/", Endpoint.Unknown)]
    [InlineData("", Endpoint.Unknown)]
    internal void Knows_every_path(string path, Endpoint endpoint, string argument = "") =>
        Assert.Equal(new ApiRoute(endpoint, argument), ApiRoute.Parse(path));

    [Fact]
    public void Only_the_pet_itself_needs_an_administrator() => Assert.Equal(
        [Endpoint.State, Endpoint.EventStream, Endpoint.Animation, Endpoint.Say, Endpoint.Summon],
        Enum.GetValues<Endpoint>().Where(endpoint => new ApiRoute(endpoint).RequiresAdministrator));
}
