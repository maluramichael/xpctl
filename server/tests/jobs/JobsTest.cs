using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using XpServer;

/// <summary>Job folders of the ops start and job (Core/JobStore.cs). Exit 0 = all good.</summary>
static class JobsTest
{
    static int _fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok    " : "FAILED") + "  " + what); if (!ok) _fails++; }

    static int Main()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "jobs-" + Guid.NewGuid().ToString("N"));
        var st = new JobStore(root);
        try
        {
            Check(st.Ids().Count == 0, "no folder yet: no jobs");
            for (int i = 0; i < 11; i++) st.NewId();
            var ids = st.Ids();
            Check(ids[0] == "j1" && ids[10] == "j11" && ids[1] == "j2", "ids sorted by number, not by text");
            Directory.Delete(st.Dir("j3"));
            Check(st.NewId() == "j12", "an id is never reused");
            Check(JobStore.IsId("j7") && !JobStore.IsId("7") && !JobStore.IsId("j7\\..") && !JobStore.IsId("j7\n") && !JobStore.IsId(null), "IsId");

            var s = new JobState { Id = "j1", Name = "n", Exe = @"C:\a b\x.exe", Args = { "-w", "ü \"q\"" }, Pid = 42, Created = 133000000000000000 };
            st.Save(s);
            var b = st.Load("j1");
            Check(b.State == "running" && b.Exit == null && b.Args[1] == "ü \"q\"" && b.Created == s.Created && b.Pid == 42, "state survives a restart");
            s.Ended = s.Created + 1; s.Exit = 3;
            st.Save(s);
            Check(st.Load("j1").State == "exited" && st.Load("j1").Exit == 3, "exit 3 kept");
            Check(new JobState { Ended = 1 }.State == "lost" && new JobState { Ended = 1, Exit = 1, Killed = true }.State == "killed", "lost and killed");
            Check(st.Load("j1").Deadline == 0, "no limit: never ended by the server");
            s.Limit = 90; s.Expired = true;
            st.Save(s);
            Check(st.Load("j1").Deadline == s.Created + 900000000 && st.Load("j1").Expired, "limit survives a restart");

            string lk = Path.Combine(root, "lock"), owner = Path.Combine(lk, "owner.txt");
            var now = DateTime.UtcNow;
            Check(!LockFolder.Sweep(lk, now), "no lock: nothing to do");
            Directory.CreateDirectory(lk);
            Check(!LockFolder.Sweep(lk, now) && Directory.Exists(lk), "lock without owner is young: stays");
            File.WriteAllText(owner, "a 1000000000 30 \r\n");   // the client's clock is years behind
            Check(!LockFolder.Sweep(lk, now.AddMinutes(29)) && File.Exists(owner), "lock stays until its time is up, by the clock of this machine");
            Check(LockFolder.Sweep(lk, now.AddMinutes(31)) && !Directory.Exists(lk), "expired lock is removed");
            Directory.CreateDirectory(lk);
            File.WriteAllText(owner, "");
            Check(!LockFolder.Sweep(lk, now) && LockFolder.Sweep(lk, now.AddMinutes(11)), "lock without owner goes after ten minutes");

            File.WriteAllText(st.File_("j2", "job.json"), "{\"id\": ");
            Check(st.Load("j2") == null && st.Load("j4") == null, "damaged or missing state file: null");

            Check(string.Join(",", JobStore.Surplus(new List<string> { "j1", "j2", "j3", "j4" }, x => x == "j1", 2)) == "j2,j3", "prune oldest, keep running");

            long size;
            string f = st.File_("j1", "stdout.txt");
            Check(JobStore.Tail(f, 5, Encoding.Latin1, out size).Count == 0 && size == 0, "tail: no file");
            File.WriteAllBytes(f, Encoding.UTF8.GetBytes("a\r\nb\n\nüber"));
            Check(string.Join("|", JobStore.Tail(f, 3, Encoding.Latin1, out size)) == "b||über" && size == 11, "tail: last lines, UTF-8, unfinished line");
            File.WriteAllBytes(f, new byte[] { 0xFC, (byte)'x', (byte)'\n' });
            Check(string.Join("|", JobStore.Tail(f, 3, Encoding.Latin1, out size)) == "üx", "tail: falls back to the code page");
            File.WriteAllText(f, new string('x', 300 * 1024) + "\nlast\n");
            Check(string.Join("|", JobStore.Tail(f, 3, Encoding.Latin1, out size)) == "last", "tail: line cut in half is dropped");

            Check(JobStore.CommandLine(@"C:\a b\x.exe", new[] { "-w", "", "a b", @"C:\d\", @"C:\d e\", "q\"r", "b\\\"c" }) ==
                "\"C:\\a b\\x.exe\" -w \"\" \"a b\" C:\\d\\ \"C:\\d e\\\\\" \"q\\\"r\" \"b\\\\\\\"c\"", "quoting");
        }
        finally { Directory.Delete(root, true); }
        Console.WriteLine(_fails == 0 ? "all ok" : _fails + " failed");
        return _fails == 0 ? 0 : 1;
    }
}
