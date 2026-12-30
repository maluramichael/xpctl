"""shot: which picture the server is asked for, and what the client does with the answer.
Run: uv run --no-project client/tests/test_shot.py"""
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from fakeserver import FakeServer  # noqa: E402

HEAD = {"ok": True, "ready": True, "width": 2, "height": 1, "stride": 8, "rect": [0, 0, 2, 1], "scale": 1.0}


class ShotServer(FakeServer):
    """Answers every shot with HEAD plus these fields, with format jpeg the data is not packed rows."""

    def __init__(self, **head):
        super().__init__()
        self.head = {**HEAD, **head}
        self.cases = [({"op": "shot"}, self.head)]

    def _shot(self, sock, req):
        if self.head.get("format") == "jpeg":
            return self._stream(sock, "shot", self.head, b"\xff\xd8jpeg", {})
        return super()._shot(sock, req)


class ShotTest(unittest.TestCase):
    def shot(self, *argv, **head):
        """(exit code, request, file, stdout, stderr)"""
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        out = Path(tmp.name) / "pic"
        with ShotServer(**head) as srv:
            code, o, e = srv.cli("shot", "--out", str(out), *argv)
        return code, srv.requests[0], out.read_bytes() if out.exists() else None, o, e

    def test_plain_shot_leaves_the_choice_to_the_server(self):
        code, req, data, out, _ = self.shot(source="hook")
        self.assertEqual((0, {"op": "shot", "scale": 0.5}), (code, req))
        self.assertTrue(data.startswith(b"\x89PNG"))
        self.assertIn("source: hook", out)

    def test_game_asks_for_the_full_frame(self):
        self.assertEqual({"op": "shot", "scale": 1.0, "source": "hook"}, self.shot("--game", source="hook")[1])
        self.assertEqual(0.25, self.shot("--game", "--scale", "0.25", source="hook")[1]["scale"])

    def test_jpeg_is_stored_as_it_came(self):
        code, req, data, *_ = self.shot("--game", "--jpeg", source="hook", format="jpeg")
        self.assertEqual((0, 90, b"\xff\xd8jpeg"), (code, req["jpeg"], data))

    def test_old_server_is_no_game_picture(self):
        code, _, data, _, err = self.shot("--game")
        self.assertEqual((1, None), (code, data))
        self.assertIn("update", err)

    def test_fallback_says_why(self):
        code, _, _, out, err = self.shot(source="gdi", note="kein Bild")
        self.assertEqual(0, code)
        self.assertIn("source: gdi", out)
        self.assertIn("kein Bild", err)


if __name__ == "__main__":
    unittest.main()
