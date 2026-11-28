"""client/ludusavi_import.py: Ludusavi-Pfade auf XP übersetzen und nie einen Spielordner als Spielstand nehmen."""
from __future__ import annotations

import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from ludusavi_import import check, distinct, entries_for, save_paths, translate  # noqa: E402

SHELL = {"personal": r"C:\Docs\My Documents", "appdata": r"C:\Docs\Application Data"}


def fake_ls(tree: dict[str, list[str] | None]):
    """tree: Ordner -> relative Dateien, None = Datei."""
    def ls(path):
        for k, v in tree.items():
            if k.lower() == path.lower():
                return ("file",) if v is None else ("dir", v)
        return None
    return ls


def game(paths, root=r"C:\Games\X"):
    return {"id": "x", "title": "X", "exe": "x.exe", "root": root, "processes": ["x.exe"], "paths": paths}


class TranslateTest(unittest.TestCase):
    def test_placeholders(self):
        self.assertEqual(translate("<base>/Save"), (r"{install}\Save", None))
        self.assertEqual(translate("<winDocuments>/GTA3 User Files/GTA3sf*.b"), (r"{personal}\GTA3 User Files", "GTA3sf*.b"))
        self.assertEqual(translate("<base>/Save/<storeUserId>"), (r"{install}\Save", None))

    def test_never_whole_folders_or_vista(self):
        for p in ("<base>/*.sav", "<base>", "<winDocuments>", "<home>/Saved Games/Diablo II", "<root>/x",
                  "<base>/*/save", "<base>/profiles/[profile number]/*.gciisave"):
            self.assertIsNone(translate(p), p)
        self.assertIsNone(translate("<winDocuments>/x", dos=True))

    def test_save_paths_only_saves_for_windows_or_dos(self):
        e = {"files": {"<base>/Save": {"tags": ["save"], "when": [{"os": "windows"}]},
                       "<base>/Mac": {"tags": ["save"], "when": [{"os": "mac"}]},
                       "<base>/steam": {"tags": ["save"], "when": [{"store": "steam"}]},
                       "<base>/SAVES/game*.sav": {"tags": ["save"], "when": [{"os": "dos"}]},
                       "<base>/SAVES/*.cfg": {"tags": ["config"]},
                       "<base>/cfg": {"tags": ["config"]}}}
        self.assertEqual(save_paths(e), [(r"{install}\Save", ()), (r"{install}\SAVES", ("*.cfg", "game*.sav"))])


class CheckTest(unittest.TestCase):
    def test_glob_folder_only_if_it_holds_nothing_else(self):
        g = game([(r"{install}\id1", ("s*.sav",)), (r"{install}\SAVES", ("game*.sav",))])
        keep, dropped = check(g, fake_ls({r"C:\Games\X\id1": ["s0.sav", "pak0.pak"],
                                          r"C:\Games\X\SAVES": ["game0000.sav"]}), SHELL)
        self.assertEqual(keep, [(r"{install}\SAVES", 1)])
        self.assertIn("id1", dropped[0])

    def test_game_files_files_and_install_root_are_dropped(self):
        g = game([(r"{install}\TNT", ()), (r"{install}\save", ()), (r"{install}\Game.dat", ()),
                  (r"{install}\..", ()), (r"{personal}\X\Saves", ())])
        keep, dropped = check(g, fake_ls({r"C:\Games\X\TNT": ["DOOM2.EXE", "TNT.WAD"],
                                          r"C:\Games\X\save": ["GAME01.PAK"],          # Sacred: pak im save-Ordner
                                          r"C:\Games\X\Game.dat": None}), SHELL)
        self.assertEqual(keep, [(r"{install}\save", 1), (r"{personal}\X\Saves", 0)])
        self.assertEqual(len(dropped), 3)

    def test_missing_glob_folder_counts_only_if_named_after_saves(self):
        g = game([(r"{install}\data\games", ("game*",)), (r"{install}\Saves", ("game*.bin",))])
        keep, _ = check(g, fake_ls({}), SHELL)
        self.assertEqual(keep, [(r"{install}\Saves", 0)])

    def test_install_root_never(self):
        g = game([(r"{install}", ())])
        self.assertEqual(check(g, fake_ls({r"C:\Games\X": ["x.sav"]}), SHELL)[0], [])


class EntriesTest(unittest.TestCase):
    def test_several_folders_get_short_distinct_ids(self):
        g = game([])
        g["id"], g["title"] = "sid-meier-s-civilization-iv", "Civ IV"
        folders = [(r"{personal}\My Games\Civ4\Saves", 3), (r"{personal}\My Games\Beyond the Sword\Saves", 0)]
        self.assertEqual(distinct([f for f, _ in folders]), ["Civ4", "Beyond the Sword"])
        es = entries_for(g, folders, "ludusavi-manifest abc", "usagi 2026-11-28")
        self.assertEqual([e["id"] for e in es], ["sid-meier-s-civilization-civ4", "sid-meier-s-civilization-beyond-the-sword"])
        self.assertEqual(es[0]["checked"], "usagi 2026-11-28")
        self.assertNotIn("checked", es[1])
        self.assertTrue(all(len(e["id"]) <= 48 for e in es))


if __name__ == "__main__":
    unittest.main()
