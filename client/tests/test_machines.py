"""Named machines: init, -m, machines, and which setting wins. No XP machine, HOME is a temp folder.
Run: uv run --no-project client/tests/test_machines.py"""
from __future__ import annotations

import json
import os
import socket
import stat
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from fakeserver import FakeServer  # noqa: E402

XPCTL = str(Path(__file__).resolve().parents[1] / "xpctl.py")
PASSWORD = "test-password"


class MachinesTest(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.home = Path(tmp.name)
        self.config = self.home / ".config" / "xpctl"
        self.srv = FakeServer()
        self.srv.__enter__()
        self.addCleanup(self.srv.__exit__)
        self.port = str(self.srv.port)

    def env(self, **extra):
        env = {k: v for k, v in os.environ.items() if not k.startswith("XPCTL_")}
        return {**env, "HOME": str(self.home), "USERPROFILE": str(self.home), "PYTHONIOENCODING": "utf-8", **extra}

    def cli(self, *args, stdin="", want=0, **extra):
        r = subprocess.run([sys.executable, XPCTL, *args], env=self.env(**extra), input=stdin, capture_output=True,
                           encoding="utf-8", timeout=20)
        self.assertEqual(want, r.returncode, r.stdout + r.stderr)
        self.assertNotIn("Traceback", r.stderr)
        self.assertNotIn(PASSWORD, r.stdout + r.stderr)
        return r.stdout + r.stderr

    def init(self, name="usagi", *more, **kw):
        return self.cli("--port", self.port, "init", name, "127.0.0.1", *more, **{"stdin": PASSWORD + "\n", **kw})

    def hosts(self, text):
        self.config.mkdir(parents=True, exist_ok=True)
        (self.config / "hosts.ini").write_text(text, encoding="utf-8")

    def free_port(self):
        with socket.create_server(("127.0.0.1", 0)) as s:
            return str(s.getsockname()[1])

    def test_init_then_ping_by_name(self):
        self.assertIn("version: ", self.init())
        self.assertIn("version: ", self.cli("-m", "usagi", "ping"))
        self.assertIn("version: ", self.cli("ping", XPCTL_MACHINE="usagi"))
        key = self.config / "usagi.key"
        self.assertEqual(PASSWORD, key.read_text())
        if os.name == "posix":
            self.assertEqual(0o600, stat.S_IMODE(key.stat().st_mode))
        self.assertEqual([key], [f for f in self.config.rglob("*") if f.is_file() and PASSWORD in f.read_text(encoding="utf-8")])

    @unittest.skipUnless(os.name == "posix", "needs a pseudo terminal")
    def test_terminal_does_not_echo_the_password(self):
        import pty
        pid, fd = pty.fork()
        if pid == 0:
            os.execve(sys.executable, [sys.executable, XPCTL, "--port", self.port, "init", "usagi", "127.0.0.1"], self.env())
        out = b""
        with open(fd, "r+b", buffering=0) as term:
            while b"Passwort f" not in out or not out.endswith(b": "):
                out += term.read(1024)
            term.write(PASSWORD.encode() + b"\n")
            try:
                while True:
                    data = term.read(1024)
                    if not data:
                        break
                    out += data
            except OSError:         # Linux reports the end of the terminal this way
                pass
        self.assertEqual(0, os.waitpid(pid, 0)[1], out)
        self.assertIn(b"version: ", out)
        self.assertNotIn(PASSWORD.encode(), out)

    def test_refused_password_changes_nothing(self):
        self.assertIn("Nichts gespeichert", self.init(stdin="wrong\n", want=4))
        self.assertFalse((self.config / "hosts.ini").exists())
        self.init()
        self.init(stdin="wrong\n", want=4)
        self.cli("-m", "usagi", "ping")
        self.cli("init", "other", "127.0.0.1", want=2)       # no password

    def test_machine_that_is_off_is_saved(self):
        out = self.cli("--port", self.free_port(), "init", "usagi", "127.0.0.1", stdin=PASSWORD, want=3)
        self.assertIn("gespeichert", out)
        self.assertIn("noch nie erreicht", self.cli("machines"))

    def test_do_and_json(self):
        r = json.loads(self.init("usagi", "--json"))
        self.assertEqual([True, 0], [r["ok"], r["exit"]])
        self.cli("-m", "usagi", "do", "ping", "ping")
        r = json.loads(self.init("usagi", "--json", stdin="wrong", want=4))
        self.assertEqual([False, "refused", 4], [r["ok"], r["code"], r["exit"]])
        r = json.loads(self.cli("--json", "-m", "nobody", "ping", want=2))
        self.assertEqual("bad_request", r["code"])

    def test_init_again_changes_the_address_and_keeps_the_rest(self):
        mine = "# my machines\n[usagi]\n; the fast one\naddress = %s\nnote = 100%% mine\n\n# next to it\n[retro]\naddress = 10.0.0.9   \n"
        self.hosts(mine % "10.0.0.8")
        self.init()
        self.cli("--port", self.port, "init", "usagi", "localhost", "--shots", str(self.home / "pics"))     # empty: keeps the password
        text = (self.config / "hosts.ini").read_text(encoding="utf-8")
        new = ("port = ", "key_file = ", "shots = ")
        self.assertEqual(mine % "localhost", "".join(x for x in text.splitlines(True) if not x.startswith(new)))
        self.assertEqual([1, 1, 1], [text.count(k) for k in new])
        rows = {r["name"]: r for r in json.loads(self.cli("machines", "--json"))}
        self.assertEqual(["localhost", self.srv.port], [rows["usagi"]["address"], rows["usagi"]["port"]])
        self.assertIsNone(rows["retro"]["last_contact"])
        self.cli("-m", "usagi", "shot", "--region", "0,0,200,100")
        self.assertEqual(1, len(list((self.home / "pics").glob("xp-*.png"))))

    def test_machines_shows_the_last_contact_without_network(self):
        self.assertIn("init NAME ADRESSE", self.cli("machines"))
        self.init()
        (self.config / "last" / "usagi").unlink()
        self.cli("--host", "127.0.0.1", "--port", self.port, "ping", XPCTL_KEY=PASSWORD)     # the old way counts too
        seen = len(self.srv.requests)
        self.assertRegex(self.cli("machines"), rf"^usagi  127\.0\.0\.1:{self.port} +zuletzt erreichbar 20\d\d-\d\d-\d\d \d\d:\d\d\n$")
        self.assertEqual(seen, len(self.srv.requests))

    def test_what_wins(self):
        self.init()
        old = {"XPCTL_HOST": "127.0.0.1", "XPCTL_PORT": self.port, "XPCTL_KEY": PASSWORD}
        self.cli("ping", **old)
        stale = {"XPCTL_HOST": "192.0.2.1", "XPCTL_PORT": "1", "XPCTL_KEY": "wrong"}
        self.cli("-m", "usagi", "ping", **stale)
        self.assertIn("widersprechen", self.cli("ping", XPCTL_MACHINE="usagi", want=2, **stale))
        self.cli("--host", "127.0.0.1", "ping", want=4, XPCTL_MACHINE="usagi", XPCTL_PORT=self.port, XPCTL_KEY="wrong")
        self.cli("-m", "usagi", "--port", self.free_port(), "ping", want=3)

    def test_usage_errors(self):
        self.init()
        self.assertIn("Meintest du usagi?", self.cli("-m", "usagj", "ping", want=2))
        for name, address in (("../x", "127.0.0.1"), ("a b", "127.0.0.1"), ("DEFAULT", "127.0.0.1"), ("x", "127.0.0.1:5050"), ("x", "a\nb")):
            self.cli("init", name, address, stdin=PASSWORD, want=2)
        (self.config / "usagi.key").unlink()
        self.assertIn("usagi.key fehlt", self.cli("-m", "usagi", "ping", want=2, XPCTL_KEY=PASSWORD))
        for broken in ("address = 1\n", "[x]\nport = 1\n", "[x]\naddress = a\nport = b\n"):
            self.hosts(broken)
            self.assertIn("hosts.ini", self.cli("machines", want=2))
            self.cli("--host", "127.0.0.1", "--port", self.port, "ping", XPCTL_KEY=PASSWORD)


if __name__ == "__main__":
    unittest.main()
