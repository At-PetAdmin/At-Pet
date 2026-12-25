using AtPet.Bridge;
using AtPet.Bridge.Hooks;
using AtPet.Bridge.Launch;
using AtPet.Bridge.Mcp;
using AtPet.Bridge.Packing;

var host = CommandHost.ForProcess();
return args switch
{
    ["hook", .. var rest] => await HookCommand.RunAsync(rest, host),
    ["mcp"] => await McpCommand.RunAsync(host),
    ["run-mimoagent", .. var rest] => await MimoAgentCommand.RunAsync(rest, host),
    ["pack-pet", .. var rest] => PackCommand.Run(rest, host),
    _ => ShowUsage()
};

int ShowUsage()
{
    host.WriteError($"""
        Connects AI agents to At-Pet on this computer.

        atpet-bridge {HookArguments.Usage}
        atpet-bridge mcp
        atpet-bridge {MimoAgentCommand.Usage}
        atpet-bridge {PackCommand.Usage}
        """);
    return 2;
}
