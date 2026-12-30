"""xpctl.py sync and fetch against the fake server."""
from __future__ import annotations

import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from fakeserver import FakeServer, xpctl  # noqa: E402

ROOT = "C:\\Games\\X"


class Sync(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.tmp = Path(tmp.name) / "build"
        self.write({"game.exe": b"MZ new", "Data/a.dat": b"a" * 300000, "Data/ü.txt": b""})

    def write(self, files):
        for name, data in files.items():
            p = self.tmp / name
            p.parent.mkdir(parents=True, exist_ok=True)
            p.write_bytes(data)

    def server(self, files=None, **kw):
        srv = FakeServer(files={f"{ROOT}\\{n}": d for n, d in (files or {}).items()}, **kw)
        srv.__enter__()
        self.addCleanup(srv.__exit__)
        return srv

    def ops(self, srv, op):
        return [r for r in srv.requests if r["op"] == op]

    def sync(self, srv, *more):
        return srv.cli("sync", str(self.tmp), ROOT, *more)

    def test_second_sync_sends_nothing(self):
        srv = self.server()
        rc, out, err = self.sync(srv)
        self.assertEqual((0, ""), (rc, err))
        self.assertIn("3 gesendet", out)
        self.assertEqual({f"{ROOT}\\game.exe": b"MZ new", f"{ROOT}\\Data\\a.dat": b"a" * 300000, f"{ROOT}\\Data\\ü.txt": b""},
                         srv.files)
        srv.requests.clear()
        rc, out, err = self.sync(srv)
        self.assertEqual((0, ""), (rc, err))
        self.assertIn("0 gesendet (0 B), 0 gelöscht, 3 unverändert", out)
        self.assertEqual({"manifest"}, {r["op"] for r in srv.requests} - {"bye"})     # no put, so 0 bytes of file data

    def test_only_what_changed_and_case_does_not_matter(self):
        srv = self.server({"GAME.EXE": b"MZ old", "data\\A.DAT": b"a" * 300000, "Data\\ü.txt": b"", "save.sav": b"s"})
        rc, out, err = self.sync(srv)
        self.assertEqual((0, ""), (rc, err))
        self.assertEqual([f"{ROOT}\\game.exe"], [r["path"] for r in self.ops(srv, "put")])
        self.assertIn("1 nur auf dem XP", out)
        self.assertIn(f"{ROOT}\\save.sav", srv.files)

    def test_dry_run_lists_new_changed_deleted(self):
        srv = self.server({"game.exe": b"MZ old", "old.dll": b"o"})
        before = dict(srv.files)
        rc, out, err = self.sync(srv, "--delete", "--dry-run")
        self.assertEqual((0, ""), (rc, err))
        for line in (r"neu +Data\\a\.dat", r"geändert +game\.exe", r"gelöscht +old\.dll", "2 neu, 1 geändert, 1 zu löschen"):
            self.assertRegex(out, line)
        self.assertEqual(before, srv.files)
        self.assertEqual({"manifest"}, {r["op"] for r in srv.requests} - {"bye"})

    def test_delete_keeps_what_is_excluded(self):
        self.write({"game.pdb": b"p"})
        srv = self.server({"old.dll": b"o", "Save\\1.sav": b"s", "x.PDB": b"p"})
        rc, out, err = self.sync(srv, "--delete", "--exclude", "*.pdb", "--exclude", "save")
        self.assertEqual((0, ""), (rc, err))
        self.assertIn("1 gelöscht", out)
        self.assertEqual({"game.exe", "Data\\a.dat", "Data\\ü.txt", "Save\\1.sav", "x.PDB"},
                         {p[len(ROOT) + 1:] for p in srv.files})

    def test_change_on_the_xp_side_during_the_copy_is_reported(self):
        def other(srv):
            srv.files[f"{ROOT}\\game.exe"] = b"MZ xxx"          # unchanged so far, same size
            srv.files[f"{ROOT}\\late.log"] = b"l"

        srv = self.server({"game.exe": b"MZ new", "Data\\ü.txt": b""}, after={"put": other})
        rc, _, err = self.sync(srv, "--delete")
        self.assertEqual(1, rc)
        self.assertRegex(err, r"game\.exe: während des Abgleichs auf dem XP geändert")
        self.assertRegex(err, r"late\.log: während des Abgleichs auf dem XP dazugekommen")

    def test_deleted_on_the_xp_side_during_the_copy_is_reported(self):
        srv = self.server({"game.exe": b"MZ new"}, after={"put": lambda s: s.files.pop(f"{ROOT}\\game.exe")})
        rc, _, err = self.sync(srv)
        self.assertEqual(1, rc)
        self.assertRegex(err, r"game\.exe: während des Abgleichs auf dem XP gelöscht")

    def test_damaged_transfer_is_an_error(self):
        srv = self.server(faults={"put": "corrupt"})
        (self.tmp / "Data/ü.txt").unlink()
        rc, out, err = self.sync(srv)
        self.assertEqual(1, rc)
        self.assertEqual(2, err.count("Prüfsumme stimmt nicht"))
        self.assertIn("0 gesendet", out)

    def test_never_outside_of_remote(self):
        for remote in ("X", "..\\X", "C:X", "C:\\Games\\..\\WINDOWS", "\\X", ""):
            with self.subTest(remote):
                srv = self.server()
                self.assertEqual(xpctl.EXIT_USAGE, srv.cli("sync", str(self.tmp), remote)[0])
                self.assertEqual([], srv.requests)
        srv = self.server({"a": b""})
        srv.links = [f"{ROOT}\\Data"]                               # a junction to somewhere else
        rc, _, err = self.sync(srv)
        self.assertEqual((1, []), (rc, self.ops(srv, "put")))
        self.assertIn("Junction", err)

    @unittest.skipIf(sys.platform == "win32", "Windows cannot create these names")
    def test_names_that_windows_reads_as_a_path(self):
        for name in ("..\\..\\evil.exe", "a:b", "nul.txt", "dot."):
            with self.subTest(name):
                srv = self.server()
                self.write({name: b"x"})
                self.assertEqual(1, self.sync(srv)[0])
                self.assertEqual([], srv.requests)
                self.assertEqual(0, self.sync(srv, "--exclude", name)[0])
                (self.tmp / name).unlink()

    def test_delete_refuses_empty_folder_and_whole_drive(self):
        srv = self.server({"a": b""})
        self.assertEqual(xpctl.EXIT_USAGE, srv.cli("sync", str(self.tmp), "C:\\", "--delete")[0])
        empty = self.tmp / "empty"
        empty.mkdir()
        self.assertEqual(xpctl.EXIT_USAGE, srv.cli("sync", str(empty), ROOT, "--delete")[0])
        self.assertEqual([], srv.requests)

    def test_fake_manifest_has_the_form_of_the_real_one(self):
        req = {"op": "manifest", "path": "C:\\xpctl-net\\m8068", "only": ["A.TXT"]}
        real = self.server()._replay(req)
        srv = self.server()
        srv.files = {"C:\\xpctl-net\\m8068\\a.txt": b"abc\r\n", "C:\\xpctl-net\\m8068\\Data\\b.dat": b"b\r\n"}
        fake = srv._manifest(None, req)
        self.assertEqual(real.keys(), fake.keys())
        self.assertEqual([f.keys() for f in real["files"]], [f.keys() for f in fake["files"]])
        self.assertEqual({f["name"]: f["md5"] is None for f in real["files"]}, {f["name"]: f["md5"] is None for f in fake["files"]})

    # fetch

    def test_fetch_only_what_changed(self):
        srv = self.server({"game.exe": b"MZ old", "Data\\a.dat": b"a" * 300000, "logs\\1.log": b"log"})
        argv = ("fetch", ROOT, str(self.tmp))
        rc, out, _ = srv.cli(*argv, "--dry-run")
        self.assertEqual(0, rc)
        self.assertRegex(out, r"(?s)geändert +game\.exe.*neu +logs\\1\.log.*2 zu holen, 1 unverändert")
        self.assertFalse((self.tmp / "logs").exists())
        rc, _, err = srv.cli(*argv)
        self.assertEqual((0, ""), (rc, err))
        self.assertEqual(b"log", (self.tmp / "logs/1.log").read_bytes())
        self.assertEqual(b"MZ old", (self.tmp / "game.exe").read_bytes())
        self.assertTrue((self.tmp / "Data/ü.txt").exists())        # fetch deletes nothing
        srv.requests.clear()
        self.assertIn("0 geholt (0 B), 3 unverändert", srv.cli(*argv)[1])
        self.assertEqual([], self.ops(srv, "get"))

    def test_fetch_reports_a_growing_log(self):
        srv = self.server({"1.log": b"log"}, after={"get": lambda s: s.files.update({f"{ROOT}\\1.log": b"log more"})})
        rc, _, err = srv.cli("fetch", ROOT, str(self.tmp / "new"))
        self.assertEqual(1, rc)
        self.assertRegex(err, r"1\.log: während des Holens auf dem XP geändert")
        self.assertEqual(b"log", (self.tmp / "new/1.log").read_bytes())

    def test_fetch_never_writes_outside(self):
        srv = self.server({"..\\evil.txt": b"x"})
        self.assertEqual(1, srv.cli("fetch", ROOT, str(self.tmp))[0])
        self.assertFalse((self.tmp.parent / "evil.txt").exists())
        self.assertEqual([], self.ops(srv, "get"))


if __name__ == "__main__":
    unittest.main()
