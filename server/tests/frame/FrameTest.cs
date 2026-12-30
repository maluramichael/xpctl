using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using XpServer;

/// <summary>Frames over a loopback connection: length and data in one write, no Nagle, every size arrives. Exit 0 = all good.</summary>
static class FrameTest
{
    static int _bad;

    static void Is(bool ok, string what)
    {
        if (ok) return;
        _bad++;
        Console.WriteLine("FAIL " + what);
    }

    static int Main()
    {
        var listen = new TcpListener(IPAddress.Loopback, 0);
        listen.Start();
        var client = new TcpClient();
        client.Connect((IPEndPoint)listen.LocalEndpoint);
        var a = new Conn(listen.AcceptSocket(), "a");
        var b = new Conn(client.Client, "b");
        client.Client.ReceiveTimeout = 10000;

        Is(a.Sock.NoDelay, "NoDelay");

        a.SendFrame(new byte[] { 9, 1, 2, 3, 9 }, 1, 3);
        Thread.Sleep(100);
        var raw = new byte[64];
        int n = client.Client.Receive(raw);
        Is(n == 7 && raw[3] == 3 && raw[4] == 1 && raw[6] == 3, "length and data in one piece, got " + n + " bytes");

        // big, then small, then empty: the buffer is reused and must not show old bytes
        foreach (int size in new[] { Conn.Chunk, 5, 0, 3 * 1024 * 1024 + 1, 1 })
        {
            var data = new byte[size];
            new Random(size).NextBytes(data);
            var t = new Thread(() => a.SendFrame(data));
            t.Start();
            var got = b.RecvFrame();
            t.Join();
            Is(Convert.ToBase64String(got) == Convert.ToBase64String(data), "frame of " + size + " bytes");
        }

        a.Sock.Close(); client.Close(); listen.Stop();
        Console.WriteLine(_bad == 0 ? "ok" : _bad + " failed");
        return _bad == 0 ? 0 : 1;
    }
}
