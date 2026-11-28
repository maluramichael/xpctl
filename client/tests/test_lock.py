"""usagi lock: one holder at a time, expired locks may be taken over. Run: uv run --no-project client/tests/test_lock.py"""
import sys
import time
import types
import unittest
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import xpctl  # noqa: E402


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
    return types.SimpleNamespace(**{"status": False, "minutes": 30.0, "force": False, **kw})


class LockTest(unittest.TestCase):
    def setUp(self):
        self.xp = FakeXP()
        patch = mock.patch.object(xpctl, "_sh", self.xp.sh)
        patch.start()
        self.addCleanup(patch.stop)

    def test_one_holder_then_release(self):
        self.assertEqual(0, xpctl.cmd_lock(None, args(owner="a")))
        self.assertEqual(1, xpctl.cmd_lock(None, args(owner="b")))
        self.assertEqual(0, xpctl.cmd_lock(None, args(owner="a")))  # own lock: refresh
        self.assertEqual(1, xpctl.cmd_unlock(None, args(owner="b")))
        self.assertEqual(0, xpctl.cmd_unlock(None, args(owner="a")))
        self.assertEqual(0, xpctl.cmd_lock(None, args(owner="b")))

    def test_expired_lock_is_taken_over(self):
        self.xp.owner = f"a {time.time() - 3600:.0f} 30"
        self.assertEqual(0, xpctl.cmd_lock(None, args(owner="b")))
        self.assertTrue(self.xp.owner.startswith("b "))

    def test_folder_without_owner_counts_as_busy(self):
        self.xp.owner = ""
        self.assertEqual(1, xpctl.cmd_lock(None, args(owner="b")))
        self.assertEqual(0, xpctl.cmd_unlock(None, args(owner="b", force=True)))


if __name__ == "__main__":
    unittest.main()
