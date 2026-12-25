using System.Net;
using System.Net.Sockets;

namespace AtPet.Companion.Tests;

/// <summary>
/// Loopback ports below the range Windows picks from by itself. From that range, another program could take a port
/// between finding and using it.
/// </summary>
static class Ports
{
    public static TcpListener Occupy(out int port)
    {
        while (true)
        {
            port = Random.Shared.Next(20_000, 45_000);
            try { return Occupy(port); }
            catch (SocketException) { }
        }
    }

    public static TcpListener Occupy(int port)
    {
        var listener = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true };
        listener.Start();
        return listener;
    }

    public static int Free()
    {
        using (Occupy(out int port)) return port;
    }
}
