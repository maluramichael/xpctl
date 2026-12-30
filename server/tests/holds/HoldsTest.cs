using System;
using System.IO;
using System.Threading;
using XpServer;

/// <summary>hold and release, also from many threads at once, and the machine taken back. Exit 0 = all good.</summary>
static class HoldsTest
{
    static int _bad;
    static DateTime _now = new DateTime(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);

    static void Is(object want, object got, string what)
    {
        if (Equals(want, got)) return;
        _bad++;
        Console.WriteLine("FAIL " + what + ": " + (got ?? "null") + ", expected " + (want ?? "null"));
    }

    static J Hold(string owner, double minutes = 30, string reason = null) { return Holds.Hold(new Req(J.O("op", "hold", "owner", owner, "minutes", minutes, "reason", reason))); }
    static J Release(string owner, bool force = false) { return Holds.Release(new Req(J.O("op", "release", "owner", owner, "force", force))); }
    static J Refuse(params object[] req) { return Holds.Refuse(new Req(J.O(req))); }
    static object Code(J r) { return (bool)r["ok"] ? "ok" : r["code"]; }
    static string Owner() { var h = Holds.Current(); return h == null ? null : h.Owner ?? "?"; }

    static int Main()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "holds-" + Guid.NewGuid().ToString("N"));
        Holds.Dir = Path.Combine(root, "lock");
        Holds.Now = () => _now;
        string file = Path.Combine(Holds.Dir, "owner.txt");
        Directory.CreateDirectory(root);
        try
        {
            // The same instant: 16 clients leave the barrier together, exactly one gets it. Free, and with an expired hold in the way.
            for (int round = 0; round < 200; round++)
            {
                if (round % 2 == 0) Holds.GiveBack();
                else _now = _now.AddMinutes(31);
                int won = 0, busy = 0;
                string winner = null;
                var start = new Barrier(16);
                var threads = new Thread[16];
                for (int i = 0; i < threads.Length; i++)
                {
                    string name = "client-" + i;
                    threads[i] = new Thread(() =>
                    {
                        start.SignalAndWait();
                        var c = Code(Hold(name));
                        if ((string)c == "ok") { Interlocked.Increment(ref won); winner = name; }
                        else if ((string)c == "busy") Interlocked.Increment(ref busy);
                    });
                    threads[i].Start();
                }
                foreach (var t in threads) t.Join();
                Is(1, won, "winners in round " + round);
                Is(15, busy, "busy in round " + round);
                Is(winner, Owner(), "holder in round " + round);
            }
            Holds.GiveBack();

            Is("ok", Code(Hold("a", 30, "tests\r\n the  patch")), "free");
            Is("a 1", File.ReadAllText(file).Substring(0, 3), "older clients read the owner");
            Is("tests the patch", Holds.Current().Reason, "reason on one line");
            Is("belegt von a, noch 30 min", Holds.Current().Text(_now), "text");
            Is("busy", Code(Hold("b")), "held by another");
            _now = _now.AddMinutes(20);
            Is("belegt von a, noch 10 min", Holds.Current().Text(_now), "text later");
            Is("ok", Code(Hold("a")), "own hold is renewed");
            Is(30, Holds.Current().MinutesLeft(_now), "renewed time");
            Is("busy", Code(Release("b")), "release by another");
            Is("ok", Code(Release("b", true)), "release by force");
            Is(null, Owner(), "free again");
            Is("ok", Code(Release("a")), "release while free");
            Is(null, Holds.Hold(new Req(J.O("op", "hold")))["held"], "status while free");
            foreach (var bad in new[] { "", "a b", "x\n", "am-xp", new string('a', 65) }) Is("bad_request", Code(Hold(bad)), "owner '" + bad + "'");
            foreach (var bad in new[] { 0, -1, double.NaN, double.PositiveInfinity }) Is("bad_request", Code(Hold("a", bad)), "minutes " + bad);

            // An older client: mkdir, then echo.
            Directory.CreateDirectory(Holds.Dir);
            Directory.SetLastWriteTimeUtc(Holds.Dir, _now);
            Is("busy", Code(Hold("b")), "folder without owner");
            File.WriteAllText(file, "old 99 30 \r\n");
            File.SetLastWriteTimeUtc(file, _now);
            Is("old", Owner(), "taken by an older client");
            Is("busy", Code(Hold("b")), "held by an older client");
            _now = _now.AddMinutes(30);
            Is("ok", Code(Hold("b")), "expired");

            Is(false, Holds.Sweep(), "a valid hold is not swept");
            _now = _now.AddMinutes(31);
            Is(true, Holds.Sweep(), "an expired one is");
            Is("ok", Code(Hold("b")), "free after the sweep");

            // Taken back at the machine.
            Is(null, Refuse("op", "click"), "a normal hold refuses no input");
            Holds.TakeBack(60);
            foreach (var op in new[] { "click", "key", "type", "mount", "start" }) Is("busy", Code(Refuse("op", op)), op);
            Is("busy", Code(Refuse("op", "run", "cmd", "x", "detach", true)), "run --detach");
            Is(null, Refuse("op", "run", "cmd", "dir"), "run");
            Is(null, Refuse("op", "shot"), "shot");
            Is("busy", Code(Hold("b")), "hold while taken back");
            Is("busy", Code(Release("b", true)), "force does not end it");
            Directory.Delete(Holds.Dir, true);
            Is("busy", Code(Refuse("op", "click")), "folder deleted by a client");
            _now = _now.AddMinutes(60);
            Is(null, Refuse("op", "click"), "time is up");
            Holds.TakeBack(60);
            Holds.GiveBack();
            Is(null, Refuse("op", "click"), "given back");
            Is("ok", Code(Hold("b")), "hold afterwards");
            File.WriteAllText(file, "am-XP 99 60\r\n");
            File.SetLastWriteTimeUtc(file, _now);
            Is("busy", Code(Refuse("op", "click")), "survives a restart of the server");
        }
        finally { Directory.Delete(root, true); }
        Console.WriteLine(_bad == 0 ? "ok" : _bad + " failed");
        return _bad == 0 ? 0 : 1;
    }
}
