using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using AtPet.Bridge.Json;

namespace AtPet.Bridge.Client;

/// <param name="Body">Empty when the response was not a JSON object.</param>
internal readonly record struct ApiReply(HttpStatusCode Status, JsObject Body)
{
    public bool IsSuccess => (int)Status is >= 200 and <= 299;
}

/// <summary>
/// Sends one Agent's requests to At-Pet on this computer. The credential is read for every request, because
/// At-Pet may replace it while a permission prompt is open.
/// </summary>
/// <param name="origin">From <see cref="ParseOrigin"/>.</param>
/// <param name="timeout">For one call, including the health check it may need. AT_PET_TIMEOUT_MS replaces it.</param>
internal sealed class AtPetClient(Uri origin, string agentApp, TimeSpan timeout, CommandHost host) : IDisposable
{
    public const string DefaultOrigin = "http://127.0.0.1:8765";

    readonly TimeSpan timeout = int.TryParse(host.Setting("AT_PET_TIMEOUT_MS"), out int milliseconds) && milliseconds > 0
        ? TimeSpan.FromMilliseconds(milliseconds) : timeout;

    readonly HttpClient http = new(new SocketsHttpHandler
    {
        UseProxy = false,
        UseCookies = false,
        AllowAutoRedirect = false,
        ConnectCallback = ConnectAsync
    })
    {
        Timeout = Timeout.InfiniteTimeSpan,
        MaxResponseContentBufferSize = 1 << 20
    };

    /// <summary>Accepts only a plain HTTP origin on this computer.</summary>
    /// <exception cref="AtPetException">The address could take a credential anywhere else.</exception>
    public static Uri ParseOrigin(string address) =>
        Uri.TryCreate(address.TrimEnd('/'), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttp
            && uri.Host is "127.0.0.1" or "localhost" or "[::1]"
            && uri is { UserInfo: "", AbsolutePath: "/", Query: "", Fragment: "" }
            ? uri : throw new AtPetException("At-Pet credentials may only be sent to a loopback HTTP origin");

    /// <exception cref="AtPetException">There was no usable answer. HTTP error codes are answers.</exception>
    public Task<ApiReply> SendAsync(HttpMethod method, string path, JsObject? body = null) => WithinTimeoutAsync(async cancel =>
    {
        string? token = ClientCredentials.Find(agentApp, host);
        if (token == null)
        {
            var health = await ExchangeAsync(HttpMethod.Get, "/health", null, null, cancel);
            if (!health.IsSuccess || health.Body["ok"] is not true || health.Body["authenticationRequired"] is not false)
                throw new AtPetException("At-Pet client credential unavailable");
        }
        return await ExchangeAsync(method, path, body, token, cancel);
    });

    /// <summary>The only request that never needs a credential.</summary>
    public Task<ApiReply> GetHealthAsync() =>
        WithinTimeoutAsync(cancel => ExchangeAsync(HttpMethod.Get, "/health", null, null, cancel));

    public void Dispose() => http.Dispose();

    async Task<ApiReply> WithinTimeoutAsync(Func<CancellationToken, Task<ApiReply>> exchange)
    {
        using var deadline = new CancellationTokenSource(timeout);
        try
        {
            return await exchange(deadline.Token);
        }
        catch (HttpRequestException problem)
        {
            throw new AtPetException("fetch failed", problem);
        }
        catch (OperationCanceledException problem)
        {
            throw new AtPetException("The operation was aborted due to timeout", problem);
        }
    }

    async Task<ApiReply> ExchangeAsync(HttpMethod method, string path, JsObject? body, string? token, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(method, new Uri(origin, path));
        if (token != null)
        {
            token = token.Trim();
            // A line break would add headers, and .NET's own complaint about it would quote the credential.
            if (token.AsSpan().ContainsAnyExceptInRange('!', '~')) throw new AtPetException("At-Pet client credential unavailable");
            request.Headers.Authorization = new("Bearer", token);
        }
        if (body != null)
        {
            request.Content = new ByteArrayContent(Encoding.UTF8.GetBytes(JsonText.Write(body)));
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        }
        using var response = await http.SendAsync(request, cancel);
        if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308) throw new AtPetException("fetch failed");
        return new(response.StatusCode, Parse(await response.Content.ReadAsByteArrayAsync(cancel)));
    }

    static JsObject Parse(byte[] content)
    {
        try
        {
            return content.Length > 0 && JsonText.Parse(Encoding.UTF8.GetString(content)) is JsObject body ? body : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    // Windows keeps retrying a refused connection for two seconds. That is fine for a network, but here it means
    // At-Pet is not running, and the Agent is waiting for this process.
    static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancel)
    {
        const int SetInitialRto = unchecked((int)0x98000011); // SIO_TCP_INITIAL_RTO
        byte[] noRetransmissions = [0xFF, 0xFF, 0xFE, 0];     // TCP_INITIAL_RTO_PARAMETERS

        var (host, port) = (context.DnsEndPoint.Host, context.DnsEndPoint.Port);
        IPAddress[] addresses = host == "localhost" ? [IPAddress.Loopback, IPAddress.IPv6Loopback] : [IPAddress.Parse(host)];
        for (int index = 0; ; index++)
        {
            var socket = new Socket(addresses[index].AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                if (OperatingSystem.IsWindows()) socket.IOControl(SetInitialRto, noRetransmissions, null);
                await socket.ConnectAsync(addresses[index], port, cancel);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (SocketException) when (index + 1 < addresses.Length)
            {
                socket.Dispose();
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
    }
}
