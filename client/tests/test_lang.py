"""Every text of the client exists in English and German, and the language changes nothing but words.
Run: uv run --no-project client/tests/test_lang.py"""
from __future__ import annotations

import ast
import os
import re
import shlex
import string
import subprocess
import sys
import unittest
from pathlib import Path

CLIENT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(CLIENT))
import clihelp  # noqa: E402
import lang  # noqa: E402
import xpctl  # noqa: E402
from lang_de import DE  # noqa: E402

# ludusavi_import.py is a tool for maintainers, it is not part of the client
FILES = [f for f in sorted(CLIENT.glob("*.py")) if f.name not in ("lang.py", "lang_de.py", "ludusavi_import.py")] + sorted((CLIENT / "savegames").glob("*.py"))
SHOWN_BY = {"print", "Abort", "Lost", "SaveError", "error", "bad", "bad_usage"}     # what these get, somebody reads
GERMAN = re.compile(r"[äöüßÄÖÜ]|\b(der|die|das|und|nicht|kein|keine|ist|mit|für|auf|fehlt|auch|nur|oder|ein|eine|Datei|Dateien|"
                    r"Ordner|Befehl|gibt|statt|ohne|alle|wenn|Fehler|Verbindung|Rechner|Sicherung|Spiel|läuft|minimiert|gesperrt|belegt|frei|beendet|gestartet|gespeichert|abgelehnt)\b")
# words of the protocol and of Windows, compared and not shown
PROTOCOL = {"unbekannte op", "ohne Gruppe", "unverändert", "nicht installiert", "fehlt", "--alle", "alle"}


def called(node):
    return getattr(node.func, "id", getattr(node.func, "attr", "")) if isinstance(node, ast.Call) else ""


def literals(node, skip=("T", "N_")):
    """String constants below node, without docstrings and what goes through the table."""
    if called(node) in skip:
        for a in node.args[1:]:
            yield from literals(a, skip)
        return
    if isinstance(node, ast.Expr) and isinstance(node.value, ast.Constant):
        return
    if isinstance(node, ast.Constant) and isinstance(node.value, str):
        yield node
    for child in ast.iter_child_nodes(node):
        yield from literals(child, skip)


def fields(text):
    return sorted((spec, conv or "") for _, name, spec, conv in string.Formatter().parse(text) if name is not None)


class TableTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.trees = {f: ast.parse(f.read_text(encoding="utf-8")) for f in FILES}
        cls.used = {}
        for f, tree in cls.trees.items():
            for n in ast.walk(tree):
                if called(n) in ("T", "N_") and n.args and isinstance(n.args[0], ast.Constant):
                    cls.used.setdefault(n.args[0].value, (f"{f.name}:{n.lineno}", len(n.args) - 1))

    def test_every_text_has_a_german_version(self):
        self.assertGreater(len(self.used), 700)
        self.assertEqual({}, {t: at for t, (at, _) in self.used.items() if t not in DE}, "add it to client/lang_de.py")

    def test_the_table_has_no_leftovers(self):
        self.assertEqual([], [t for t in DE if t not in self.used])

    def test_both_languages_take_the_same_values(self):
        for text, (at, n) in self.used.items():
            if n:
                self.assertEqual(n, len(fields(text)), f"{at}: {text}")
                self.assertEqual(fields(text), fields(DE[text]), f"{at}: {text}")

    def test_no_text_goes_past_the_table(self):
        past = []
        for f, tree in self.trees.items():
            for n in ast.walk(tree):
                shown = list(n.args) if called(n) in SHOWN_BY else []
                if isinstance(n, ast.Call):
                    shown += [k.value for k in n.keywords if k.arg in ("help", "description")]
                past += [f"{f.name}:{c.lineno}: {c.value}" for a in shown for c in literals(a)
                         if re.search(r"[A-Za-z]{3,} [A-Za-z]{2,}", c.value)]
        self.assertEqual([], past, 'wrap it: T("...")')

    def test_no_german_in_the_code(self):
        found = []
        for f, tree in self.trees.items():
            pages = [n.value for n in tree.body if isinstance(n, ast.Assign) and getattr(n.targets[0], "id", "") == "AGENTS"] if f.name == "clihelp.py" else []
            ours = {id(c) for p in pages for c in ast.walk(p)}
            found += [f"{f.name}:{c.lineno}: {c.value}" for c in literals(tree)
                      if id(c) not in ours and c.value not in PROTOCOL and GERMAN.search(c.value)]
            found += [f"{f.name}: {t}" for t in self.used if GERMAN.search(t)] if f is FILES[0] else []
        self.assertEqual([], found, "English in the code, German in client/lang_de.py")


def cli(*args, **env):
    base = {k: v for k, v in os.environ.items() if not k.startswith("XPCTL_")}
    r = subprocess.run([sys.executable, str(CLIENT / "xpctl.py"), *args], env={**base, "PYTHONIOENCODING": "utf-8", **env},
                       capture_output=True, encoding="utf-8", stdin=subprocess.DEVNULL, timeout=20)
    return r.returncode, r.stdout, r.stderr


class SwitchTest(unittest.TestCase):
    def tearDown(self):
        lang.choose([], {})

    def test_help_differs_only_in_language(self):
        (rc, en, _), (rc2, de, _) = cli("--help"), cli("--help", XPCTL_LANG="de")
        self.assertEqual((0, 0), (rc, rc2))
        self.assertNotEqual(en, de)
        self.assertIn("read and filter a text file", en)
        self.assertIn("Textdatei lesen und filtern", de)
        names = set(clihelp.subparsers(xpctl.build_parser()))

        def commands(text):     # first word of both columns
            return {w for line in text.splitlines()[1:-1] for w in (line[8:20].strip(), line[54:66].strip()) if w}
        self.assertEqual(names, commands(en))
        self.assertEqual(names, commands(de))
        self.assertLessEqual(max(map(len, de.splitlines())), clihelp.WIDTH)

    def test_the_parser_is_the_same_in_both(self):
        def shape(p):
            return ([(a.dest, a.option_strings, a.nargs, a.default, list(a.choices or [])) for a in p._actions],
                    {n: shape(q) for n, (q, _) in clihelp.subparsers(p).items()})
        lang.choose(["--lang", "en"], {})
        en = shape(xpctl.build_parser())
        lang.choose(["--lang", "de"], {})
        self.assertEqual(en, shape(xpctl.build_parser()))

    def test_short_lines_fit_in_both(self):
        for group in clihelp.GROUPS.values():
            for name, (short, *_) in group.items():
                self.assertLessEqual(len(short), clihelp.SHORT, name)
                self.assertLessEqual(len(DE[short]), clihelp.SHORT, name)

    def test_agents_page_has_the_same_calls(self):
        def calls(page):
            return [shlex.split(line.split("   ")[0])[1] for line in page.splitlines() if line.startswith("  xpctl.py ")]
        self.assertEqual(calls(clihelp.AGENTS["en"]), calls(clihelp.AGENTS["de"]))
        self.assertLessEqual(len(clihelp.AGENTS["de"].splitlines()), 40)

    def test_choice(self):
        for argv, env, want in (([], {}, "en"), ([], {"XPCTL_LANG": "de"}, "de"), ([], {"XPCTL_LANG": "de_DE.UTF-8"}, "de"),
                                ([], {"XPCTL_LANG": "fr"}, "en"), (["--lang", "de", "ping"], {}, "de"),
                                (["--lang=en", "ping"], {"XPCTL_LANG": "de"}, "en"), (["-m", "usagi", "--lang", "de", "ping"], {}, "de"),
                                (["install", "--lang", "de"], {}, "en")):     # there it is the language of the installer
            lang.choose(argv, env)
            self.assertEqual(want, lang.current, (argv, env))

    def test_errors_and_exit_codes(self):
        rc, _, en = cli("ping")
        rc2, _, de = cli("--lang", "de", "ping")
        self.assertEqual((2, 2), (rc, rc2))
        self.assertIn("no host", en)
        self.assertIn("kein Host", de)
        self.assertEqual(2, cli("--lang", "fr", "ping")[0])


if __name__ == "__main__":
    unittest.main()
