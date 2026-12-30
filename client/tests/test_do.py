"""Several commands over one connection (do), and --json for every command."""
from __future__ import annotations

import json
import re
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parent))
from fakeserver import FakeServer, xpctl  # noqa: E402
from test_errors import COMMANDS  # noqa: E402

DOCS = Path(__file__).resolve().parents[2] / "docs" / "protocol.md"


class Base(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.tmp = Path(tmp.name)

    def server(self, **kw):
        srv = FakeServer(**kw)
        srv.__enter__()
        self.addCleanup(srv.__exit__)
        return srv

    def json(self, srv, *argv):
        """(exit code, the one JSON line)"""
        rc, out, err = srv.cli("--json", *argv)
        self.assertEqual("", err)
        self.assertEqual(1, out.count("\n"), out)
        return rc, json.loads(out)


class Do(Base):
    def ops(self, srv):
        return [r["op"] for r in srv.requests if r["op"] != "bye"]     # nobody waits for the bye

    def test_three_steps_one_connection(self):
        srv = self.server()
        rc, out, err = srv.cli("do", "ping", 'run "echo hallo & ver"', "run exit 0 & echo x", "--keep-going")
        self.assertEqual(1, srv.logins)
        self.assertEqual(["ping", "run", "run"], self.ops(srv))
        self.assertEqual(["== 1/3 ping", '== 2/3 run "echo hallo & ver"', "== 3/3 run exit 0 & echo x"],
                         [ln for ln in out.splitlines() if ln.startswith("== ")])
        self.assertIn("Microsoft Windows XP", out)

    def test_stops_at_the_first_failure(self):
        srv = self.server()
        rc, out, err = srv.cli("do", "ping", 'run "exit 3"', "ps", "ui")
        self.assertEqual(3, rc)
        self.assertEqual(["ping", "run"], self.ops(srv))
        self.assertIn("Schritt 2 fehlgeschlagen (Exit 3), nicht ausgeführt: ps | ui", err)

    def test_keep_going_returns_the_first_failure(self):
        srv = self.server()
        rc, out, _ = srv.cli("do", "--keep-going", 'run "exit 3"', r"ls C:\gibtsnicht", "ping")
        self.assertEqual(3, rc)
        self.assertEqual(["run", "ls", "ping"], self.ops(srv))
        self.assertEqual(1, srv.logins)
        self.assertIn("os: Windows-XP", out)

    def test_backslashes_and_quotes(self):
        self.assertEqual(["get", "C:\\a b\\", ".", "x#y"], xpctl.split_step('get "C:\\a b\\" . x#y'))
        self.assertEqual(["run", 'dir "C:\\a b"'], xpctl.split_step("run 'dir \"C:\\a b\"'"))
        self.assertEqual(["type", ""], xpctl.split_step("type ''"))

    def test_nothing_runs_when_a_step_is_wrong(self):
        for step in ("nope", "wait", "", "do ping", "--host x ping", "help", 'type "a', "click 1"):
            with self.subTest(step=step):
                srv = self.server()
                rc, out, err = srv.cli("do", "ping", step)
                self.assertEqual((2, ""), (rc, out))
                self.assertIn("Schritt 2", err)
                self.assertEqual(0, srv.logins)

    def test_new_connection_after_a_broken_one(self):
        srv = self.server(files={"C:\\d\\a.txt": b"x" * 600000})
        missing = str(self.tmp / "no" / "a.txt")            # the open fails while the data is already on its way
        rc, out, err = srv.cli("do", "--keep-going", f'get C:\\d\\a.txt "{missing}"', "ping")
        self.assertEqual(1, rc)
        self.assertIn("os: Windows-XP", out)
        self.assertEqual(2, srv.logins)

    def test_json_is_one_line_per_step(self):
        srv = self.server()
        rc, out, _ = srv.cli("--json", "do", "ping", r"ls C:\gibtsnicht", "ps")
        self.assertEqual(1, rc)
        lines = [json.loads(ln) for ln in out.splitlines()]
        self.assertEqual([(1, "ping", True, 0), (2, r"ls C:\gibtsnicht", False, 1)],
                         [(r["step"], r["command"], r["ok"], r["exit"]) for r in lines])
        self.assertEqual("not_found", lines[1]["code"])


class Json(Base):
    def test_every_command(self):
        srv = self.server(files={"a": b"abc"})
        local = self.tmp / "file"
        local.write_text("x")
        for c in COMMANDS:
            argv = [str(local) if a == "FILE" else str(self.tmp / "key") if a == "KEY" else str(self.tmp) if a == "FOLDER" else a
                    for a in c.split()]
            with self.subTest(command=c.strip()), mock.patch.object(xpctl.time, "sleep"):
                rc, r = self.json(srv, *argv)
                self.assertEqual(rc, r["exit"])
                self.assertIsInstance(r["ok"], bool)
                if not r["ok"]:
                    self.assertTrue(r["error"])
                    self.assertTrue(r["code"])

    def test_accepted_behind_every_command_too(self):
        ap = xpctl.build_parser()
        for c in COMMANDS:
            words = c.split()
            if words[0] in ("run", "start"):
                words.insert(1, "--json")
            elif words[0] == "games":       # its --json takes a file
                continue
            else:
                words.append("--json")
            with self.subTest(command=c.strip()):
                args = ap.parse_args(words)
                self.assertTrue(args.raw or args.json)

    def test_raw_answer_and_exit(self):
        srv = self.server()
        rc, r = self.json(srv, "ping")
        self.assertEqual((0, "Windows-XP-5.1.2600-SP3", True), (rc, r["os"], r["ok"]))
        rc, r = self.json(srv, "run", "exit 3")
        self.assertEqual((3, True, 3, 3), (rc, r["ok"], r["exit"], r["op_exit"]))
        rc, r = self.json(srv, "run", "--timeout", "1", "ping -n 5 127.0.0.1")
        self.assertEqual((124, 1, True), (r["exit"], r["op_exit"], r["timed_out"]))

    def test_files_name_their_place(self):
        srv = self.server(files={"C:\\d\\a.txt": b"abc"})
        rc, r = self.json(srv, "get", "C:\\d\\a.txt", str(self.tmp))
        self.assertEqual((0, 3, str(self.tmp / "a.txt")), (rc, r["size"], r["file"]))
        png = str(self.tmp / "s.png")
        rc, r = self.json(srv, "shot", "--region", "0,0,200,100", "--scale", "0.5", "--out", png)
        self.assertEqual((0, png, 100), (rc, r["file"], r["width"]))

    def test_product_key_never_shows(self):
        key = "AAAAA-BBBBB-CCCCC-DDDDD-EEEEE"
        srv = self.server()
        srv.cases.append(({"op": "productkey"}, {"ok": True, "key": key, "format_ok": True}))
        for out in (self.tmp / "key", self.tmp):            # the second one fails while writing
            rc, text, err = srv.cli("--json", "productkey", "--out", str(out))
            self.assertNotIn("BBBBB", text + err)
            self.assertEqual(rc == 0, json.loads(text)["ok"])
        self.assertEqual(key + "\n", (self.tmp / "key").read_text())

    def test_several_ops(self):
        srv = self.server()
        ui = {"ok": True, "screen": [800, 600], "foreground": 1, "target": 1, "controls": [],
              "windows": [{"hwnd": 1, "text": "Setup", "exe": "a.exe", "class": "x", "enabled": True}]}
        srv.cases.append(({"op": "ui"}, ui))
        rc, r = self.json(srv, "press", "--label", "OK")
        self.assertEqual((1, False, "not_found", ["ui", "ui"]), (rc, r["ok"], r["code"], [a["op"] for a in r["answers"]]))

    def test_errors_from_this_side(self):
        srv = self.server()
        for argv, code, rc in ((["put", "/nothing", "a"], "bad_request", 2), (["nope"], "bad_request", 2), (["wait"], "bad_request", 2)):
            got, r = self.json(srv, *argv)
            self.assertEqual((rc, False, code), (got, r["ok"], r["code"]))
        rc, out, _ = srv.cli("--json", "ping", password="wrong")
        self.assertEqual((4, "refused"), (rc, json.loads(out)["code"]))
        silent = self.server(faults={"ping": "silent"})
        rc, out, _ = silent.cli("--read-timeout", "0.3", "--json", "ping")
        self.assertEqual((124, "timeout"), (rc, json.loads(out)["code"]))

    def test_help_needs_no_server(self):
        rc, r = self.json(self.server(), "help", "agents")
        self.assertEqual((0, True), (rc, r["ok"]))
        self.assertIn("Sperre", r["text"])

    def test_own_json_of_a_command_is_unchanged(self):
        srv = self.server()
        srv.cases.append(({"op": "programs"}, {"ok": True, "programs": []}))
        self.assertEqual((0, "[]\n", ""), srv.cli("programs", "--json"))

    def test_codes_are_documented(self):
        root = DOCS.parents[1]
        server = (root / "server" / "Core" / "Json.cs").read_text(encoding="utf-8")
        consts = server.split("public const string NotFound", 1)[1].split(";", 1)[0]
        codes = set(re.findall(r'"(\w+)"', consts)) | set(xpctl.ERROR_CODES.values())
        listed = set(re.findall(r"^\| `(\w+)` \|", DOCS.read_text(encoding="utf-8"), re.M))
        self.assertEqual(codes, listed)


if __name__ == "__main__":
    unittest.main()
