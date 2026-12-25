using AtPet.Bridge.Client;
using AtPet.Bridge.Json;

namespace AtPet.Bridge.Hooks;

/// <summary>
/// Runs once per Agent hook: reads the payload and reports it to At-Pet. The Agent waits for this process and may
/// treat its output or a failure as a decision, so it stays silent and exits with 0 unless --strict was given.
/// </summary>
internal static class HookCommand
{
    static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(2);

    public static async Task<int> RunAsync(string[] args, CommandHost host)
    {
        var arguments = HookArguments.Parse(args);
        try
        {
            if (arguments.Profile == "") return Fail("--profile is required", 2);
            await ReportAsync(arguments, host);
            return 0;
        }
        catch (Exception problem)
        {
            return Fail(problem.Message, 1);
        }

        int Fail(string message, int exitCode)
        {
            if (!arguments.Strict) return 0;
            host.WriteError("atpet-bridge: " + message);
            return exitCode;
        }
    }

    static async Task ReportAsync(HookArguments arguments, CommandHost host)
    {
        var profile = AgentProfile.Load(arguments.Profile);
        var payload = HookPayload.Parse(await HookInput.ReadAsync(host.Input, host.Time));
        string hook = EventMapper.ResolveHook(profile, payload, arguments.Hook);
        if (arguments.CaptureFile != "") Capture(arguments, hook, payload, host.Time.GetUtcNow());
        if (hook == "") throw new InvalidDataException("the payload does not name its hook; add --hook <HookName> to the command");

        if (profile.Permission is { } permission && JsText.Normalize(AgentProfile.Text(permission, "hook")) == hook)
        {
            string sessionId = EventMapper.ResolveSession(profile, payload, hook, host.WorkingDirectory).Id;
            if (arguments.Print)
            {
                host.Write(JsonText.Write(new JsObject { ["sessionId"] = sessionId, ["hookToken"] = hook }) + "\n");
                return;
            }
            using var asking = Connect();
            if (await PermissionRelay.AskAsync(profile, payload, sessionId, asking, host.Time) is { } allow
                && PermissionRelay.Answer(profile, allow) is { } answer)
                host.Write(JsonText.Write(answer));
            return;
        }

        if (EventMapper.Map(profile, payload, hook, host.WorkingDirectory) is not { } body) return;
        if (arguments.Print)
        {
            host.Write(JsonText.Write(body) + "\n");
            return;
        }
        EventMapper.AddOrdering(body, payload, hook, host.Time.GetUtcNow());
        using var client = Connect();
        var reply = await client.SendAsync(HttpMethod.Post, "/event", body);
        if (!reply.IsSuccess) throw new AtPetException($"At-Pet event rejected: HTTP {(int)reply.Status}");

        AtPetClient Connect()
        {
            string address = arguments.Url != "" ? arguments.Url : host.Setting("AT_PET_URL") ?? AtPetClient.DefaultOrigin;
            return new(AtPetClient.ParseOrigin(address), profile.AgentApp, RequestTimeout, host);
        }
    }

    static void Capture(HookArguments arguments, string hook, HookPayload payload, DateTimeOffset now)
    {
        var record = new JsObject
        {
            ["at"] = JsText.Timestamp(now),
            ["profile"] = arguments.Profile,
            ["hook"] = hook,
            ["payload"] = payload.Json
        };
        try
        {
            File.AppendAllText(arguments.CaptureFile, JsonText.Write(record) + "\n");
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            // Diagnostics must not cost the user the event.
        }
    }
}
