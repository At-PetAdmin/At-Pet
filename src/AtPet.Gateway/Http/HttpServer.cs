using System.Net;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Transport.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AtPet.Gateway.Http;

/// <summary>
/// Kestrel without a host. A host would read configuration files and environment variables, log requests and
/// take over Ctrl+C, none of which belongs in a desktop app.
/// </summary>
internal sealed class HttpServer : IAsyncDisposable
{
    /// <summary>Only used up by clients that do not read their responses; they are then disconnected.</summary>
    static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(1);

    readonly KestrelServer kestrel;
    readonly CancellationTokenSource stopping;
    readonly TimeProvider time;
    readonly Lazy<Task> stop;

    HttpServer(KestrelServer kestrel, CancellationTokenSource stopping, TimeProvider time)
    {
        (this.kestrel, this.stopping, this.time) = (kestrel, stopping, time);
        Address = new(kestrel.Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.Single());
        stop = new(StopAsync);
    }

    public Uri Address { get; }

    /// <param name="createHandler">Receives a token that ends long requests when the server stops.</param>
    public static async Task<HttpServer> StartAsync(int port, Func<CancellationToken, RequestDelegate> createHandler, TimeProvider time,
        CancellationToken cancel)
    {
        var options = new KestrelServerOptions { AddServerHeader = false };
        options.Limits.MaxConcurrentConnections = 64;
        options.Limits.MaxRequestBodySize = BodyReader.MaxBytes;
        options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
        options.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(10);
        options.Limits.MinRequestBodyDataRate = null; // ApiHandler limits the whole body instead
        options.Listen(IPAddress.Loopback, port, listen => listen.Protocols = HttpProtocols.Http1);

        var logging = NullLoggerFactory.Instance;
        var kestrel = new KestrelServer(Options.Create(options),
            new SocketTransportFactory(Options.Create(new SocketTransportOptions()), logging), logging);
        var stopping = new CancellationTokenSource();
        try
        {
            await kestrel.StartAsync(new Application(createHandler(stopping.Token)), cancel).ConfigureAwait(false);
            return new(kestrel, stopping, time);
        }
        catch
        {
            kestrel.Dispose();
            stopping.Dispose();
            throw;
        }
    }

    public ValueTask DisposeAsync() => new(stop.Value);

    async Task StopAsync()
    {
        await stopping.CancelAsync().ConfigureAwait(false);
        using var timeout = new CancellationTokenSource(StopTimeout, time);
        await kestrel.StopAsync(timeout.Token).ConfigureAwait(false);
        kestrel.Dispose();
        stopping.Dispose();
    }

    sealed class Application(RequestDelegate handler) : IHttpApplication<HttpContext>
    {
        public HttpContext CreateContext(IFeatureCollection features) => new DefaultHttpContext(features);
        public Task ProcessRequestAsync(HttpContext context) => handler(context);
        public void DisposeContext(HttpContext context, Exception? exception) { }
    }
}
