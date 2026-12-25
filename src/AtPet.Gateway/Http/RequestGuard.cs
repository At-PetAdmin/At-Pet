using Microsoft.AspNetCore.Http;

namespace AtPet.Gateway.Http;

internal static class RequestGuard
{
    /// <summary>
    /// Keeps web pages out: browsers announce themselves with an Origin, and a page that rebinds its own domain
    /// to 127.0.0.1 still sends that domain as Host. Repeated headers could be read differently by each side.
    /// </summary>
    public static bool IsTrusted(HttpContext context)
    {
        var headers = context.Request.Headers;
        return !headers.ContainsKey("Origin") && headers.Authorization.Count <= 1 && headers.ContentType.Count <= 1
            && IsLoopback(headers.Host.ToString(), context.Connection.LocalPort);
    }

    public static bool HasJsonContentType(HttpRequest request) => string.IsNullOrEmpty(request.ContentType)
        || request.ContentType.AsSpan(0, request.ContentType.AsSpan().IndexOf(';') is >= 0 and int end ? end : request.ContentType.Length)
            .Trim().Equals("application/json", StringComparison.OrdinalIgnoreCase);

    /// <summary>The value is later used as a folder name.</summary>
    public static bool IsPlainName(string name) => name.Length <= 255 && !name.EndsWith('.') && !name.EndsWith(' ')
        && !name.Any(char.IsControl) && name.IndexOfAny(['/', '\\', ':', .. Path.GetInvalidFileNameChars()]) < 0;

    static bool IsLoopback(string host, int port)
    {
        ReadOnlySpan<string> names = ["localhost", "127.0.0.1", "[::1]"];
        foreach (string name in names)
        {
            if (host.Equals(name, StringComparison.OrdinalIgnoreCase)
                || host.Equals($"{name}:{port}", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
