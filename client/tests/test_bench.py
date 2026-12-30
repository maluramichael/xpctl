"""bench against the fake server: the rows, and that nothing stays behind.
Run: uv run --no-project client/tests/test_bench.py"""
from __future__ import annotations

import json
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from fakeserver import FakeServer  # noqa: E402

SHOT = {"ok": True, "ready": True, "width": 4, "height": 4, "stride": 12, "scale": 1.0, "rect": [0, 0, 4, 4]}


class Bench(unittest.TestCase):
    def bench(self, *argv, **kw):
        with FakeServer(**kw) as srv:
            srv.cases += [({"op": "ui"}, {"ok": True}), ({"op": "shot", "source": "gdi"}, SHOT)]
            return srv, *srv.cli(*argv)

    def test_every_row_and_no_file_left(self):
        srv, rc, out, err = self.bench("bench", "--mb", "1", "--json")
        self.assertEqual((0, ""), (rc, err))
        rows = {r["what"]: r for r in json.loads(out)["rows"]}
        self.assertEqual(["connect + login", "ping, one connection", "ping, new connection each", "ui", "shot 0.5", "shot full",
                          "put 1 MB", "get 1 MB"], list(rows))
        self.assertGreater(rows["get 1 MB"]["mb_s"], 0)
        self.assertIsNone(rows["ui"]["mb_s"])
        self.assertEqual({}, srv.files)
        self.assertGreaterEqual(srv.logins, 41)

    def test_table_and_json_in_front(self):
        self.assertIn("put 1 MB", self.bench("bench", "--mb", "1")[2])
        _, rc, out, _ = self.bench("--json", "bench", "--mb", "1")
        self.assertEqual((0, 0, 8), (rc, json.loads(out)["exit"], len(json.loads(out)["result"]["rows"])))

    def test_failed_transfer_is_an_error_and_cleans_up(self):
        srv, rc, _, err = self.bench("bench", "--mb", "1", faults={"get": "corrupt"})
        self.assertEqual(1, rc)
        self.assertIn("get 1 MB: Prüfsumme", err)
        self.assertEqual({}, srv.files)


if __name__ == "__main__":
    unittest.main()
