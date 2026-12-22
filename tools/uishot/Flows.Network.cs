// The published payload list, for the flows an update needs: only a list read off the network says a game is
// out of date. Until it is up the port refuses, the way a machine with no network does.

using System.Net;
using System.Net.Sockets;
using System.Text;
using AmdNr.Core;

internal static class ListServer
{
    private static readonly int Port = FreePort();
    private static TcpListener? _up;

    public static string Address => $"http://127.0.0.1:{Port}/payload.json";

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    public static void Up()
    {
        var listener = _up = new TcpListener(IPAddress.Loopback, Port);
        listener.Start();
        _ = Task.Run(async () =>
        {
            while (true)
                try
                {
                    using var client = await listener.AcceptTcpClientAsync();
                    var stream = client.GetStream();
                    await stream.ReadAtLeastAsync(new byte[8192], 1);
                    var list = File.ReadAllBytes(Path.Combine(AppPaths.Root, "payload.json"));
                    await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {list.Length}\r\nConnection: close\r\n\r\n"));
                    await stream.WriteAsync(list);
                }
                catch (IOException) { /* the app went away */ }
                catch (Exception e) when (e is SocketException or ObjectDisposedException) { return; }
        });
    }

    public static void Down() => _up?.Stop();
}
