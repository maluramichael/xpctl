"""Help, "did you mean" and the completion scripts, all without the XP machine.
Run: uv run --no-project client/tests/test_help.py"""
from __future__ import annotations

import contextlib
import io
import os
import shlex
import shutil
import subprocess
import sys
import unittest
from pathlib import Path
from unittest import mock

CLIENT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(CLIENT))
import clihelp  # noqa: E402
import xpctl  # noqa: E402

FIX = "add the command to GROUPS in client/clihelp.py"


def cli(*args):
    env = {k: v for k, v in os.environ.items() if not k.startswith("XPCTL_")}     # no host, no password
    env.update(PYTHONIOENCODING="utf-8")
    r = subprocess.run([sys.executable, str(CLIENT / "xpctl.py"), *args], env=env, capture_output=True, encoding="utf-8",
                       stdin=subprocess.DEVNULL, timeout=20)
    return r.returncode, r.stdout, r.stderr


class HelpTest(unittest.TestCase):
    def setUp(self):
        self.ap = xpctl.build_parser()
        self.cmds = clihelp.subparsers(self.ap)

    def test_overview_fits_on_40_lines_and_describes_every_command(self):
        rc, out, _ = cli("--help")
        self.assertEqual(0, rc)
        lines = out.splitlines()
        self.assertLessEqual(len(lines), 40)
        self.assertLessEqual(max(map(len, lines)), clihelp.WIDTH)
        listed = [n for c in clihelp.GROUPS.values() for n in c]
        self.assertEqual(sorted(self.cmds), sorted(listed), FIX)
        for c in clihelp.GROUPS.values():
            for name, (short, *_) in c.items():
                self.assertTrue(0 < len(short) <= clihelp.SHORT, name)
                self.assertIn(f"{name:<12}{short}", out)
        self.assertEqual((out, 0), cli("help")[1::-1])

    def test_narrow_terminal_still_names_every_command(self):
        out = clihelp.overview(self.ap, 80)
        self.assertLessEqual(max(map(len, out.splitlines()[1:-1])), 80)
        self.assertEqual(set(), set(self.cmds) - set(out.split()))

    def test_every_command_and_action_has_a_description_and_two_examples(self):
        for name, (p, text) in self.cmds.items():
            self.assertTrue(text.strip(), name)
            self.assertEqual(3, len(clihelp.entry(name)), name)
            page = p.format_help()
            for example in clihelp.entry(name)[1:]:
                self.assertIn(f"  xpctl.py {example}\n", page)
            for action, (_, about) in clihelp.subparsers(p).items():
                self.assertTrue(about.strip(), f"{name} {action}")

    def test_examples_are_valid_calls(self):
        for name in self.cmds:
            for example in clihelp.entry(name)[1:]:
                words = shlex.split(example)
                self.assertEqual(example.count("\\"), "".join(words).count("\\"), f"quote the path: {example}")
                self.assertEqual(name, self.ap.parse_args(words).cmd, example)

    def test_a_command_without_an_entry_still_shows_up(self):
        with mock.patch.dict(clihelp.GROUPS["basics"]):
            del clihelp.GROUPS["basics"]["ping"]
            self.assertIn("new     ping", clihelp.overview(self.ap))

    def test_help_topics(self):
        self.assertIn("usage: xpctl.py lnk make", cli("help", "lnk", "make")[1])
        self.assertIn("sync ", cli("help", "files")[1])
        for topic in clihelp.topics(self.ap):
            self.assertTrue(clihelp.help_text(self.ap, [topic]), topic)
        rc, _, err = cli("help", "lnk", "mak")
        self.assertEqual(2, rc)
        self.assertIn("Did you mean make?", err)

    def test_agents_page(self):
        rc, out, _ = cli("help", "agents")
        self.assertEqual(0, rc)
        self.assertLessEqual(len(out.splitlines()), 40)
        for line in out.splitlines():
            if line.startswith("  xpctl.py "):
                call = shlex.split(line.split("   ")[0])[1:]
                self.assertEqual(call[0], self.ap.parse_args(call).cmd, line)


class DidYouMeanTest(unittest.TestCase):
    def check(self, args, *texts):
        err = io.StringIO()
        with contextlib.redirect_stderr(err), self.assertRaises(SystemExit) as e:
            xpctl.build_parser().parse_args(args)
        self.assertEqual(2, e.exception.code)
        for t in texts:
            self.assertIn(t, err.getvalue())
        return err.getvalue()

    def test_command_action_choice_and_option(self):
        err = self.check(["screenshot"], "Did you mean shot")
        self.assertLessEqual(len(err.splitlines()), 2)
        self.check(["lnk", "mkae"], "usage: xpctl.py lnk ", "Did you mean make?", "launcher")
        self.check(["lnk", "list"], "'list' does not exist. Possible: show, make, launcher, icon, style")
        self.check(["driver", "lst"], "Did you mean list?")
        self.check(["ls", "x", "--patern", "y"], "usage: xpctl.py ls ", "Did you mean --pattern?")
        self.check(["lnk", "make", "a", "b", "--ico", "c", "--folde", "d", "--nogroup"], "Did you mean --no-group?")

    def test_global_option_after_the_command(self):
        self.check(["ping", "--host=xp"], "--host belongs before the command")

    def test_options_of_the_remote_program_are_left_alone(self):
        args = xpctl.build_parser().parse_args(["start", "a.exe", "--host", "x", "-windwo"])
        self.assertEqual(["--host", "x", "-windwo"], args.args)


# Stand-ins for the zsh completion system: print what _xpctl hands over.
ZSH = """compdef() { : }
_describe() { print -rl -- "${(@P)4}" }
_files() { print -r -- FILES }
"""


class CompletionTest(unittest.TestCase):
    def complete(self, shell, *words):
        """The words offered for the last one, 'FILES' if the shell should offer file names."""
        script = clihelp.completion(xpctl.build_parser(), shell)
        line = " ".join(shlex.quote(w) for w in ("xpctl.py", *words))
        if shell == "zsh":
            script = f"{ZSH}{script}\nwords=({line}); CURRENT=$#words; _xpctl"
        else:
            script += f"\nCOMP_WORDS=({line}); COMP_CWORD={len(words)}; _xpctl; printf '%s\\n' \"${{COMPREPLY[@]-FILES}}\""
        r = subprocess.run([shell, *(["-f"] if shell == "zsh" else ["--norc"])], input=script, capture_output=True,
                           encoding="utf-8", timeout=20)
        self.assertEqual((0, ""), (r.returncode, r.stderr))
        return [x.split(":")[0] if shell == "zsh" else x for x in r.stdout.splitlines()]

    def offers(self, shell):
        cmds = clihelp.subparsers(xpctl.build_parser())
        self.assertEqual(sorted(cmds), sorted(self.complete(shell, "")))
        self.assertEqual(sorted(cmds), sorted(self.complete(shell, "--host", "ping", "")))
        self.assertIn("--read-timeout", self.complete(shell, "--"))
        self.assertEqual(["show", "make", "launcher", "icon", "style"], self.complete(shell, "lnk", ""))
        self.assertIn("--no-group", self.complete(shell, "lnk", "make", "Name", "--"))
        self.assertEqual({"--help", "--dry-run", "--exclude", "--delete", "--json"}, set(self.complete(shell, "sync", "a", "--")))
        self.assertEqual(["normal", "max", "min"], self.complete(shell, "lnk", "style", "Name", ""))
        self.assertEqual(["auto", "inno", "nsis", "msi"], self.complete(shell, "install", "--kind", ""))
        self.assertIn("agents", self.complete(shell, "help", ""))
        self.assertIn("--json", self.complete(shell, "sysinfo", ""))
        self.assertEqual(["FILES"], self.complete(shell, "put", ""))
        self.assertEqual(["FILES"], self.complete(shell, "start", "a.exe", "--"))
        self.assertEqual(["FILES"], self.complete(shell, "shot", "--out", ""))

    @unittest.skipUnless(shutil.which("zsh"), "no zsh")
    def test_zsh(self):
        self.offers("zsh")

    @unittest.skipUnless(shutil.which("bash") and os.name == "posix", "no bash")
    def test_bash(self):
        self.offers("bash")
        self.assertEqual({"ping", "put", "ps", "pesec", "press", "programs", "productkey"}, set(self.complete("bash", "p")))


if __name__ == "__main__":
    unittest.main()
