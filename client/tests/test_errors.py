"""The client never hangs and ends every failure with one line and an exit code.
Run: uv run --no-project client/tests/test_errors.py"""
import json
import os
import socket
import struct
import subprocess
import sys
import tempfile
import threading
import time
import unittest
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from unittest import mock

CLIENT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(CLIENT))
import xpctl  # noqa: E402

KEY = b"secret"

# One call of every command. FILE is a local file, KEY one to write, HOME the folder of both.
COMMANDS = """ping | bench | do ping | run dir | ui | wait --window a | shot | click 1 2 | press 1 | press --label OK | settext 1 a | type a | key ENTER | focus 1
            | close 1 | win tile x | win move 1 0 0 9 9 | updates | programs | sysinfo | temps | fps --once | uxtheme | visualstyle | saves
            | saves backup | saves restore d2 | saves target | saves nfsu | reg HKLM | settings | productkey --out KEY | update | migrate
            | lnk show a | desk list | deskpos list | mount a | unmount | eject | vol | ripiso a | ripcd a b | toc | pesec a
            | driver list | games | gamecheck | gamecheck --push-db | ls a | cat a | ps | kill 1 | hash a | copy a b | rm a
            | disc | setupapi | uninstall a | ver a | nv | ini k f | install a b | lock me | lock --status | unlock me
            | start a | job j1 | job --list | crash | trial --build HOME --exe file --remote C:\\x | compare FILE | get a FILE | put FILE a""".split("|")


class Server:
    """Accepts connections and plays one script: silent, locked, login (then answers), close, wrong."""

    def __init__(self, script, answer=None):
        self.script, self.answer = script, answer
        self.listener = socket.create_server(("127.0.0.1", 0))
        self.port = self.listener.getsockname()[1]
        self.done = threading.Event()
        threading.Thread(target=self.accept, daemon=True).start()

    def accept(self):
        while True:
            try:
                s = self.listener.accept()[0]
            except OSError:
                return
            threading.Thread(target=self.serve, args=(s,), daemon=True).start()

    def serve(self, s):
        try:
            with s:
                if self.script == "silent":
                    self.done.wait(30)
                if self.script in ("silent", "locked"):
                    return
                xpctl.send_json(s, {"hello": "xpserver", "nonce": "00"})
                r = xpctl.recv_json(s)
                if r["auth"] != xpctl.mac(KEY, b"client", "00"):
                    xpctl.send_json(s, {"ok": False, "error": "auth"})
                    return
                xpctl.send_json(s, {"ok": True, "auth": xpctl.mac(KEY, b"server", r["cnonce"])})
                if xpctl.recv_json(s)["op"] == "bye" or self.script == "close":
                    return
                if self.script == "half":
                    s.sendall(struct.pack(">I", 100) + b"{")
                    return
                if self.answer is None:
                    self.done.wait(30)
                    return
                s.sendall(struct.pack(">I", len(self.answer)) + self.answer)
                xpctl.recv_json(s)
        except xpctl.Abort:
            pass

    def close(self):
        self.done.set()
        self.listener.close()


class ErrorTest(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.home = tmp.name

    def server(self, script, answer=None):
        srv = Server(script, answer)
        self.addCleanup(srv.close)
        return srv.port

    def run_client(self, port, *args, key="secret"):
        env = {k: v for k, v in os.environ.items() if not k.startswith("XPCTL_")}
        env.update(HOME=self.home, USERPROFILE=self.home, XPCTL_KEY=key, PYTHONIOENCODING="utf-8")
        start = time.monotonic()
        r = subprocess.run([sys.executable, str(CLIENT / "xpctl.py"), "--host", "127.0.0.1", "--port", str(port), *args],
                           env=env, capture_output=True, encoding="utf-8", stdin=subprocess.DEVNULL, timeout=20)
        self.seconds = time.monotonic() - start
        self.assertNotIn("Traceback", r.stderr)
        return r

    def check(self, code, r, text=""):
        self.assertEqual(code, r.returncode, r.stderr)
        self.assertEqual(1, len(r.stderr.strip().splitlines()), r.stderr)
        self.assertIn(text, r.stderr)

    def test_silent_server_ends_with_124(self):
        for script in ("silent", "login"):
            with self.subTest(script):
                self.check(124, self.run_client(self.server(script), "--read-timeout", "1", "ping"), "keine Antwort")
                self.assertLess(self.seconds, 5)

    def test_closed_connection_is_one_line_for_every_command(self):
        local = Path(self.home) / "file"
        local.write_text(json.dumps({"build": ".", "exe": "file", "remote": "C:\\x", "shots": [1], "original": {"dir": "C:\\y", "exe": "x"}}))
        for script in ("close", "half"):
            port = self.server(script)
            todo = COMMANDS if script == "close" else COMMANDS[:3]
            with ThreadPoolExecutor(4) as pool:
                jobs = [(c, pool.submit(self.run_client, port, *[{"FILE": str(local), "KEY": str(local), "HOME": self.home}.get(a, a) for a in c.split()]))
                        for c in todo]
            for c, job in jobs:
                with self.subTest(command=c.strip(), script=script):
                    self.check(3, job.result(), "abgebrochen")

    def test_commands_above_are_complete(self):
        src = (CLIENT / "xpctl.py").read_text(encoding="utf-8")
        import re
        names = set(re.findall(r'    (?:p = )?sub\.add_parser\("(\w+)"', src))
        listed = {c.split()[0] for c in COMMANDS}
        self.assertEqual(names - {"help", "completion", "init", "machines"}, listed)     # need no connection, init: test_machines.py

    def test_locked_server_and_wrong_password(self):
        self.check(5, self.run_client(self.server("locked"), "ping"), "gesperrt")
        self.check(4, self.run_client(self.server("login"), "ping", key="wrong"), "Anmeldung abgelehnt")

    def test_bad_answers_and_local_errors_fail_with_1(self):
        self.check(1, self.run_client(self.server("login", b'{"ok": true}'), "updates"), "fehlt 'updates'")
        self.check(1, self.run_client(self.server("login", b"no json"), "ping"))
        ready = json.dumps({"ready": True, "size": 1}).encode()
        self.check(1, self.run_client(self.server("login", ready), "get", "a", self.home + "/missing/file"), "missing")

    def test_usage_is_2(self):
        port = self.server("login")
        self.check(2, self.run_client(port, "put", self.home + "/nothing", "a"), "keine Datei")
        self.assertEqual(2, self.run_client(port, "--read-timeout", "0", "ping").returncode)

    def test_refused_port_names_the_last_address(self):
        ok = self.server("login", b'{"ok": true, "version": 30}')
        self.assertEqual(0, self.run_client(ok, "ping").returncode)
        with socket.create_server(("127.0.0.1", 0)) as s:
            free = s.getsockname()[1]
        r = self.run_client(free, "ping")
        self.check(3, r, "der Rechner antwortet, aber")
        self.assertIn(f"Zuletzt erreichbar: 127.0.0.1:{ok}", r.stderr)

    def test_unreachable_says_whether_the_host_answers(self):
        for trace, text in (("ping", "antwortet auf ping"), ("arp", "ist im Netz"), ("", "antwortet gar nicht")):
            with mock.patch.object(xpctl, "host_trace", return_value=trace), mock.patch.object(xpctl, "last_host", return_value=""):
                e = xpctl.unreachable("xp", 5050, socket.timeout("timed out"))
            self.assertEqual(3, e.code)
            self.assertIn(text, str(e))

    def test_arp_entry_counts_only_with_an_address(self):
        for out, want in (("? (10.0.0.9) at 0:18:f3:0:40:a4 on en0", "arp"), ("? (10.0.0.9) at (incomplete) on en0", "")):
            with mock.patch.object(xpctl, "_out", return_value=(1, out)):
                self.assertEqual(want, xpctl.host_trace("10.0.0.9"))

    def test_limit_per_op(self):
        for req, want in (({"op": "ping"}, 30), ({"op": "run", "timeout": 300}, 310), ({"op": "run", "timeout": 0}, None),
                          ({"op": "run", "timeout": 300, "detach": True}, 30), ({"op": "install", "timeout": 1800}, 1810),
                          ({"op": "wait", "timeout": 300}, 310), ({"op": "ripiso"}, 7210), ({"op": "savebackup"}, 1810)):
            self.assertEqual(want, xpctl.read_timeout(req), req)

    def test_keepalive_is_on(self):
        with socket.socket() as s:
            xpctl._keepalive(s)
            self.assertTrue(s.getsockopt(socket.SOL_SOCKET, socket.SO_KEEPALIVE))


if __name__ == "__main__":
    unittest.main()
