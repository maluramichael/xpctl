"""trial: one command from the build to the evidence folder, against a small XP machine that starts, runs and ends a program.
Run: uv run --no-project client/tests/test_trial.py"""
import json
import sys
import tempfile
import time
import unittest
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parent))
from fakeserver import Drop, FakeServer  # noqa: E402

DIR = r"C:\Games\re-x-trial"
EXE = DIR + r"\x.exe"
LOCK = r"C:\xpctl\lock\owner.txt"
HEAD = {"ok": True, "ready": True, "width": 2, "height": 1, "stride": 8, "rect": [0, 0, 2, 1], "scale": 1.0, "source": "hook"}
CRASH = {"exe": EXE, "pid": 77, "time": "2026-12-30 20:00:00", "code": "0xC0000005", "name": "STATUS_ACCESS_VIOLATION",
         "address": "0x00401004", "module": "x.exe", "module_path": EXE, "offset": "0x00001004", "function": "null",
         "fault": "mov [eax],eax", "stack": ["x!null <b>"]}


class Xp(FakeServer):
    """behave: "good" closes when asked, "deaf" does not, "crash" dies at once, "early" ends by itself with 0."""

    def __init__(self, behave="good", owner=None, writes=None, game=None, met=True, drop=None, version=37, **kw):
        super().__init__(**kw)
        self.behave, self.owner, self.game, self.met, self.drop, self.version = behave, owner, game, met, drop, version
        self.writes = {DIR + r"\x.log": b"hello <log>\n"} if writes is None else writes
        self.job, self.start_req, self.front, self.can_focus = None, None, 0, True
        self.cases = [({"op": "shot"}, HEAD), *self.cases]

    def _replay(self, req):
        op = req["op"]
        if op == self.drop:
            self.drop = None
            raise Drop
        return getattr(self, "op_" + op, super()._replay)(req)

    def op_ping(self, req):
        return {"ok": True, "version": self.version}

    def op_run(self, req):
        cmd, code, out = req["cmd"], 0, ""
        if cmd.startswith("mkdir"):
            code = int(self.owner is not None)
            self.owner = self.owner or ""
        elif cmd.startswith("type"):
            code, out = int(not self.owner), self.owner or ""
        elif cmd.startswith("echo"):
            self.owner = cmd.split(" ", 1)[1].split(" >")[0]
        elif "rmdir" in cmd:
            self.owner = None
        return {"ok": True, "exit": code, "stdout": out, "stderr": "", "timed_out": False}

    def end(self, code, state="exited"):
        self.job.update(state=state, exit=code, procs=[])

    def op_start(self, req):
        self.start_req = req
        self.job = {"id": "j1", "state": "running", "exit": None, "pid": 77, "exe": req["exe"], "args": req["args"], "cwd": DIR,
                    "started": "2026-12-30 20:00:00", "seconds": 1.5, "procs": [{"pid": 77, "name": "x.exe"}]}
        self.files.update(self.writes)
        if self.behave == "crash":
            self.end(-1073741819)
        if self.behave == "early":
            self.end(0)
        return {"ok": True, "id": "j1", "pid": 77, "exe": req["exe"], "dir": "C:\\xpctl\\jobs\\j1"}

    def op_job(self, req):
        if "id" not in req:
            return {"ok": True, "jobs": [self.job] if self.job else []}
        if req.get("kill") and self.job["state"] == "running":
            self.end(1, "killed")
        out = {n: {"path": "", "size": 0, "lines": []} for n in ("stdout", "stderr")}
        return {"ok": True, **self.job, **out}

    def op_wait(self, req):
        gone = self.job["state"] != "running"
        if set(req) & {"window", "log"} and self.met:
            return {"ok": True, "met": True, "condition": "window", "seen": {"text": "X"}, "waited": 0.1}
        if gone:
            return {"ok": True, "met": True, "condition": "exit", "seen": {}, "waited": 0}
        time.sleep(min(req["timeout"], 0.05))
        return {"ok": True, "met": False, "last": {"window": "offen: nothing", "exit": "läuft"}, "waited": req["timeout"]}

    def op_ui(self, req):
        full = {"hwnd": 5, "pid": 9, "exe": "other.exe", "text": "Game", "class": "G", "rect": [0, 0, 800, 600], "minimized": False, "owner": 0}
        mine = {**full, "hwnd": 6, "pid": 77, "exe": "x.exe"}
        run = self.job and self.job["state"] == "running"
        return {"ok": True, "screen": [800, 600], "foreground": 5 if self.game else self.front, "target": 0, "controls": [],
                "windows": [full] * bool(self.game) + [mine] * bool(run)}

    def op_close(self, req):
        if req["hwnd"] == 6 and self.behave == "good":
            self.end(0)
        return {"ok": True}

    def op_focus(self, req):
        self.front = req["hwnd"] if self.can_focus else 0
        return {"ok": True, "foreground": self.can_focus}

    def op_fps(self, req):
        run = self.job and self.job["state"] == "running"
        return {"ok": True, "enabled": True, "hooked": True, "game": "x.exe" if run else "old.exe", "pid": 77 if run else 55, "fps": 60, "age_ms": 100}

    def op_crash(self, req):
        old = {**CRASH, "pid": 12}
        return {"ok": True, "since": "", "crashes": [old, CRASH] if self.behave == "crash" else [old], "events": [], "jobs": [self.job],
                "imports": None, "notes": [], "dump": {"path": r"C:\xpctl\dumps\user.dmp", "pid": 77 if self.behave == "crash" else 12}}

    def _rm(self, sock, req):
        if req.get("recurse"):
            for p in [p for p in self.files if p.startswith(req["paths"][0] + "\\")]:
                del self.files[p]
            return {"ok": True, "removed": req["paths"], "error": None}
        return super()._rm(sock, req)


class TrialTest(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.tmp = Path(tmp.name)
        (self.tmp / "bin").mkdir()
        (self.tmp / "bin" / "x.exe").write_bytes(b"MZ")

    def trial(self, srv, *flags, **spec):
        """(exit code, result, folder, stderr). The machine must be clean afterwards, unless the test looks itself."""
        spec = {"build": "bin", "remote": DIR, "exe": "x.exe", "seconds": 0, "close_timeout": 0.1, "timeout": 0.1, **spec}
        (self.tmp / "trial.json").write_text(json.dumps(spec), encoding="utf-8")
        with srv:
            rc, out, err = srv.cli("trial", str(self.tmp / "trial.json"), "--out", str(self.tmp / "out"), "--json", *flags)
        folders = sorted((self.tmp / "out").glob("*"))
        folder = folders[-1] if folders else None
        result = json.loads((folder / "result.json").read_text(encoding="utf-8")) if folder else None
        return rc, result, folder, err

    def assert_clean(self, srv, owner=None):
        self.assertEqual(owner, srv.owner)
        self.assertEqual([], [p for p in srv.files if p.startswith(DIR)])
        self.assertTrue(srv.job is None or srv.job["state"] != "running")

    def test_good_run(self):
        srv = Xp()
        rc, r, folder, err = self.trial(srv, wait={"window": "X"}, args=["-log", r"{dir}\x.log"], shots=[0, {"at": 0.1, "name": "menu"}])
        self.assertEqual((0, "passed", [], 0), (rc, r["verdict"], r["reasons"], r["exit"]), err)
        self.assertEqual(["at-0s.png", "menu.png"], [p["file"] for p in r["pictures"]])
        self.assertTrue((folder / "menu.png").read_bytes().startswith(b"\x89PNG"))
        self.assertEqual(b"hello <log>\n", (folder / "files" / "x.log").read_bytes())
        self.assertEqual((60, 60.0), (r["fps"]["min"], r["fps"]["avg"]))
        self.assertEqual(["-log", DIR + r"\x.log"], srv.start_req["args"])
        self.assertGreater(srv.start_req["limit"], 0)
        html = (folder / "index.html").read_text(encoding="utf-8")
        for text in ("passed", 'src="menu.png"', "hello &lt;log&gt;", "<svg"):
            self.assertIn(text, html)
        self.assert_clean(srv)

    def test_program_is_brought_to_the_front_for_a_picture(self):
        srv = Xp()
        r = self.trial(srv, shots=[0])[1]
        self.assertEqual((6, True, []), (srv.front, r["pictures"][0]["in_front"], r["notes"]))
        srv = Xp()
        srv.can_focus = False
        r = self.trial(srv, shots=[0])[1]
        self.assertFalse(r["pictures"][0]["in_front"])
        self.assertIn("not in front", r["notes"][0])

    def test_the_limit_of_the_program_is_below_the_lock(self):
        srv = Xp()
        locks = []
        run = srv.op_run
        srv.op_run = lambda req: (locks.append(req["cmd"]) if "echo" in req["cmd"] else None, run(req))[1]
        self.trial(srv, seconds=0, timeout=300, wait={"window": "X"}, minutes=0)
        self.assertGreaterEqual(float(locks[-1].split()[3]) * 60, srv.start_req["limit"])

    def test_crash(self):
        srv = Xp("crash", files={r"C:\xpctl\dumps\user.dmp": b"MDMP"})
        rc, r, folder, _ = self.trial(srv)
        self.assertEqual((1, "crashed", "0xC0000005"), (rc, r["verdict"], r["exit_hex"]))
        self.assertEqual([("x.exe", "0x00001004")], [(c["module"], c["offset"]) for c in r["crash"]["crashes"]])
        self.assertEqual(b"MDMP", (folder / r["dump"]).read_bytes())
        self.assertIn("x!null &lt;b&gt;", (folder / "index.html").read_text(encoding="utf-8"))
        self.assert_clean(srv)

    def test_hung_program_is_killed(self):
        srv = Xp("deaf")
        rc, r, *_ = self.trial(srv)
        self.assertEqual((1, "hung", "killed"), (rc, r["verdict"], r["end"]))
        self.assertIsNone(r["dump"])            # the dump there is of another program
        self.assert_clean(srv)
        self.assertEqual("passed", self.trial(Xp("deaf"), end="kill")[1]["verdict"])

    def test_early_end_and_missed_wait_fail(self):
        self.assertEqual("failed", self.trial(Xp("early"), seconds=5)[1]["verdict"])
        self.assertEqual("passed", self.trial(Xp("early"), seconds=5, end="exit")[1]["verdict"])
        rc, r, *_ = self.trial(Xp(met=False), wait={"window": "X"})
        self.assertEqual((1, "failed", ["timeout.png"]), (rc, r["verdict"], [p["file"] for p in r["pictures"]]))

    def test_refuses_when_locked_or_played(self):
        other = f"other {time.time():.0f} 30"
        for srv, owner in ((Xp(owner=other), other), (Xp(game=True), None)):
            rc, r, _, err = self.trial(srv)
            self.assertEqual((5, None), (rc, r), err)
            self.assertIsNone(srv.start_req)
            self.assert_clean(srv, owner)

    def test_lock_of_the_caller_stays(self):
        srv = Xp(owner=f"me {time.time():.0f} 90")
        self.assertEqual(0, self.trial(srv, owner="me")[0])
        self.assertGreater(float(srv.owner.split()[2]), 85)

    def test_foreign_folder_is_not_touched(self):
        srv = Xp(files={DIR + r"\original.dat": b"1"})
        rc, *_, err = self.trial(srv)
        self.assertEqual(2, rc, err)
        self.assertEqual({DIR + r"\original.dat": b"1"}, srv.files)
        self.assertIsNone(srv.owner)

    def test_lost_connection_is_cleaned_over_a_new_one(self):
        for op in ("fps", "start", "wait", "job", "shot"):
            srv = Xp()
            if op == "start":                       # it runs, but the answer never comes
                real = srv.op_start
                srv.op_start = lambda req: (real(req), (_ for _ in ()).throw(Drop()))[1]
            elif op == "shot":
                srv.faults["shot"] = "close"
            else:
                srv.drop = op
            rc, r, _, err = self.trial(srv, shots=[0])
            self.assertEqual(3, rc, (op, err))
            self.assertTrue(r is None or r["verdict"] == "error")
            self.assert_clean(srv)

    def test_file_beside_the_original(self):
        shot, old = r"C:\Games\X\shot.bmp", r"C:\Games\X\old.log"
        srv = Xp(files={r"C:\Games\X\x.dat": b"1", old: b"old"}, writes={shot: b"BM"})
        rc, r, folder, _ = self.trial(srv, fetch=[shot, old])
        self.assertEqual("failed", r["verdict"])            # old.log was not written by this run
        self.assertEqual([shot], [f["from"] for f in r["files"]])
        self.assertEqual({r"C:\Games\X\x.dat": b"1", old: b"old"}, srv.files)

    def test_a_folder_that_cannot_be_deleted_stays_ours(self):
        srv = Xp()
        rm = srv._rm
        srv._rm = lambda sock, req: {**rm(sock, req), "ok": False, "removed": [], "error": "Access is denied"} if req.get("recurse") else rm(sock, req)
        rc, r, *_ = self.trial(srv)
        self.assertEqual((1, [DIR + r"\.xpctl-trial"]), (rc, list(srv.files)))
        self.assertIn("denied", r["left_behind"][0])

    def test_keep_leaves_the_folder(self):
        srv = Xp()
        self.assertEqual(0, self.trial(srv, "--keep")[0])
        self.assertIn(EXE, srv.files)

    def test_old_server_and_wrong_settings(self):
        self.assertEqual(1, self.trial(Xp(version=36))[0])
        for wrong in ({"exe": "y.exe"}, {"remote": "C:\\"}, {"colour": 1}, {"seconds": "5"}, {"end": "now"}, {"shots": ["a"]},
                      {"wait": {"log": "x"}}, {"exe": "..\\x.exe"}):
            srv = Xp()
            self.assertEqual(2, self.trial(srv, **wrong)[0], wrong)
            self.assertEqual([], [q["op"] for q in srv.requests if q["op"] != "bye"])

    def test_flags_without_a_file(self):
        srv = Xp()
        with srv:
            rc, out, err = srv.cli("trial", "--build", str(self.tmp / "bin"), "--remote", DIR, "--exe", "x.exe", "--seconds", "0",
                                   "--arg=-level", "--arg", "13", "--out", str(self.tmp / "out"))
        self.assertEqual((0, ["-level", "13"]), (rc, srv.start_req["args"]), err)
        self.assertTrue(out.startswith("passed"))


if __name__ == "__main__":
    unittest.main()
