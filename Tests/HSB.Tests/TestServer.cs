using System.Net;
using System.Net.Sockets;
using System.Text;
using HSB;

namespace HSB.Tests;

/// <summary>Starts a real HSB server on a free local port, in-process, for black-box tests.</summary>
internal sealed class TestServer
{
    public int Port { get; }

    private TestServer(int port) => Port = port;

    public static TestServer Start(Action<Configuration> configure)
    {
        var port = GetFreePort();
        var config = new Configuration { Port = (ushort)port };
        configure(config);

        var server = new Server(config);
        // Server.Start() blocks on the accept loop; there is no Stop() yet, so the thread
        // is a background thread and dies with the test process.
        var thread = new Thread(() => server.Start()) { IsBackground = true, Name = $"hsb-test-{port}" };
        thread.Start();

        WaitUntilListening(port);
        return new TestServer(port);
    }

    /// <summary>Sends raw bytes and returns the whole response text (the server closes after one response).</summary>
    public async Task<string> SendRawAsync(string request, int timeoutMs = 5000)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, Port);
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(request));
        return await ReadToEndAsync(stream, timeoutMs);
    }

    public static async Task<string> ReadToEndAsync(NetworkStream stream, int timeoutMs)
    {
        using var cts = new CancellationTokenSource(timeoutMs);
        var buffer = new byte[16 * 1024];
        var sb = new StringBuilder();
        try
        {
            while (true)
            {
                var read = await stream.ReadAsync(buffer, cts.Token);
                if (read <= 0) break;
                sb.Append(Encoding.UTF8.GetString(buffer, 0, read));
            }
        }
        catch (OperationCanceledException)
        {
            sb.Append("[[client-timeout]]");
        }
        catch (IOException)
        {
            // connection reset by the server: whatever was read so far is the answer
        }

        return sb.ToString();
    }

    public static int StatusOf(string response)
    {
        if (!response.StartsWith("HTTP/", StringComparison.Ordinal)) return 0;
        var parts = response.Split(' ', 3);
        return parts.Length > 1 && int.TryParse(parts[1], out var code) ? code : 0;
    }

    private static int GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static void WaitUntilListening(int port)
    {
        for (var i = 0; i < 100; i++)
        {
            try
            {
                using var probe = new TcpClient();
                probe.Connect(IPAddress.Loopback, port);
                return;
            }
            catch (SocketException)
            {
                Thread.Sleep(50);
            }
        }

        throw new InvalidOperationException($"Test server did not start on port {port}");
    }
}
