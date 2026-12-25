using AtPet.Companion.Tests.ViewModels.Support;
using AtPet.Companion.ViewModels;
using AtPet.Core.Settings;
using AtPet.Gateway;

namespace AtPet.Companion.Tests.ViewModels;

public sealed class GatewayViewModelTests
{
    static void Run(Func<TestShell, GatewayViewModel, Task> test, int? lockedPort = null) => UiLoop.Run(async ui =>
    {
        await using var shell = await TestShell.OpenAsync(ui, lockedPort);
        await test(shell, shell.Shell.Agents.Gateway);
    });

    [Fact]
    public void Says_where_the_api_listens() => Run((test, gateway) =>
    {
        Assert.True(gateway.IsOnline);
        Assert.False(gateway.IsOffline);
        string ready = $"Ready on 127.0.0.1:{test.Host.Gateway.Gateway!.Address.Port}";
        Assert.Equal(ready, gateway.Summary);
        Assert.Equal("Local API, " + ready, gateway.SpokenSummary);
        Assert.False(test.Shell.IsOffline);
        return Task.CompletedTask;
    });

    [Fact]
    public void A_new_port_applies_at_once() => Run(async (test, gateway) =>
    {
        int port = Ports.Free();
        gateway.PortText = $" {port} ";
        Assert.True(gateway.ApplyPortCommand.CanExecute(null));
        await gateway.ApplyPortCommand.ExecuteAsync(null);
        Assert.Equal(port, test.Host.Gateway.Gateway!.Address.Port);
        Assert.Equal(port, test.Host.Settings.Current.ApiPort);
        Assert.Null(gateway.Notice);
        Assert.False(gateway.ApplyPortCommand.CanExecute(null));
        Assert.True(gateway.CanEditPort);
    });

    [Fact]
    public void A_port_in_use_leaves_the_api_running_on_the_old_one() => Run(async (test, gateway) =>
    {
        using var other = Ports.Occupy(out int port);
        int before = test.Host.Settings.Current.ApiPort;
        gateway.PortText = port.ToString();
        await gateway.ApplyPortCommand.ExecuteAsync(null);
        Assert.True(gateway.IsOnline);
        Assert.Equal(before, test.Host.Settings.Current.ApiPort);
        Assert.Equal(NoticeKind.Error, gateway.Notice!.Kind);
        Assert.StartsWith($"Port {port} is used", gateway.Notice.Detail);
    });

    [Theory]
    [InlineData("")]
    [InlineData("80")]
    [InlineData("1023")]
    [InlineData("65536")]
    [InlineData("-9000")]
    [InlineData("9,000")]
    [InlineData("port")]
    public void Impossible_ports_cannot_be_applied(string text) => Run((_, gateway) =>
    {
        gateway.PortText = text;
        Assert.True(gateway.HasPortProblem);
        Assert.Equal("Enter a number from 1024 to 65535", gateway.PortProblem);
        Assert.False(gateway.ApplyPortCommand.CanExecute(null));
        return Task.CompletedTask;
    });

    [Fact]
    public void A_port_from_the_environment_is_locked_and_explained() => Run((_, gateway) =>
    {
        Assert.False(gateway.CanEditPort);
        Assert.Equal("50123", gateway.PortText);
        Assert.Equal("The environment variable AT_PET_PORT sets it to 50123", gateway.PortHint);
        gateway.PortText = "50124";
        Assert.False(gateway.ApplyPortCommand.CanExecute(null));
        return Task.CompletedTask;
    }, lockedPort: 50123);

    [Fact]
    public void Turning_the_key_off_needs_a_yes() => Run(async (test, gateway) =>
    {
        int moved = 0;
        gateway.PropertyChanged += (_, e) => moved += e.PropertyName == nameof(GatewayViewModel.RequireKey) ? 1 : 0;
        await gateway.ChangeRequireKeyAsync(false);
        Assert.True(gateway.RequireKey);
        Assert.Equal(1, moved);
        Assert.Equal(["Turn the key off?"], test.Dialogs.Questions);

        test.Dialogs.Confirms = true;
        await gateway.ChangeRequireKeyAsync(false);
        Assert.False(gateway.RequireKey);
        Assert.EndsWith("open to every program on this PC", gateway.Summary);

        await gateway.ChangeRequireKeyAsync(true);
        Assert.True(gateway.RequireKey);
        Assert.Equal(2, test.Dialogs.Questions.Count);
    });

    /// <summary>The switch stays enabled during the restart, because it would lose the focus otherwise.</summary>
    [Fact]
    public void Another_press_while_the_key_changes_moves_the_switch_back() => Run(async (test, gateway) =>
    {
        test.Dialogs.Confirms = true;
        var first = gateway.ChangeRequireKeyAsync(false);
        Assert.True(gateway.IsRestarting);
        int moved = 0;
        gateway.PropertyChanged += (_, e) => moved += e.PropertyName == nameof(GatewayViewModel.RequireKey) ? 1 : 0;
        await gateway.ChangeRequireKeyAsync(true);
        Assert.Equal(1, moved);
        await first;
        Assert.False(gateway.RequireKey);
        Assert.False(gateway.IsRestarting);
    });

    [Fact]
    public void Damaged_keys_are_explained_and_a_retry_recovers() => Run(async (test, gateway) =>
    {
        string store = Path.Combine(test.Profile.Paths.CredentialsDirectory, "clients.json"), good = File.ReadAllText(store);
        File.WriteAllText(store, "damaged");
        await gateway.RetryCommand.ExecuteAsync(null);
        Assert.True(gateway.IsOffline);
        Assert.True(test.Shell.IsOffline);
        Assert.Equal("Offline", gateway.Summary);
        Assert.Equal("Agents, local API offline", test.Shell.AgentsName);
        Assert.StartsWith($"The key file {store} is damaged.", gateway.Problem);

        File.WriteAllText(store, good);
        await gateway.RetryCommand.ExecuteAsync(null);
        Assert.True(gateway.IsOnline);
        Assert.Equal("", gateway.Problem);
        Assert.Equal("Agents", test.Shell.AgentsName);
    });

    [Fact]
    public void A_folder_that_keeps_the_keys_out_is_not_called_damaged() => Run(async (test, gateway) =>
    {
        string folder = test.Profile.Paths.CredentialsDirectory;
        Directory.Delete(folder, recursive: true);
        File.WriteAllText(folder, "a file where the folder should be");
        await ExpectAsync<IOException>();

        File.Delete(folder);
        Directory.CreateDirectory(Path.Combine(folder, "clients.json"));
        await ExpectAsync<UnauthorizedAccessException>();

        async Task ExpectAsync<T>() where T : Exception
        {
            await gateway.RetryCommand.ExecuteAsync(null);
            Assert.IsType<T>(Assert.IsType<GatewayFailure>(test.Host.Gateway.Status.Value).Error, exactMatch: false);
            Assert.StartsWith($"At-Pet can't read or write its key file in {folder}.", gateway.Problem);
        }
    });

    [Fact]
    public void Switches_change_the_settings() => Run((test, gateway) =>
    {
        gateway.ReceiveEvents = false;
        gateway.ForwardPermissions = false;
        gateway.ShowSubagents = true;
        Assert.True(test.Host.Settings.Current is { GatewayEnabled: false, ForwardPermissions: false, ShowSubagents: true });
        return Task.CompletedTask;
    });

    [Fact]
    public void An_unused_entry_is_gone_on_the_next_visit() => Run((test, gateway) =>
    {
        gateway.PortText = "nonsense";
        test.Shell.Close();
        test.Shell.Open();
        Assert.Equal(test.Host.Gateway.Gateway!.Address.Port.ToString(), gateway.PortText);
        return Task.CompletedTask;
    });
}
