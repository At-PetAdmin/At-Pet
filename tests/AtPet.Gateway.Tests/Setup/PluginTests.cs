using System.ComponentModel;
using System.Diagnostics;

namespace AtPet.Gateway.Tests.Setup;

/// <summary>Runs the installed plugins in Node.js against a real gateway. Their host is imitated below.</summary>
public sealed class PluginTests : IAsyncLifetime
{
    /// <summary>Gives a scenario <c>emit(type, data)</c> and <c>tool(moment, event)</c>, which wait until everything was sent.</summary>
    const string Harness = """
        const real = globalThis.fetch;
        let pending = 0;
        globalThis.fetch = (...request) => { pending++; return real(...request).finally(() => pending--); };
        const sent = async () => { do await new Promise((resolve) => setTimeout(resolve, 1)); while (pending); };
        """;

    const int TypeScriptIsUnknown = 77;

    const string OpenCode = "if (!process.features.typescript) process.exit(77);\n" + Harness + """
        const { default: plugin } = await import('./at-pet.ts');
        const tools = {};
        let stream;
        const hook = (name, handler) => { tools[name] = handler; return { dispose() {} }; };
        await plugin.setup({ tool: { hook }, permission: { hook },
          event: { subscribe: () => new ReadableStream({ start(controller) { stream = controller; } }) } });
        const emit = async (type, data = {}) => { stream.enqueue({ type, data: { sessionID: 's', ...data } }); await sent(); };
        const tool = async (moment, event = {}) => { tools['execute.' + moment]({ sessionID: 's', tool: 'read', ...event }); await sent(); };
        """;

    const string MimoCode = Harness + """
        const { default: plugin } = await import('./at-pet.js');
        const hooks = await plugin.server();
        const emit = async (type, properties = {}) => { await hooks.event({ event: { type, properties: { sessionID: 's', ...properties } } }); await sent(); };
        const tool = async (moment, event = {}) => { await hooks['tool.execute.' + moment]({ sessionID: 's', tool: 'read', ...event }); await sent(); };
        """;

    readonly TempDirectory files = new();
    TestGateway test = null!;

    public async ValueTask InitializeAsync()
    {
        test = await TestGateway.StartAsync();
        test.Time.SetUtcNow(DateTimeOffset.UtcNow);
        var setup = new AgentSetup(files["home"], "", files["bridge"]);
        foreach (string agent in (string[])["opencode", "mimocode"]) setup.Configure(agent, test.Gateway.Address.Port);
        files.Write("node_modules/@opencode/plugin/package.json", """{ "type": "module", "exports": "./index.js" }""");
        files.Write("node_modules/@opencode/plugin/index.js", "export const Plugin = { define: (plugin) => plugin };");
    }

    public async ValueTask DisposeAsync()
    {
        await test.DisposeAsync();
        files.Dispose();
    }

    async Task<string> RunAsync(string agent, string script)
    {
        string folder = $"home/.config/{agent}/plugins/";
        files.Write(folder + "scenario.mjs", script);
        var start = new ProcessStartInfo("node", "scenario.mjs")
        {
            WorkingDirectory = files[folder], RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
            Environment = { ["AT_PET_API_TOKEN"] = test.TokenOf(agent), ["AT_PET_URL"] = null, ["AT_PET_HOME"] = null,
                ["AT_PET_CREDENTIALS"] = null, ["LOCALAPPDATA"] = files["Local"] }
        };
        try
        {
            using var node = Process.Start(start)!;
            var errors = node.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            string output = await node.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            await node.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.SkipWhen(node.ExitCode == TypeScriptIsUnknown, "This Node.js is too old for a plugin in TypeScript.");
            Assert.True(node.ExitCode == 0, await errors);
            return output;
        }
        catch (Win32Exception)
        {
            Assert.Skip("Node.js is not installed.");
            return "";
        }
    }

    (string, string)[] Results => [.. test.Gateway.Read().Results.Select(result => (result.SessionId, result.Animation))];

    [Theory]
    [InlineData("opencode", OpenCode, "await emit('session.execution.started');", "await emit('session.execution.succeeded');")]
    [InlineData("opencode", OpenCode, "", "")]
    [InlineData("mimocode", MimoCode, "", "")]
    public async Task Every_finished_turn_is_done_once(string agent, string host, string start, string end)
    {
        await RunAsync(agent, host + $$"""
            await emit('session.created');
            for (let turn = 0; turn < 2; turn++) {
              {{start}}
              await emit('session.status', { status: { type: 'busy' } });
              await tool('before');
              await tool('after', { status: 'completed' });
              {{end}}
              await emit('session.status', { status: { type: 'idle' } });
              await emit('session.idle');
            }
            """);
        Assert.Equal([("s", "done"), ("s", "done")], Results);
    }

    [Theory]
    [InlineData("opencode", OpenCode, "'session.execution.failed', { error: { type: 'provider', message: 'no credit' } }", "error")]
    [InlineData("opencode", OpenCode, "'session.execution.interrupted', { reason: 'user' }", "cancelled")]
    [InlineData("opencode", OpenCode, "'session.error', { error: { name: 'ApiError' } }", "error")]
    [InlineData("mimocode", MimoCode, "'session.error', { error: { name: 'ApiError' } }", "error")]
    [InlineData("mimocode", MimoCode, "'session.error', { error: { name: 'MessageAbortedError' } }", "cancelled")]
    public async Task A_turn_that_fails_or_is_stopped_is_not_done(string agent, string host, string end, string animation)
    {
        await RunAsync(agent, host + $$"""
            await emit('session.status', { status: { type: 'busy' } });
            await emit({{end}});
            await emit('session.status', { status: { type: 'idle' } });
            await emit('session.idle');
            """);
        Assert.Equal([("s", animation)], Results);
    }

    [Theory]
    [InlineData("opencode", OpenCode, "{ sessionID: 'child', parentID: 's' }")]
    [InlineData("mimocode", MimoCode, "{ sessionID: 'child', info: { id: 'child', parentID: 's' } }")]
    public async Task A_subagent_does_not_finish_the_task(string agent, string host, string created)
    {
        await RunAsync(agent, host + $$"""
            await emit('session.status', { status: { type: 'busy' } });
            await emit('session.created', {{created}});
            for (let turn = 0; turn < 2; turn++) {
              await emit('session.status', { sessionID: 'child', status: { type: 'busy' } });
              await emit('session.idle', { sessionID: 'child' });
            }
            """);
        Assert.Empty(Results);
        Assert.Equal(("s", "thinking"), test.Gateway.Read().Sessions.Select(session => (session.SessionId, session.Animation)).Single());
    }

    [Theory]
    [InlineData("opencode", OpenCode)]
    [InlineData("mimocode", MimoCode)]
    public async Task Nothing_is_done_before_something_was_asked(string agent, string host)
    {
        await RunAsync(agent, host + "await emit('session.created'); await emit('session.idle'); await emit('session.idle', { sessionID: 'unknown' });");
        Assert.Empty(Results);
        Assert.Empty(test.Gateway.Read().Sessions);
        Assert.Contains(agent, test.Gateway.Read().ConnectedAgents);
    }

    [Theory]
    [InlineData("Permission denied in At-Pet.", "thinking")]
    [InlineData("No such file", "error")]
    public async Task A_tool_the_user_refused_has_not_failed(string reason, string animation)
    {
        await RunAsync("opencode", OpenCode + $$"""
            await emit('session.execution.started');
            await tool('before');
            await tool('after', { status: 'error', error: { message: '{{reason}}' } });
            """);
        Assert.Equal(animation, Assert.Single(test.Gateway.Read().Sessions).Animation);
    }

    [Fact]
    public async Task Plugins_find_a_disposable_profile_where_AtPet_does()
    {
        string[] homes = [@"C:\p", "C:/p", "c:/p", @"\\server\p", "//server/p", @"\\?\C:\p", @"\?p", @"\p", "/p", @"\", "C:p", "C:", "1:/p", "p", " C:/p", ""];
        string output = await RunAsync("opencode", $$"""
            import { credentialPath } from './client-auth.mjs';
            for (const home of {{System.Text.Json.JsonSerializer.Serialize(homes)}}) {
              process.env.AT_PET_HOME = home;
              console.log(credentialPath().startsWith(process.env.LOCALAPPDATA) ? 'usual' : 'disposable');
            }
            """);
        Assert.Equal(homes.Select(home => (home, Path.IsPathFullyQualified(home) ? "disposable" : "usual")),
            homes.Zip(output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)));
    }
}
