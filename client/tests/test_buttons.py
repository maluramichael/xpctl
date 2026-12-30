import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
import xpctl  # noqa: E402


class Buttons(unittest.TestCase):
    def test_classes_that_press_takes(self):
        for cls in ("Button", "TNewButton", "WindowsForms10.BUTTON.app.0.33c0d9d"):
            self.assertTrue(xpctl.is_button(cls), cls)
        for cls in ("Edit", "WindowsForms10.EDIT.app.0.33c0d9d", "ToolbarWindow32"):
            self.assertFalse(xpctl.is_button(cls), cls)


if __name__ == "__main__":
    unittest.main()
