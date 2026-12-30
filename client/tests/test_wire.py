"""xpctl.py against the fake server: login, both transfer directions, checksums, time-outs."""
from __future__ import annotations

import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parent))
from fakeserver import FakeServer, load_cases, xpctl  # noqa: E402

BIG = bytes(range(256)) * 2500   # 640000 bytes, three frames


class Wire(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.tmp = Path(tmp.name)

    def server(self, **kw):
        srv = FakeServer(**kw)
        srv.__enter__()
        self.addCleanup(srv.__exit__)
        return srv

    # login

    def test_ping_after_login(self):
        srv = self.server()
        rc, out, err = srv.cli("ping")
        self.assertEqual((0, ""), (rc, err))
        self.assertIn("os: Windows-XP-5.1.2600-SP3", out)
        self.assertEqual({"op": "ping"}, srv.requests[0])

    def test_wrong_password_reaches_no_op(self):
        srv = self.server()
        rc, _, err = srv.cli("ping", password="wrong")
        self.assertEqual(xpctl.EXIT_AUTH, rc)
        self.assertIn("Anmeldung abgelehnt", err)
        self.assertEqual([], srv.requests)

    def test_server_that_does_not_know_the_password_is_refused(self):
        srv = self.server()
        right = srv._mac
        with mock.patch.object(srv, "_mac", lambda role, nonce: right(role, nonce) if role == "client" else "0" * 64):
            rc, _, err = srv.cli("ping")
        self.assertEqual(xpctl.EXIT_AUTH, rc)
        self.assertIn("nicht ausweisen", err)
        self.assertEqual([], srv.requests)

    # run and errors, answers recorded on the real machine

    def test_run_passes_output_and_exit_code_on(self):
        srv = self.server()
        self.assertEqual((0, "ÄÖÜ ß\r\n", ""), srv.cli("run", "echo ÄÖÜ ß"))
        self.assertEqual(3, srv.cli("run", "exit 3")[0])
        rc, _, err = srv.cli("run", "type C:\\gibtsnicht.txt")
        self.assertEqual((1, "The system cannot find the file specified.\r\n"), (rc, err))

    def test_run_that_times_out_on_the_server(self):
        rc, out, err = self.server().cli("run", "--timeout", "1", "ping -n 5 127.0.0.1")
        self.assertEqual(124, rc)
        self.assertIn("Reply from 127.0.0.1", out)
        self.assertIn("Timeout nach 1s", err)

    def test_error_answers(self):
        srv = self.server()
        rc, _, err = srv.cli("ls", "C:\\gibtsnicht")
        self.assertNotEqual(0, rc)
        self.assertIn("gibt es nicht: C:\\gibtsnicht", err)
        sock = xpctl.connect(srv.host, srv.port, srv.password.encode())
        self.addCleanup(sock.close)
        for op in ("gibtsnicht", "nope"):    # the connection survives an error
            xpctl.send_json(sock, {"op": op})
            self.assertEqual({"ok": False, "error": f"unbekannte op: {op}", "code": "unknown_op"}, xpctl.recv_json(sock))

    # transfers

    def test_put(self):
        srv = self.server()
        src = self.tmp / "big.bin"
        src.write_bytes(BIG)
        rc, out, err = srv.cli("put", str(src), "C:\\xpctl\\")
        self.assertEqual((0, ""), (rc, err))
        self.assertIn("sha256 ok", out)
        self.assertEqual({"C:\\xpctl\\big.bin": BIG}, srv.files)

    def test_put_into_missing_folder(self):
        srv = self.server()
        src = self.tmp / "a.txt"
        src.write_bytes(b"a")
        rc, _, err = srv.cli("put", str(src), "C:\\new\\a.txt")
        self.assertNotEqual(0, rc)
        self.assertIn("Zielordner fehlt: C:\\new", err)
        self.assertEqual(0, srv.cli("put", "--mkdir", str(src), "C:\\new\\a.txt")[0])
        self.assertEqual(b"a", srv.files["C:\\new\\a.txt"])

    def test_get(self):
        srv = self.server(files={"C:\\d\\big.bin": BIG, "C:\\d\\empty.txt": b""})
        for name, data in (("big.bin", BIG), ("empty.txt", b"")):
            rc, _, err = srv.cli("get", "C:\\d\\" + name, str(self.tmp))
            self.assertEqual((0, ""), (rc, err))
            self.assertEqual(data, (self.tmp / name).read_bytes())
        self.assertEqual({"big.bin", "empty.txt"}, {p.name for p in self.tmp.iterdir()})

    def test_get_missing_file(self):
        rc, _, err = self.server().cli("get", "C:\\gibtsnicht.txt", str(self.tmp))
        self.assertNotEqual(0, rc)
        self.assertIn("keine Datei: C:\\gibtsnicht.txt", err)
        self.assertEqual([], list(self.tmp.iterdir()))

    def test_shot_becomes_a_png(self):
        png = self.tmp / "s.png"
        rc, _, err = self.server().cli("shot", "--region", "0,0,200,100", "--scale", "0.5", "--out", str(png))
        self.assertEqual((0, ""), (rc, err))
        data = png.read_bytes()
        self.assertEqual(b"\x89PNG\r\n\x1a\n", data[:8])
        self.assertEqual((100, 50), (int.from_bytes(data[16:20], "big"), int.from_bytes(data[20:24], "big")))

    def test_checksum_mismatch(self):
        srv = self.server(files={"C:\\d\\big.bin": BIG}, faults=dict.fromkeys(("put", "get", "shot"), "corrupt"))
        src = self.tmp / "src.bin"
        src.write_bytes(BIG)
        for argv in (("put", str(src), "C:\\d\\src.bin"),
                     ("get", "C:\\d\\big.bin", str(self.tmp / "got.bin")),
                     ("shot", "--region", "0,0,200,100", "--scale", "0.5", "--out", str(self.tmp / "s.png"))):
            with self.subTest(argv[0]):
                rc, out, err = srv.cli(*argv)
                self.assertNotEqual(0, rc)
                self.assertIn("Prüfsumme stimmt nicht", err)
                self.assertNotIn("sha256 ok", out)
        self.assertEqual({"src.bin"}, {p.name for p in self.tmp.iterdir()})   # no broken file, no .part

    def test_connection_lost_in_the_middle_of_a_get(self):
        srv = self.server(files={"C:\\d\\big.bin": BIG}, faults={"get": "close"})
        self.assertEqual(xpctl.EXIT_UNREACHABLE, srv.cli("get", "C:\\d\\big.bin", str(self.tmp / "got.bin"))[0])
        self.assertFalse((self.tmp / "got.bin").exists())

    # silence

    def test_silence_times_out(self):
        for step in ("hello", "login", "ping"):
            with self.subTest(step):
                srv = self.server(faults={step: "silent"})
                rc, _, err = srv.cli("--read-timeout", "0.2", "ping")
                self.assertEqual(xpctl.EXIT_TIMEOUT, rc)
                self.assertIn("keine Antwort innerhalb von 0.2 s", err)

    def test_silence_in_the_middle_of_a_get_leaves_no_file(self):
        srv = self.server(files={"C:\\d\\big.bin": BIG}, faults={"get": "silent"})
        self.assertEqual(xpctl.EXIT_TIMEOUT,
                         srv.cli("--read-timeout", "0.2", "get", "C:\\d\\big.bin", str(self.tmp / "got.bin"))[0])
        self.assertFalse((self.tmp / "got.bin").exists())

    # the recordings themselves

    def test_every_recorded_answer_is_replayed(self):
        srv = self.server()
        recorded = [(req, a) for req, a in load_cases() if a and req["op"] not in ("get", "put", "shot")]
        self.assertGreater(len(recorded), 5)
        sock = xpctl.connect(srv.host, srv.port, srv.password.encode())
        self.addCleanup(sock.close)
        for req, answer in recorded:
            xpctl.send_json(sock, req)
            self.assertEqual(answer, xpctl.recv_json(sock), req)


if __name__ == "__main__":
    unittest.main()
