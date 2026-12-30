using System;
using System.Net.Sockets;
using System.Text;

namespace XpServer
{
    /// <summary>Eine Client-Verbindung: Frames mit 4-Byte-Länge (Big Endian) + JSON.</summary>
    public class Conn
    {
        public const int MaxFrame = 16 * 1024 * 1024;
        public const int Chunk = 256 * 1024;
        public readonly Socket Sock;
        public readonly string Ip;

        byte[] _out = new byte[0];      // reused, one thread serves a connection

        public Conn(Socket s, string ip)
        {
            Sock = s; Ip = ip;
            s.NoDelay = true;           // the short last packet of an answer does not wait for an ACK either
        }

        public byte[] RecvExact(int n)
        {
            var buf = new byte[n];
            int got = 0;
            while (got < n)
            {
                int r = Sock.Receive(buf, got, Math.Min(n - got, 1024 * 1024), SocketFlags.None);
                if (r <= 0) throw new EndOfConnection();
                got += r;
            }
            return buf;
        }

        public void SendFrame(byte[] data) { SendFrame(data, 0, data.Length); }

        public void SendFrame(byte[] data, int off, int len)
        {
            // One write per frame: length and data apart are two packets, and the second one waits for the ACK of the first.
            if (_out.Length < len + 4) _out = new byte[len + 4];
            _out[0] = (byte)(len >> 24); _out[1] = (byte)(len >> 16); _out[2] = (byte)(len >> 8); _out[3] = (byte)len;
            Buffer.BlockCopy(data, off, _out, 4, len);
            int sent = 0;
            while (sent < len + 4) sent += Sock.Send(_out, sent, len + 4 - sent, SocketFlags.None);
        }

        public byte[] RecvFrame()
        {
            var h = RecvExact(4);
            int n = (h[0] << 24) | (h[1] << 16) | (h[2] << 8) | h[3];
            if (n < 0 || n > MaxFrame) throw new OpError("Frame zu groß: " + n);
            return RecvExact(n);
        }

        public void SendJson(object o) { SendFrame(Encoding.UTF8.GetBytes(Json.Dump(o))); }

        public J RecvJson()
        {
            var o = Json.Parse(Encoding.UTF8.GetString(RecvFrame())) as J;
            if (o == null) throw new OpError("JSON-Objekt erwartet");
            return o;
        }
    }

    public class EndOfConnection : Exception { public EndOfConnection() : base("Verbindung geschlossen") { } }
}
