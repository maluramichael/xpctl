"""compare: the original and the rebuild one after the other, against the small XP machine of test_trial.py.
Run: uv run --no-project client/tests/test_compare.py"""
import json
import sys
import tempfile
import time
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from fakeserver import Drop  # noqa: E402
from test_trial import HEAD, Xp  # noqa: E402
import compare  # noqa: E402  (fakeserver put client/ into the path)
import xpctl  # noqa: E402

DIR, HOME, SAVES = r"C:\Games\X-trial", r"C:\Games\X", r"C:\Saves\X"
ORIGINAL = {HOME + r"\x.exe": b"MZ old", HOME + r"\Data\a.dat": b"a", HOME + r"\x.ini": b"size=1\n", SAVES + r"\1.sav": b"level 1"}


class Pc(Xp):
    """The machine of test_trial.py plus copy, mkdir, rm of files and the list of save folders. writes: per run, then per path."""

    def __init__(self, original=None, rebuild=None, **kw):
        super().__init__(files=dict(ORIGINAL), writes={}, **kw)
        self.by_run = {True: original or {}, False: rebuild or {}}
        self.times, self.started, self.empty = {}, [], {HOME + r"\Save"}
        self.games = [{"game": "x", "title": "X", "install_dir": HOME + "\\", "save_dir": SAVES}]

    def op_start(self, req):
        old = req["exe"].startswith(DIR + "-original")
        self.started.append(req["exe"])
        self.writes = {p.replace("{dir}", req["exe"].rpartition("\\")[0]): d for p, d in self.by_run[old].items()}
        for p in [p for p, d in self.writes.items() if d is None]:      # deletes the file
            del self.writes[p], self.files[p]
        for p in self.writes:
            self.times[p] = "2026-12-30 21:00:00"
        return super().op_start(req)

    def op_savebackup(self, req):
        return {"ok": True, "games": self.games} if set(req["games"]) <= {"x"} else {"ok": False, "error": f"unbekanntes Spiel: {req['games']}"}

    def op_mount(self, req):
        self.disc = req["image"]
        return {"ok": True, "drive": "G:", "before": None, "label": "X"}

    def op_copy(self, req):
        src, dst = req["src"], req["dst"]
        for p, d in list(self.files.items()):
            if p == src or p.startswith(src + "\\"):
                self.files[dst + p[len(src):]] = d
                self.times[dst + p[len(src):]] = self.times.get(p, "2026-12-30 20:00:00")
        return {"ok": True}

    def op_run(self, req):
        if req["cmd"].startswith('mkdir "'):
            self.empty.add(req["cmd"][7:-1])
            return {"ok": True, "exit": 0, "stdout": "", "stderr": "", "timed_out": False}
        return super().op_run(req)

    def _manifest(self, sock, req):
        root = req["path"] + "\\"
        r = super()._manifest(sock, req)
        empty = [d[len(root):] for d in self.empty if d.startswith(root)]
        if not r["ok"] or not r["exists"]:
            return {"ok": True, "exists": bool(empty), "files": [], "dirs": empty, "links": [], "errors": []}
        for f in r["files"]:
            f["mtime"] = self.times.get(root + f["name"], f["mtime"])
        return {**r, "dirs": sorted({*r["dirs"], *empty})}

    def _rm(self, sock, req):
        if req.get("recurse"):
            self.empty = {d for d in self.empty if not any((d + "\\").startswith(p + "\\") for p in req["paths"])}
        return super()._rm(sock, req)


class CompareTest(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.tmp = Path(tmp.name)
        (self.tmp / "bin").mkdir()
        (self.tmp / "bin" / "x.exe").write_bytes(b"MZ")

    def compare(self, srv, *flags, original=None, **spec):
        """(exit code, result, folder of the run, stderr)"""
        spec = {"build": "bin", "remote": DIR, "exe": "x.exe", "seconds": 0, "close_timeout": 0.1, "timeout": 0.1,
                "shots": [0, {"at": 0.05, "name": "menu"}, {"at": 0.1, "name": "level"}],
                "original": {"dir": HOME, "exe": "x.exe", **(original or {})}, **spec}
        (self.tmp / "trial.json").write_text(json.dumps(spec), encoding="utf-8")
        with srv:
            rc, out, err = srv.cli("compare", str(self.tmp / "trial.json"), "--out", str(self.tmp / "out"), "--json", *flags)
        pages = sorted((self.tmp / "out").glob("*/compare/result.json"))
        return rc, json.loads(pages[-1].read_text(encoding="utf-8")) if pages else None, pages[-1].parents[1] if pages else None, err

    def assert_as_before(self, srv, owner=None):
        self.assertEqual(ORIGINAL, srv.files)
        self.assertEqual({}, {p: t for p, t in srv.times.items() if p in ORIGINAL and t != "2026-12-30 20:00:00"})
        self.assertEqual({HOME + r"\Save"}, {d for d in srv.empty if not any(p.startswith(d + "\\") for p in srv.files)})
        self.assertEqual(owner, srv.owner)
        self.assertNotEqual("running", srv.job and srv.job["state"])

    def test_both_runs_and_the_page(self):
        srv = Pc(original={r"{dir}\x.log": b"start\nload a\nend\n"}, rebuild={r"{dir}\x.log": b"start\nload <b>\nend\n", r"{dir}\only.txt": b"1"})
        rc, r, folder, err = self.compare(srv, args=["-data", HOME], original={"args": ["-w", r"{dir}\Data"]})
        self.assertEqual((0, "complete", [], []), (rc, r["verdict"], r["reasons"], r["left_behind"]), err)
        self.assertEqual([DIR + r"-original\X\x.exe", DIR + r"\x.exe"], srv.started)
        self.assertEqual(["-w", DIR + r"-original\X\Data"], r["runs"]["original"]["args"])
        self.assertEqual([("at-0s", 0.0), ("menu", 0.0), ("level", 0.0)], [(p["name"], p["share"]) for p in r["pairs"]])
        self.assertEqual({"x.log": "different", "only.txt": "only the rebuild"}, {f["file"][6:]: f["state"] for f in r["logs"]})
        self.assertEqual((3, True), (r["folder"]["files"], r["folder"]["same"]))
        self.assertEqual(b"level 1", (folder / "saves" / "1" / "1.sav").read_bytes())
        html = (folder / "compare" / "index.html").read_text(encoding="utf-8")
        for text in ("../original/menu.png", "../rebuild/menu.png", "diff-menu.png", "type=range", "+load &lt;b&gt;", "-load a", "0x00000000", "<svg"):
            self.assertIn(text, html)
        self.assert_as_before(srv)

    def test_what_the_programs_write_is_put_back(self):
        """Changed, new and deleted files in the original's folder and in the saves, by either of them."""
        mess = {HOME + r"\x.ini": b"size=2\n", HOME + r"\new.log": b"n", HOME + r"\Cache\c\1.tmp": b"t", SAVES + r"\1.sav": b"level 9",
                SAVES + r"\2.sav": b"new", HOME + r"\Data\a.dat": None, r"{dir}\own.ini": b"own copy"}
        for run in ("original", "rebuild"):
            srv = Pc(**{run: mess})
            rc, r, _, err = self.compare(srv)
            self.assertEqual((0, True, True), (rc, r["folder"]["same"], r["saves"][0]["same"]), (run, err, r))
            self.assertEqual([run], list(r["folder"]["changed"]))
            self.assertIn("x.ini (changed)", r["folder"]["changed"][run])
            self.assertIn(r"Data\a.dat (deleted)", r["folder"]["changed"][run])
            self.assert_as_before(srv)

    def test_a_file_that_cannot_be_put_back_is_named(self):
        srv = Pc(original={HOME + r"\x.ini": b"2", r"{dir}\x.ini": b"3"})      # changed in both places, no good copy left
        rc, r, *_ = self.compare(srv)
        self.assertEqual((1, "error", False), (rc, r["verdict"], r["folder"]["same"]))
        self.assertIn("x.ini", r["left_behind"][0])
        self.assertEqual(b"2", srv.files[HOME + r"\x.ini"])                     # not overwritten with the other wrong one

    def test_lost_connection_puts_everything_back(self):
        for n, old in ((1, True), (2, False)):
            srv = Pc(original={SAVES + r"\1.sav": b"x"} if old else {}, rebuild={HOME + r"\x.ini": b"x"})
            start, count = srv.op_start, []

            def op_start(req):
                start(req)
                count.append(1)
                if len(count) == n:
                    raise Drop
                return {"ok": True, "id": "j1", "pid": 77}
            srv.op_start = op_start
            rc, r, _, err = self.compare(srv)
            self.assertEqual((3, "error"), (rc, r["verdict"]), err)
            self.assert_as_before(srv)

    def test_crash_of_the_rebuild_fails_but_not_of_the_original(self):
        for crash, want in ((DIR + "\\", (1, "failed")), (DIR + "-original", (1, "failed"))):
            srv = Pc()
            start = srv.op_start
            srv.op_start = lambda req: (setattr(srv, "behave", "crash" if req["exe"].startswith(crash) else "good"), start(req))[1]
            rc, r, *_ = self.compare(srv)
            self.assertEqual(want, (rc, r["verdict"]))
            self.assertEqual(2, sum(bool(p["missing"]) for p in r["pairs"]))    # only the first moment came before the end was seen
            self.assert_as_before(srv)

    def test_saves(self):
        srv = Pc()
        srv.games = []
        r = self.compare(srv)[1]
        self.assertIn("No save folder is known", " ".join(r["notes"]))
        r = self.compare(Pc(rebuild={r"C:\Neu\s.sav": b"1"}), saves=["x", r"C:\Neu"])[1]
        self.assertEqual([(SAVES, True), (r"C:\Neu", True)], [(s["path"], s["same"]) for s in r["saves"]])
        for wrong in (["y"], ["C:\\"], [r"C:\Games"], [1]):
            srv = Pc()
            self.assertEqual(2, self.compare(srv, saves=wrong)[0], wrong)
            self.assertEqual([], srv.started)
            self.assert_as_before(srv)

    def test_refuses(self):
        for wrong in ({"original": {"dir": ""}}, {"original": {"exe": "y.exe"}}, {"original": {"colour": 1}}, {"original": {"dir": r"C:\Games"}},
                      {"original": {"dir": DIR}}, {"shots": []}):
            srv = Pc()
            self.assertEqual(2, self.compare(srv, **wrong)[0], wrong)
            self.assertEqual([], srv.started)
            self.assert_as_before(srv)
        for srv, owner in ((Pc(owner=(o := f"other {time.time():.0f} 30")), o), (Pc(game=True), None)):
            self.assertEqual(5, self.compare(srv)[0])
            self.assert_as_before(srv, owner)
        srv = Pc()
        srv.files[DIR + r"-original\mine.txt"] = b"1"
        self.assertEqual(2, self.compare(srv)[0])
        self.assertEqual(b"1", srv.files.pop(DIR + r"-original\mine.txt"))
        self.assert_as_before(srv)

    def test_disc_is_there_for_both_and_gone_afterwards(self):
        srv, discs = Pc(), []
        start = srv.op_start
        srv.op_start = lambda req: (discs.append(srv.disc), start(req))[1]
        self.assertEqual(0, self.compare(srv, original={"image": r"D:\X.iso"})[0])
        self.assertEqual(([r"D:\X.iso"] * 2, None), (discs, srv.disc))

    def test_pictures_of_something_else_are_no_comparison(self):
        srv = Pc()
        srv.can_focus = False
        rc, r, *_ = self.compare(srv)
        self.assertEqual((1, "failed"), (rc, r["verdict"]))
        self.assertIn("original menu", " ".join(r["reasons"]))

    def test_a_window_is_cut_out_of_the_screen(self):
        srv = Pc()
        srv.cases = [({"op": "shot"}, {**HEAD, "source": "gdi"}), *srv.cases]
        ui = srv.op_ui

        def op_ui(req):                                                 # only the rebuild has borders
            r = ui(req)
            for w in r["windows"]:
                w["client"] = [1, 0, 2, 1] if len(srv.started) == 2 else [0, 0, 2, 1]
            return r
        srv.op_ui = op_ui
        r = self.compare(srv)[1]
        self.assertEqual([(2, 1), (1, 1)], [(r["pairs"][0][s]["width"], r["pairs"][0][s]["height"]) for s in ("original", "rebuild")])
        self.assertIn("different size", r["pairs"][0]["why"])

    def test_lock_of_the_caller_stays(self):
        srv = Pc(owner=f"me {time.time():.0f} 90")
        self.assertEqual(0, self.compare(srv, owner="me")[0])
        self.assertTrue(srv.owner.startswith("me "))

    def test_difference(self):
        a, b = self.tmp / "a.png", self.tmp / "b.png"
        rows = bytes([10, 20, 30] * 4 + [0] * 4)                        # 2x2 with a stride of 8: padding at the end of a row
        xpctl.write_png(a, 2, 2, 8, rows)
        w, h, rgb = compare.read_png(a)
        self.assertEqual((2, 2, bytes([30, 20, 10])), (w, h, rgb[:3]))
        share, exact, _ = compare.difference(bytes(12), bytes([0] * 3 + [0, 5, 0] + [0, 0, 16] + [200, 0, 17]))
        self.assertEqual((0.25, 0.75), (share, exact))
        compare.crop(xpctl, a, 1, 0, 2, 2)
        self.assertEqual((1, 2, bytes([30, 20, 10, 0, 0, 30])), compare.read_png(a))      # second pixel of each row
        b.write_bytes(a.read_bytes()[:-30])
        with self.assertRaises(Exception):
            compare.read_png(b)


if __name__ == "__main__":
    unittest.main()
