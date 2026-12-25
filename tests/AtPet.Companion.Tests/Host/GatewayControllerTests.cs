using System.Net;
using System.Net.NetworkInformation;
using AtPet.Companion.Tests.ViewModels.Support;
using AtPet.Core.Settings;
using AtPet.Gateway;

namespace AtPet.Companion.Tests.Host;

public sealed class GatewayControllerTests
{
    /// <summary>A controller with a running gateway on a free port, unless <paramref name="starts"/> is false.</summary>
    static void Run(Func<UiLoop, Setup, Task> test, int? lockedPort = null, bool starts = true) => UiLoop.Run(async ui =>
    {
        using var profile = new TestProfile();
        await using var settings = new SettingsService(profile.Paths);
        // Port 0 picks a free one. It is never written to disk, where 0 is not valid.
        settings.Update(s => s with { ApiPort = 0 });
        await using var controller = new GatewayController(profile.Paths, settings, ui, TimeProvider.System, lockedPort);
        var setup = new Setup(profile, settings, controller);
        controller.StatusChanged += () => setup.Statuses.Add(controller.Status.Value!.GetType());
        if (starts) Assert.IsType<GatewayOnline>((await controller.RestartAsync()).Value);
        await test(ui, setup);
    });

    sealed record Setup(TestProfile Profile, SettingsService Settings, GatewayController Controller)
    {
        public List<Type> Statuses { get; } = [];
        public LocalGateway Gateway => Controller.Gateway!;
        public string Credentials => Path.Combine(Profile.Paths.CredentialsDirectory, "clients.json");
    }

    static async Task<HttpStatusCode> AskAsync(Uri address, string path)
    {
        using var http = new HttpClient { BaseAddress = address, Timeout = TimeSpan.FromSeconds(5) };
        using var response = await http.GetAsync(path);
        return response.StatusCode;
    }

    [Fact]
    public void Starts_with_the_settings() => Run(async (_, test) =>
    {
        Assert.IsType<GatewayStarting>(test.Controller.Status.Value);
        Assert.Null(test.Controller.Gateway);
        int port = Ports.Free();
        test.Settings.Update(s => s with { ApiPort = port, RequireApiKey = false, GatewayEnabled = false, MutedAgents = s.MutedAgents.Add("zcode") });

        var online = Assert.IsType<GatewayOnline>((await test.Controller.RestartAsync()).Value);
        Assert.Equal(port, online.Address.Port);
        Assert.Equal(online.Address, test.Gateway.Address);
        Assert.Equal(HttpStatusCode.OK, await AskAsync(online.Address, "state"));
        Assert.False(test.Gateway.Policy.Enabled);
        Assert.Equal(["zcode"], test.Gateway.Policy.MutedAgents);
        Assert.Equal([typeof(GatewayOnline)], test.Statuses);
    }, starts: false);

    [Fact]
    public void Settings_apply_to_the_running_gateway() => Run((_, test) =>
    {
        var gateway = test.Gateway;
        test.Settings.Update(s => s with { ForwardPermissions = false });
        Assert.True(gateway.Policy is { Enabled: true, ForwardPermissions: false });
        test.Settings.Update(s => s with { GatewayEnabled = false, MutedAgents = s.MutedAgents.Add("trae") });
        Assert.True(gateway.Policy is { Enabled: false, ForwardPermissions: false });
        Assert.Equal(["trae"], gateway.Policy.MutedAgents);

        // Moving a slider is no news for everybody who follows GET /events.
        var policy = gateway.Policy;
        test.Settings.Update(s => s with { GravityScale = 2 });
        Assert.Same(policy, gateway.Policy);
        Assert.Same(gateway, test.Controller.Gateway);
        return Task.CompletedTask;
    });

    [Fact]
    public void A_new_port_is_saved_once_it_works() => Run(async (_, test) =>
    {
        var old = test.Gateway.Address;
        int port = Ports.Free();
        var result = Assert.IsType<GatewayOnline>((await test.Controller.RestartAsync(port: port)).Value);
        Assert.Equal((port, port), (result.Address.Port, test.Settings.Current.ApiPort));
        Assert.Equal(HttpStatusCode.OK, await AskAsync(result.Address, "health"));
        await Assert.ThrowsAsync<HttpRequestException>(() => AskAsync(old, "health"));
    });

    [Fact]
    public void A_port_in_use_does_not_even_interrupt_the_running_gateway() => Run(async (_, test) =>
    {
        using var other = Ports.Occupy(out int port);
        var before = test.Gateway;
        test.Statuses.Clear();
        var failure = Assert.IsType<GatewayFailure>((await test.Controller.RestartAsync(port: port)).Value);
        Assert.Equal((GatewayFailureReason.PortUnavailable, port), (failure.Reason, failure.Port));
        Assert.Same(before, test.Gateway);
        Assert.IsType<GatewayOnline>(test.Controller.Status.Value);
        Assert.Equal(0, test.Settings.Current.ApiPort);
        Assert.Empty(test.Statuses);
        Assert.Equal(HttpStatusCode.OK, await AskAsync(before.Address, "health"));
    });

    [Fact]
    public void A_key_requirement_that_cannot_be_met_is_rolled_back() => Run(async (_, test) =>
    {
        await test.Controller.RestartAsync(requireKey: false);
        Assert.False(test.Settings.Current.RequireApiKey);
        var address = test.Gateway.Address;
        string good = File.ReadAllText(test.Credentials);
        File.WriteAllText(test.Credentials, "damaged");
        test.Statuses.Clear();

        var failure = Assert.IsType<GatewayFailure>((await test.Controller.RestartAsync(requireKey: true)).Value);
        Assert.Equal(GatewayFailureReason.CredentialsUnusable, failure.Reason);
        Assert.False(test.Settings.Current.RequireApiKey);
        Assert.Equal(address, test.Gateway.Address);
        Assert.Equal(HttpStatusCode.OK, await AskAsync(address, "state"));
        Assert.Equal([typeof(GatewayStarting), typeof(GatewayOnline)], test.Statuses);

        File.WriteAllText(test.Credentials, good);
        Assert.IsType<GatewayOnline>((await test.Controller.RestartAsync(requireKey: true)).Value);
        Assert.True(test.Settings.Current.RequireApiKey);
        Assert.Equal(HttpStatusCode.Unauthorized, await AskAsync(test.Gateway.Address, "state"));
    });

    [Fact]
    public void Without_a_gateway_the_failure_is_the_status_and_a_retry_helps() => Run(async (_, test) =>
    {
        int port;
        using (Ports.Occupy(out port))
        {
            test.Settings.Update(s => s with { ApiPort = port });
            Assert.IsType<GatewayFailure>((await test.Controller.RestartAsync()).Value);
            Assert.IsType<GatewayFailure>(test.Controller.Status.Value);
            Assert.Null(test.Controller.Gateway);
        }
        Assert.IsType<GatewayOnline>((await test.Controller.RestartAsync()).Value);
        Assert.Equal(port, test.Gateway.Address.Port);
        Assert.Equal([typeof(GatewayFailure), typeof(GatewayOnline)], test.Statuses);
    }, starts: false);

    [Fact]
    public void The_environment_decides_the_port_but_does_not_change_the_settings() => Run(async (_, test) =>
    {
        // The locked port of this test is 0, which stands for any other than the saved one.
        test.Settings.Update(s => s with { ApiPort = 1024 });
        await test.Controller.RestartAsync(port: 1025, requireKey: false);
        Assert.InRange(test.Gateway.Address.Port, 1026, 65535);
        Assert.Equal((1024, false), (test.Settings.Current.ApiPort, test.Settings.Current.RequireApiKey));
    }, lockedPort: 0, starts: false);

    [Fact]
    public void Restarts_happen_one_after_the_other() => Run(async (_, test) =>
    {
        int port = Ports.Free();
        var results = await Task.WhenAll(test.Controller.RestartAsync(requireKey: false), test.Controller.RestartAsync(port: port),
            test.Controller.RestartAsync(), test.Controller.RestartAsync(requireKey: true));
        Assert.All(results, result => Assert.IsType<GatewayOnline>(result.Value));
        Assert.Equal(port, test.Gateway.Address.Port);
        Assert.Equal((port, true), (test.Settings.Current.ApiPort, test.Settings.Current.RequireApiKey));
        Assert.Equal(HttpStatusCode.Unauthorized, await AskAsync(test.Gateway.Address, "state"));
    });

    [Fact]
    public void A_burst_of_activity_is_announced_once_on_the_ui_thread() => Run(async (ui, test) =>
    {
        List<int> threads = [];
        test.Controller.ActivityChanged += () => threads.Add(Environment.CurrentManagedThreadId);
        // The UI thread is busy here until the await below.
        var gateway = test.Gateway;
        Task.Run(() =>
        {
            for (int i = 1; i <= 100; i++) gateway.Policy = new(ForwardPermissions: i % 2 == 0);
        }).Wait();
        Assert.Empty(threads);
        await CatchUpAsync();
        Assert.Equal([Environment.CurrentManagedThreadId], threads);

        gateway.Policy = new(Enabled: false);
        await CatchUpAsync();
        Assert.Equal(2, threads.Count);

        // Everything that is waiting for the UI thread now comes before this.
        Task CatchUpAsync()
        {
            var done = new TaskCompletionSource();
            ui.Post(done.SetResult);
            return done.Task;
        }
    });

    [Fact]
    public void Stops_while_the_ui_thread_is_blocked() => Run((_, test) =>
    {
        var address = test.Gateway.Address;
        Assert.True(Task.Run(() => test.Controller.DisposeAsync().AsTask()).Wait(TimeSpan.FromSeconds(5)));
        Assert.Null(test.Controller.Gateway);
        using var free = Ports.Occupy(address.Port);
        return Task.CompletedTask;
    });

    [Fact]
    public void Stopping_during_a_start_leaves_nothing_behind() => Run(async (_, test) =>
    {
        int port = Ports.Free();
        test.Settings.Update(s => s with { ApiPort = port });
        var starting = test.Controller.RestartAsync();
        await test.Controller.DisposeAsync();
        Assert.IsType<GatewayStarting>((await starting).Value);
        Assert.Null(test.Controller.Gateway);
        using (Ports.Occupy(port)) { }
        Assert.IsType<GatewayStarting>((await test.Controller.RestartAsync()).Value);
        Assert.Null(test.Controller.Gateway);
    }, starts: false);

    [Fact]
    public void Stopping_just_after_a_start_leaves_nothing_behind_either() => Run(async (_, test) =>
    {
        int port = Ports.Free();
        test.Settings.Update(s => s with { ApiPort = port });
        var starting = test.Controller.RestartAsync();
        // The gateway is up, but the UI thread is busy here and has not heard of it.
        Assert.True(SpinWait.SpinUntil(IsListening, TimeSpan.FromSeconds(10)));
        await test.Controller.DisposeAsync();
        Assert.IsType<GatewayStarting>((await starting).Value);
        Assert.Null(test.Controller.Gateway);
        Assert.False(IsListening());

        // Only looks. Trying the port would take it away from the gateway.
        bool IsListening() => IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(listener => listener.Port == port);
    }, starts: false);
}
