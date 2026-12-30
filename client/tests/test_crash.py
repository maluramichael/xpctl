"""crash against the fake server, answers recorded on the real machine (server/tests/cases/crash.jsonl)."""
from __future__ import annotations

import json
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from fakeserver import FakeServer, xpctl  # noqa: E402

DUMP = "C:\\xpctl\\dumps\\user.dmp"


class Crash(unittest.TestCase):
    def setUp(self):
        self.srv = FakeServer(files={DUMP: b"MDMP" * 100})
        self.srv.__enter__()
        self.addCleanup(self.srv.__exit__)
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.tmp = Path(tmp.name)

    def test_access_violation(self):
        rc, out, err = self.srv.cli("crash", "--exe", "null.exe", "--since", "10m")
        self.assertEqual((0, ""), (rc, err))
        self.assertIn("0xC0000005 STATUS_ACCESS_VIOLATION (Zugriffsverletzung)", out)
        self.assertIn("Stelle: null.exe + 0x00001004", out)
        self.assertIn("Dump: " + DUMP, out)
        self.assertIn("Importe vollständig", out)
        self.assertEqual({"op": "crash", "since": 600.0, "exe": "null.exe"}, self.srv.requests[0])

    def test_missing_dll(self):
        rc, out, _ = self.srv.cli("crash", "--exe", "nodll.exe")
        self.assertEqual(0, rc)
        self.assertIn("DLL fehlt: xpctl-missing.dll  (gebraucht von nodll.exe)", out)
        self.assertIn("STATUS_DLL_NOT_FOUND", out)

    def test_get_fetches_the_dump(self):
        folder = self.tmp / "new" / "dumps"
        rc, out, _ = self.srv.cli("crash", "--exe", "null.exe", "--get", str(folder), "--json")
        self.assertEqual(0, rc)
        self.assertEqual("null.exe", json.loads(out)["crashes"][0]["module"])   # stdout stays plain JSON
        self.assertEqual([b"MDMP" * 100], [p.read_bytes() for p in folder.glob("null.exe-*.dmp")])

    def test_get_without_a_dump(self):
        rc, _, err = self.srv.cli("crash", "--exe", "nodll.exe", "--get", str(self.tmp))
        self.assertEqual(xpctl.EXIT_FAILED, rc)
        self.assertIn("kein Dump da von nodll.exe", err)

    def test_since(self):
        self.assertEqual([30.0, 5400.0, 86400.0], [xpctl.since_arg(t) for t in ("30s", "1.5h", "1d")])
        self.assertEqual("2026-12-30 19:00", xpctl.since_arg("2026-12-30 19:00"))


if __name__ == "__main__":
    unittest.main()
