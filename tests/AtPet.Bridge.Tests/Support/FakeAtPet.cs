using System.Collections.Concurrent;
using AtPet.Bridge.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace AtPet.Bridge.Tests.Support;

internal sealed record Received(string Method, string Path, string? Authorization, string? ContentType, string Body)
{
    public JsObject Json => JsonText.Parse(Body) is JsObject json ? json : [];
}

internal sealed record Reply(string Body = "{}", int Status = 200, string? Location = null);

/// <summary>Answers like At-Pet on a free loopback port and remembers what it was asked.</summary>
internal sealed class FakeAtPet : IAsyncDisposable
{
    readonly WebApplication app;
    readonly ConcurrentQueue<Received> requests = new();

    FakeAtPet(WebApplication app) => this.app = app;

    public string Url => app.Urls.Single();
    public Received[] Requests => [.. requests];

    public static async Task<FakeAtPet> StartAsync(Func<Received, Reply>? answer = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        var fake = new FakeAtPet(app);
        app.Run(async context =>
        {
            using var reader = new StreamReader(context.Request.Body);
            var received = new Received(context.Request.Method, context.Request.Path, context.Request.Headers.Authorization,
                context.Request.ContentType, await reader.ReadToEndAsync());
            fake.requests.Enqueue(received);
            var reply = answer?.Invoke(received) ?? new("""{"ok":true}""", 202);
            context.Response.StatusCode = reply.Status;
            context.Response.ContentType = "application/json";
            if (reply.Location != null) context.Response.Headers.Location = reply.Location;
            await context.Response.WriteAsync(reply.Body);
        });
        await app.StartAsync();
        return fake;
    }

    /// <summary>An address nobody listens on.</summary>
    public static async Task<string> UnusedUrlAsync()
    {
        await using var fake = await StartAsync();
        return fake.Url;
    }

    public ValueTask DisposeAsync() => app.DisposeAsync();
}
