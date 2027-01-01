using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

// 会出毛病的内容服务器 / A content server of the tests' own, on this machine, that misbehaves on request: cuts a
// file short, sends a damaged one, or ignores the range it was asked for. Real HTTP, so the client is run
// as it is on a phone.
public sealed class FakeContentServer : IDisposable
{
    private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
    private readonly object gate = new object();
    private readonly List<string> requests = new List<string>();
    private bool closed;

    /// <summary>What is served, by path.</summary>
    public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();

    public int CurrentStatus = 204;
    public string CurrentBody = "";

    /// <summary>Paths whose next answer stops after this many bytes, the connection dropped.</summary>
    public readonly Dictionary<string, int> CutOnce = new Dictionary<string, int>();

    /// <summary>Paths whose next answers have a byte wrong, and how many of them.</summary>
    public readonly Dictionary<string, int> Damage = new Dictionary<string, int>();

    public bool IgnoresRanges;

    public string Url { get; }

    public FakeContentServer()
    {
        listener.Start();
        Url = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
        Task.Run(AcceptAsync);
    }

    /// <summary>Every request so far: "GET /path" and the range asked for, if any.</summary>
    public string[] Requests
    {
        get { lock (gate) return requests.ToArray(); }
    }

    public void Dispose()
    {
        closed = true;
        listener.Stop();
    }

    private async Task AcceptAsync()
    {
        while (!closed)
        {
            try
            {
                TcpClient client = await listener.AcceptTcpClientAsync();
                _ = Task.Run(() => Answer(client));
            }
            catch (Exception)
            {
                return;
            }
        }
    }

    private void Answer(TcpClient client)
    {
        try
        {
            using (client)
            using (NetworkStream stream = client.GetStream())
            {
                var reader = new StreamReader(stream, Encoding.ASCII);
                string[] line = (reader.ReadLine() ?? "").Split(' ');
                if (line.Length < 2) return;

                string range = null;
                for (string header = reader.ReadLine(); !string.IsNullOrEmpty(header); header = reader.ReadLine())
                {
                    if (header.StartsWith("Range:", StringComparison.OrdinalIgnoreCase)) range = header.Substring(6).Trim();
                }

                string path = line[1].Split('?')[0];
                lock (gate) requests.Add(line[0] + " " + path + (range != null ? " " + range : ""));

                if (path == "/v1/content/current") Send(stream, CurrentStatus, Encoding.UTF8.GetBytes(CurrentBody), null);
                else SendFile(stream, path, range);
            }
        }
        catch (Exception e) when (e is IOException || e is SocketException || e is ObjectDisposedException)
        {
            // The client let go; its side of it is what the test looks at.
        }
    }

    private void SendFile(NetworkStream stream, string path, string range)
    {
        byte[] body;
        int cut = -1;

        lock (gate)
        {
            if (!Files.TryGetValue(path, out body))
            {
                Send(stream, 404, Encoding.UTF8.GetBytes("<html>not here</html>"), null);
                return;
            }

            if (Damage.TryGetValue(path, out int times) && times > 0)
            {
                Damage[path] = times - 1;
                body = (byte[])body.Clone();
                body[body.Length - 1] ^= 1;
            }

            if (CutOnce.TryGetValue(path, out cut)) CutOnce.Remove(path);
            else cut = -1;
        }

        int from = range != null && !IgnoresRanges ? int.Parse(range.Substring("bytes=".Length).TrimEnd('-')) : 0;
        string contentRange = from > 0 ? $"Content-Range: bytes {from}-{body.Length - 1}/{body.Length}\r\n" : null;
        Send(stream, from > 0 ? 206 : 200, body.Skip(from).ToArray(), contentRange, cut);
    }

    private static void Send(NetworkStream stream, int status, byte[] body, string extra, int cut = -1)
    {
        // The length promised is the whole; a cut answer simply stops before it.
        string length = status == 204 || status == 304 ? "" : $"Content-Length: {body.Length}\r\n";
        byte[] head = Encoding.ASCII.GetBytes($"HTTP/1.1 {status} Status\r\n{length}{extra}Connection: close\r\n\r\n");

        stream.Write(head, 0, head.Length);
        if (status != 204 && status != 304) stream.Write(body, 0, cut >= 0 ? Math.Min(cut, body.Length) : body.Length);
        stream.Flush();
    }
}
