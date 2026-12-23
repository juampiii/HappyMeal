using System.Net;
using System.Net.Sockets;

namespace Happymeal.Testing;

/// <summary>
/// A port for a container that a test stops and starts again. A random port changes then, so the port has to be fixed.
/// </summary>
public static class FreePort
{
    public static int Get()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
