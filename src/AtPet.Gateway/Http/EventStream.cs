using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace AtPet.Gateway.Http;

/// <summary>
/// Server-sent events with the complete state. Changes that happen while a message is on its way are combined
/// into the next one, so a slow reader costs no memory.
/// </summary>
internal sealed class EventStream(GatewayState state, TimeProvider time, CancellationToken stopping)
{
    const int Capacity = 8;
    static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(10);
    int open;

    /// <returns>Null once the stream has ended.</returns>
    public async Task<ApiResponse?> ServeAsync(HttpContext context)
    {
        if (Interlocked.Increment(ref open) > Capacity)
        {
            Interlocked.Decrement(ref open);
            return ApiResponse.Error(429, "too many event streams");
        }
        try
        {
            context.Response.ContentType = "text/event-stream";
            context.Response.Headers.CacheControl = "no-cache";
            using var ended = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, stopping);
            while (true)
            {
                var (body, outdated) = state.ReadForAdministrator();
                byte[] message = [.. "data: "u8, .. JsonSerializer.SerializeToUtf8Bytes(body, WireJson.Readable.StateBody), .. "\n\n"u8];
                if (message.Length > BodyReader.MaxBytes) throw new IOException("The state is too large for a stream.");
                await WriteAsync(context.Response, message, ended.Token).ConfigureAwait(false);
                await outdated.WaitAsync(ended.Token).ConfigureAwait(false);
            }
        }
        // A regular end of the response lets readers tell a stopped gateway from a broken one.
        catch (OperationCanceledException) when (stopping.IsCancellationRequested && !context.RequestAborted.IsCancellationRequested)
        {
            return null;
        }
        finally { Interlocked.Decrement(ref open); }
    }

    async Task WriteAsync(HttpResponse response, byte[] message, CancellationToken ended)
    {
        using var slow = new CancellationTokenSource(WriteTimeout, time);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ended, slow.Token);
        await response.Body.WriteAsync(message, cancel.Token).ConfigureAwait(false);
        await response.Body.FlushAsync(cancel.Token).ConfigureAwait(false);
    }
}
