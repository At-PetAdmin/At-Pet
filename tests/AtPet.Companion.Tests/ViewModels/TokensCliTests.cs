namespace AtPet.Companion.Tests.ViewModels;

public sealed class TokensCliTests
{
    [Theory]
    [InlineData(UsageAction.SignIn, "login")]
    [InlineData(UsageAction.Preview, "submit --dry-run")]
    [InlineData(UsageAction.Upload, "submit")]
    public void Only_explicit_upload_submits(UsageAction action, string expected)
    {
        var info = TokensCli.Command(@"C:\Program Files\tokens.exe", action);
        Assert.False(info.UseShellExecute);
        Assert.Equal(expected, string.Join(" ", info.ArgumentList));
    }

    [Fact]
    public async Task Cancelled_upload_never_launches_a_process()
    {
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            TokensCli.RunAsync("missing.exe", UsageAction.Upload, _ => { }, new CancellationToken(true)));
    }
}
