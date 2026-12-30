"""wait: request, output and exit code against a stubbed server. Run: uv run --no-project client/tests/test_wait.py"""
import contextlib
import io
import sys
import unittest
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import xpctl  # noqa: E402

WINDOW = {"hwnd": 0x1a2b, "text": "My Setup", "exe": "inst.exe", "pid": 7}


class WaitTest(unittest.TestCase):
    def call(self, answer, *argv):
        """Runs the real command line. Returns exit code, output, error output and the request sent."""
        sent, out, err = [], io.StringIO(), io.StringIO()
        with mock.patch.object(sys, "argv", ["xpctl.py", "--host", "x", "wait", *argv]), \
                mock.patch.object(xpctl, "load_key", return_value=b"k"), \
                mock.patch.object(xpctl, "connect"), mock.patch.object(xpctl, "remember_host"), \
                mock.patch.object(xpctl, "send_json", lambda sock, o: sent.append(o)), \
                mock.patch.object(xpctl, "recv_json", lambda sock: answer), \
                contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
            code = xpctl.main()
        return code, out.getvalue(), err.getvalue(), sent[0]

    def met(self, condition, seen, *argv):
        answer = {"ok": True, "met": True, "condition": condition, "seen": seen, "waited": 3.25}
        code, out, _, req = self.call(answer, *argv)
        self.assertEqual(0, code)
        return out, req

    def test_every_condition(self):
        gone = {"name": "g.exe", "pid": 42, "was_running": True, "exit": 3}
        for condition, seen, argv, field, start in (
                ("window", WINDOW, ["--window", "Setup"], {"window": "Setup"}, '0x1a2b "My Setup" inst.exe pid=7  (3.25 s)'),
                ("no_window", {}, ["--no-window", "Setup"], {"no_window": "Setup"}, "window is gone"),
                ("process", {"name": "g.exe", "pid": 42}, ["--process", "g"], {"process": "g"}, "g.exe is running, pid=42"),
                ("exit", gone, ["--exit", "42"], {"exit": "42"}, "g.exe 42 ended, exit=3"),
                ("exit", {**gone, "exit": None}, ["--exit", "42"], {"exit": "42"}, "g.exe 42 ended, exit=unknown"),
                ("exit", {**gone, "was_running": False}, ["--exit", "g.exe"], {"exit": "g.exe"}, "g.exe was not running in the first place"),
                ("file", {"path": "a.bmp", "size": 9}, ["--file", "a.bmp", "--stable", "2"], {"file": "a.bmp", "stable": 2.0}, "a.bmp  9 bytes"),
                ("log", {"line": "Level 13", "line_no": 2}, ["--log", "g.log", "--grep", "13"], {"log": "g.log", "grep": "13"}, "2: Level 13"),
                ("fps_above", {"fps": 70, "game": "g.exe", "api": "D3D9", "pid": 42}, ["--fps-above", "60"], {"fps_above": 60.0}, "70 FPS")):
            with self.subTest(argv=argv):
                out, req = self.met(condition, seen, *argv)
                self.assertTrue(out.startswith(start), out)
                self.assertEqual({"op": "wait", "timeout": 60, **field}, req)

    def test_timeout_is_124_and_says_what_was_there(self):
        answer = {"ok": True, "met": False, "last": {"no_window": "noch offen: Setup"}, "waited": 5.0}
        code, out, err, req = self.call(answer, "--no-window", "Setup", "--timeout", "5")
        self.assertEqual((124, "", 5.0), (code, out, req["timeout"]))
        self.assertIn("--no-window: noch offen: Setup", err)

    def test_error_is_1(self):
        code, _, err, _ = self.call({"ok": False, "error": "unbekannte op: wait"}, "--process", "g")
        self.assertEqual(1, code)
        self.assertIn("unbekannte op", err)

    def test_incomplete_calls_are_refused_before_the_connection(self):
        for argv in ([], ["--log", "g.log"], ["--grep", "x"], ["--process", "g", "--stable", "2"]):
            with self.subTest(argv=argv), self.assertRaises(SystemExit) as e:
                self.call({}, *argv)
            self.assertEqual(2, e.exception.code)


if __name__ == "__main__":
    unittest.main()
