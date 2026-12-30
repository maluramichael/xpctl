"""usagi lock: one holder at a time, expired locks may be taken over. The server's own rules are in server/tests/holds.
Run: uv run --no-project client/tests/test_lock.py"""
import json
import sys
import time
import types
import unittest
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import xpctl  # noqa: E402
from fakeserver import FakeServer  # noqa: E402

HELD = {"owner": "a", "reason": "tests", "minutes": 30, "since": "2026-12-30 19:02:11", "until": "2026-12-30 19:32:11",
        "left": 1200, "local": False}
HOLD = xpctl._hold
TAKEN = {**HELD, "owner": "am-XP", "reason": "", "local": True}


class FakeXP:
    """Answers the cmd.exe lines cmd_lock/cmd_unlock send, with the lock folder as state."""

    def __init__(self):
        self.owner = None  # None: no folder, "": folder without owner.txt, else the owner.txt text

    def sh(self, sock, cmd, timeout=30):
        if cmd.startswith("mkdir"):
            if self.owner is not None:
                return 1, ""
            self.owner = ""
            return 0, ""
        if cmd.startswith("type"):
            return (0, self.owner) if self.owner else (1, "")
        if cmd.startswith("echo"):
            self.owner = cmd.split(" ", 1)[1].split(" >", 1)[0]
            return 0, ""
        if cmd.startswith("if exist") and "rmdir" in cmd:
            self.owner = None
            return 0, ""
        if cmd.startswith("if exist"):
            return (0 if self.owner is not None else 1), ""
        raise AssertionError(cmd)


def args(**kw):
    return types.SimpleNamespace(**{"status": False, "minutes": 30.0, "force": False, "reason": None, **kw})


class HoldTest(unittest.TestCase):
    """The client against the answers of the ops hold and release (v38)."""

    def cli(self, answer, *argv):
        with FakeServer() as srv:
            srv.cases = [({"op": op}, answer) for op in ("hold", "release", "click")]
            result = srv.cli(*argv)
            self.assertNotIn("run", [r["op"] for r in srv.requests])
            self.sent = srv.requests[0]
        return result

    def test_lock(self):
        rc, out, _ = self.cli({"ok": True, "held": HELD}, "lock", "a", "--minutes", "30", "--reason", "tests")
        self.assertEqual((0, "the machine belongs to a for 30 min\n"), (rc, out))
        self.assertEqual({"op": "hold", "owner": "a", "minutes": 30.0, "reason": "tests"}, self.sent)

    def test_busy_is_exit_5(self):
        busy = {"ok": False, "error": "x", "code": "busy", "held": HELD}
        rc, _, err = self.cli(busy, "lock", "b")
        self.assertEqual((5, "held by a since 19:02, until 19:32 (tests)\n"), (rc, err))
        rc, _, err = self.cli(busy, "unlock", "b")
        self.assertEqual(5, rc)
        self.assertIn("--force", err)

    def test_status_and_unlock(self):
        self.assertEqual((0, "free\n"), self.cli({"ok": True, "held": None}, "lock", "--status")[:2])
        self.assertEqual({"op": "hold"}, self.sent)
        self.assertIn("held by a", self.cli({"ok": True, "held": HELD}, "lock", "--status")[1])
        self.assertEqual((0, "the machine is free\n"), self.cli({"ok": True, "held": None}, "unlock", "a", "--force")[:2])
        self.assertEqual({"op": "release", "owner": "a", "force": True}, self.sent)

    def test_taken_back_at_the_machine(self):
        busy = {"ok": False, "error": "am XP zurückgenommen bis 19:32", "code": "busy", "held": TAKEN}
        rc, _, err = self.cli(busy, "unlock", "a", "--force")
        self.assertEqual(5, rc)
        self.assertNotIn("--force", err)
        rc, out, _ = self.cli(busy, "--json", "click", "1", "2")
        self.assertEqual(1, rc)
        self.assertEqual("busy", json.loads(out)["code"])

    def test_other_errors_are_not_busy(self):
        self.assertEqual(1, self.cli({"ok": False, "error": "minutes", "code": "bad_request"}, "lock", "a")[0])


class FolderLockTest(unittest.TestCase):
    """An older server: the folder lock through run."""

    def setUp(self):
        self.xp = FakeXP()
        for name, fake in (("_sh", self.xp.sh), ("_hold", lambda sock, req: None)):
            patch = mock.patch.object(xpctl, name, fake)
            patch.start()
            self.addCleanup(patch.stop)

    def test_unknown_op_falls_back(self):
        for answer in ({"ok": False, "error": "unbekannte op: hold"}, {"ok": False, "error": "x", "code": "unknown_op"}):
            with mock.patch.object(xpctl, "send_json"), mock.patch.object(xpctl, "recv_json", return_value=answer):
                self.assertIsNone(HOLD(None, {"op": "hold"}))

    def test_one_holder_then_release(self):
        self.assertEqual(0, xpctl.cmd_lock(None, args(owner="a")))
        self.assertEqual(5, xpctl.cmd_lock(None, args(owner="b")))
        self.assertEqual(0, xpctl.cmd_lock(None, args(owner="a")))  # own lock: refresh
        self.assertEqual(5, xpctl.cmd_unlock(None, args(owner="b")))
        self.assertEqual(0, xpctl.cmd_unlock(None, args(owner="a")))
        self.assertEqual(0, xpctl.cmd_lock(None, args(owner="b")))

    def test_expired_lock_is_taken_over(self):
        self.xp.owner = f"a {time.time() - 3600:.0f} 30"
        self.assertEqual(0, xpctl.cmd_lock(None, args(owner="b")))
        self.assertTrue(self.xp.owner.startswith("b "))

    def test_folder_without_owner_counts_as_busy(self):
        self.xp.owner = ""
        self.assertEqual(5, xpctl.cmd_lock(None, args(owner="b")))
        self.assertEqual(0, xpctl.cmd_unlock(None, args(owner="b", force=True)))


if __name__ == "__main__":
    unittest.main()
