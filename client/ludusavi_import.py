"""Speicherorte aus dem Ludusavi-Manifest in client/save-locations.json übernehmen.

Das Manifest (github.com/mtkennerly/ludusavi-manifest, data/manifest.yaml, Daten aus PCGamingWiki) liefert
pro Spiel Pfade mit Platzhaltern. Übernommen werden Pfade mit Tag ``save`` für Windows (bei GOG-DOSBox-Spielen
auch DOS, dann nur im Installordner), die sich auf XP übersetzen lassen. Die Sicherung von xpserver kennt nur
ganze Ordner, deshalb:

- Ordner werden so übernommen, wie sie im Manifest stehen.
- Ein Glob (``<base>/Saves/GAME*.BIN``) wird zum Ordner davor, aber nur, wenn darin ausschließlich Dateien
  liegen, die zu einem Muster des Manifests für diesen Ordner passen (auf dem XP-Rechner geprüft). Gibt es den
  Ordner noch nicht, zählt er nur, wenn er nach Spielständen heißt (``save`` im Namen). So wird nie ein Ordner
  voller Spieldaten gezippt (``<base>/id1/s*.sav`` bei Quake liegt neben den pak-Dateien).
- Ein Store-Konto (``<storeUserId>``) wird zum Ordner davor.
- Nie: der Installordner selbst oder ein Ordner darüber, ein ganzer Benutzerordner, Vista-Pfade (Saved Games,
  AppData), andere Platzhalter. Einzelne Dateien (``<base>/Game.dat``) stehen nur im Bericht.
- Hat ein Spiel mehrere Ordner (Medal of Honor: main, mainta, maintt), wird jeder ein eigener Eintrag, weil
  ein Eintrag nur seinen ersten vorhandenen Ordner sichert.

Welche Spiele installiert sind, kommt aus ``xpctl games --json`` (Icon, Exe, Installordner). Mit ``--probe``
wird jeder Kandidat per ``ls`` auf dem XP-Rechner geprüft.

    xpctl.py games --json games.json
    uv run --no-project --with pyyaml python client/ludusavi_import.py MANIFEST games.json --commit SHA --probe --write

Handgepflegte Einträge (ohne ``source``) bleiben unverändert, erzeugte (``source`` beginnt mit ``ludusavi``)
werden bei jedem Lauf neu geschrieben.
"""
from __future__ import annotations

import argparse
import datetime
import fnmatch
import json
import ntpath
import os
import re
import sys
import unicodedata
from pathlib import Path

HERE = Path(__file__).resolve().parent
DB_PATH = HERE / "save-locations.json"
VERSIONS_PATH = HERE / "game-versions.json"

# Ludusavi-Platzhalter -> Platzhalter von xpserver (Ops/SaveBackup.cs)
PLACEHOLDERS = {
    "<base>": "{install}",
    "<winAppData>": "{appdata}",
    "<winLocalAppData>": "{local_appdata}",
    "<winDocuments>": "{personal}",
    "<winProgramData>": "{common_appdata}",
    "<winPublic>": "{common_documents}",
    "<winDir>": "{windows}",
    "<home>": "{profile}",
}
# Vista-Ordner unter <home>, die es auf XP nicht gibt
VISTA_HOME = ("saved games", "appdata", "documents", "music", "pictures", "videos", "desktop", "downloads")

# Endungen, die in einem Spielstand-Ordner nichts verloren haben: Programme und Spieldaten-Archive. Liegt so
# etwas im Ordner, ist es ein Spielordner (Final Doom: <base>/TNT mit DOOM2.EXE und TNT.WAD), kein Spielstand.
# Archive zählen nicht, wenn der Ordner nach Spielständen heißt (Sacred speichert als save\GAME01.PAK).
PROGRAMS = {"exe", "dll", "com", "bat"}
GAME_DATA = {"wad", "pak", "pk3", "pk4", "grp", "vpk", "big", "mix", "mpq", "bik"}

SHARED_EXES = {"dosbox.exe"}

# Icons ohne Spielstände oder keine Spiele
SKIP_ICON_FOLDERS = {"Tools", "Desktop"}
SKIP_ICON_NAMES = {"Start BF2Hub", "Launch Battlefield 2 with BF2Hub", "BF2 jetzt online spielen!",
                   "BF2 SF jetzt online spielen!", "Update"}

# Icon-Name -> Titel im Manifest, wo der Name nicht von selbst passt (deutsche Namen, andere Schreibung,
# Add-ons im selben Ordner wie das Hauptspiel)
ALIASES = {
    "Alarmstufe Rot 2": "Command & Conquer: Red Alert 2",
    "Aufstieg des Hexenkönigs": "The Lord of the Rings: The Battle for Middle-earth II: The Rise of the Witch-king",
    "Die Schlacht um Mittelerde": "The Lord of the Rings: The Battle for Middle-earth",
    "Die Schlacht um Mittelerde II": "The Lord of the Rings: The Battle for Middle-earth II",
    "Emperor - Schlacht um Dune": "Emperor: Battle for Dune",
    "Operation Tiberian Sun": "Command & Conquer: Tiberian Sun",
    "WAR OF THE RING DER RINGKRIEG": "The Lord of the Rings: War of the Ring",
    "The Nations Gold": "The Nations",
    "Patrician 3": "Patrician III",
    "Industry Giant 2": "Industry Giant II",
    "Caesar 3": "Caesar III",
    "Pharaoh Gold": "Pharaoh",
    "Zeus and Poseidon": "Zeus: Master of Olympus",
    "Play UT2004": "Unreal Tournament 2004",
    "TmNations": "TrackMania Nations",
    "The Guild Gold (German)": "Europa 1400: The Guild",
    "The Guild Gold (TnL)": "Europa 1400: The Guild",
    "Sacred Gold": "Sacred",
    "Sacred 2 Gold": "Sacred 2: Fallen Angel",
    "Gothic 2 Gold": "Gothic II",
    "Neverwinter Nights Diamond Edition": "Neverwinter Nights",
    "Neverwinter Nights 2 Complete": "Neverwinter Nights 2",
    "Deus Ex GOTY": "Deus Ex",
    "Painkiller Black": "Painkiller",
    "Diggles The Myth of Fenris": "Diggles: The Myth of Fenris",
    "Battlefield 2 Special Forces": "Battlefield 2",
    "Baldur's Gate - The Original Saga (German)": "Baldur's Gate",
    "Medal of Honor - Allied Assault War Chest": "Medal of Honor: Allied Assault",
    "Medal of Honor - Spearhead": "Medal of Honor: Allied Assault",
    "Medal of Honor - Breakthrough": "Medal of Honor: Allied Assault",
    "Doom 3 - Resurrection of Evil": "Doom 3",
    "Civilization IV": "Sid Meier's Civilization IV",
    "Civilization IV - Warlords": "Sid Meier's Civilization IV: Warlords",
    "Civilization IV - Beyond the Sword": "Sid Meier's Civilization IV: Beyond the Sword",
    "Civilization IV - Colonization": "Sid Meier's Civilization IV: Colonization",
    "Warcraft III": "Warcraft III: Reign of Chaos",
    "Warcraft III - Frozen Throne": "Warcraft III: Reign of Chaos",
    "StarCraft - Brood War": "StarCraft",
    "Hitman Codename 47": "Hitman: Codename 47",
    "Hitman 2 Silent Assassin": "Hitman 2: Silent Assassin",
    "Star Wars - Knights of the Old Republic": "Star Wars: Knights of the Old Republic",
    "Star Wars - Knights of the Old Republic II": "Star Wars: Knights of the Old Republic II - The Sith Lords",
    "Abe's Oddysee": "Oddworld: Abe's Oddysee",
    "Screamer 4x4 (German)": "Screamer 4x4",
    "Pro Pinball - Timeshock! (Windows)": "Pro Pinball: Timeshock!",
    "Anno 1503 AD": "Anno 1503: The New World",
    "Anno 1701 AD": "Anno 1701",
    "Anno 1701 - The Sunken Dragon": "Anno 1701: The Sunken Dragon",
    "Emperor - Rise of the Middle Kingdom": "Emperor: Rise of the Middle Kingdom",
    "RollerCoaster Tycoon 3 - Complete Edition": "RollerCoaster Tycoon 3: Complete Edition",
    "Star Wars Jedi Knight - Jedi Academy": "Star Wars: Jedi Knight - Jedi Academy",
    "Star Wars Jedi Knight - Jedi Academy (Multiplayer)": "Star Wars: Jedi Knight - Jedi Academy",
    "Thief Gold": "Thief: The Dark Project",
    "Thief 2 - The Metal Age": "Thief II: The Metal Age",
    "Age of Empires II": "Age of Empires II: The Age of Kings",
    "The Conquerors": "Age of Empires II: The Age of Kings",
    "GTA III": "Grand Theft Auto III",
    "GTA Vice City": "Grand Theft Auto: Vice City",
    "GTA San Andreas": "Grand Theft Auto: San Andreas",
    "Earth 2150 - Escape from the Blue Planet": "Earth 2150",
    "Earth 2150 - Lost Souls": "Earth 2150",
    "Earth 2150 - The Moon Project": "Earth 2150",
    "Ground Control - Dark Conspiracy": "Ground Control",
    "Ground Control II": "Ground Control II: Operation Exodus",
    "Quake - Dissolution of Eternity": "Quake",
    "Quake - Scourge of Armagon": "Quake",
    "Quake III Team Arena": "Quake III Arena",
    "Quake IV": "Quake 4",
    "Unreal Gold": "Unreal",
    "Port Royale": "Port Royale: Gold, Power and Pirates",
    "Aliens vs Predator Classic 2000": "Aliens versus Predator",
    "Sauerbraten": "Cube 2: Sauerbraten",
    "Shadow Warrior": "Shadow Warrior (1997)",
    "The Settlers 2 GOLD": "The Settlers II: Veni, Vidi, Vici",
    "Diablo II - Lord of Destruction": "Diablo II",
    "NFS Underground": "Need for Speed: Underground",
    "Pizza Connection": "Pizza Tycoon",                        # gleiche GOG-Id
}

# Ordner statt denen des Manifests, wo es sie nicht genau genug kennt oder sie auf usagi anders heißen. Nur, was
# es dort wirklich gibt (vom Spiel selbst angelegt).
# - Black & White: <base>/Profiles/<storeUserId>, der Profilname steht auf usagi kodiert als _M_i_c_h_a_e_l;
#   Profiles selbst enthält Backup\ (Programmdateien des Patchers).
# - Schlacht um Mittelerde: deutsche Fassung, das Manifest kennt nur "My Battle for Middle-earth Files".
# - Civ IV Colonization: der Ordner heißt Civ4Colonization, nicht "Civilization IV Colonization".
OVERRIDES = {
    "Black & White": [(r"{install}\Profiles\_M_i_c_h_a_e_l", ())],
    "The Lord of the Rings: The Battle for Middle-earth": [(r"{appdata}\Meine Die Schlacht um Mittelerde-Dateien", ())],
    "Sid Meier's Civilization IV: Colonization": [(r"{personal}\My Games\Civ4Colonization\Saves", ())],
}

# Handgepflegte Spiele (eigene Python-Klasse in client/savegames): Manifest-Titel, die der Importer auslässt
MANUAL_TITLES = {"Diablo II", "Need for Speed: Underground"}


def norm(s: str) -> str:
    s = unicodedata.normalize("NFKD", s).encode("ascii", "ignore").decode()
    s = s.lower().replace("&", " and ")
    s = re.sub(r"[^a-z0-9]+", " ", s)
    s = re.sub(r"\b(the|a|an)\b", " ", s)
    return " ".join(s.split())


def slug(title: str) -> str:
    s = unicodedata.normalize("NFKD", title).encode("ascii", "ignore").decode().lower()
    return re.sub(r"[^a-z0-9]+", "-", s).strip("-")


def translate(path: str, dos: bool = False):
    """Ludusavi-Pfad -> (Ordner für xpserver, Dateimuster oder None); None, wenn nicht übertragbar.

    Ordner mit Backslashes und {platzhalter}. Steht im letzten Teil ein Glob, ist der Ordner der Teil davor und
    das Muster der letzte Teil; Globs weiter vorn sind nicht übertragbar. <storeUserId> kürzt auf den Ordner davor.
    """
    parts = path.split("/")
    if "<storeUserId>" in parts:
        parts = parts[:parts.index("<storeUserId>")]
    pattern = None
    if parts and any(c in parts[-1] for c in "*?"):
        pattern = parts.pop()
    if any(c in seg for seg in parts for c in "*?[]{}"):
        return None
    if pattern is not None and any(c in pattern for c in "[]{}<>"):
        return None
    head, rest = parts[0], parts[1:]
    if head not in PLACEHOLDERS or (dos and head != "<base>"):
        return None
    if head == "<home>" and rest and rest[0].lower() in VISTA_HOME:
        return None
    if not rest and head != "<base>":
        return None                                           # ganzer Benutzerordner: nie
    if any("<" in seg or ">" in seg for seg in rest):
        return None
    folder = "\\".join([PLACEHOLDERS[head]] + rest)
    if folder == "{install}":
        return None                                           # ganzer Installordner: nie
    return folder, pattern


def save_paths(entry: dict) -> list[tuple[str, tuple[str, ...]]]:
    """Spielstand-Ordner eines Manifest-Eintrags in Manifest-Reihenfolge: (Ordner, Muster).

    Muster leer: ganzer Ordner. Sonst alle Muster des Manifests für diesen Ordner (Spielstand und Einstellungen),
    gegen die der Ordnerinhalt geprüft wird.
    """
    folders: list[str] = []
    patterns: dict[str, set[str]] = {}
    whole: set[str] = set()
    allpat: dict[str, set[str]] = {}
    for path, info in (entry.get("files") or {}).items():
        info = info or {}
        for w in (info.get("when") or [{}]):
            if w.get("os") not in (None, "windows", "dos") or w.get("store") not in (None, "gog"):
                continue
            t = translate(path, dos=w.get("os") == "dos")
            if not t:
                continue
            folder, pat = t
            key = folder.lower()
            if pat:
                allpat.setdefault(key, set()).add(pat.lower())
            if "save" not in (info.get("tags") or []):
                continue
            if key not in {f.lower() for f in folders}:
                folders.append(folder)
            if pat:
                patterns.setdefault(key, set()).add(pat.lower())
            else:
                whole.add(key)
            break
    out = []
    for f in folders:
        k = f.lower()
        out.append((f, () if k in whole else tuple(sorted(allpat.get(k, set())))))
    return out


def looks_like_file(folder: str) -> bool:
    last = folder.rsplit("\\", 1)[-1]
    return bool(re.search(r"\.[A-Za-z0-9]{1,4}$", last))


class Manifest:
    def __init__(self, data: dict):
        self.data = data
        self.by_norm: dict[str, str] = {}
        self.by_gog: dict[str, str] = {}
        for title, e in data.items():
            if not isinstance(e, dict):
                continue
            self.by_norm.setdefault(norm(title), title)
            gid = (e.get("gog") or {}).get("id")
            if gid:
                self.by_gog.setdefault(str(gid), title)

    def find(self, names: list[str], gog_ids: list[str]) -> str | None:
        """names[0] ist der Icon-Name, er zählt zuerst; danach GOG-Id, zuletzt die übrigen Namen (aus der
        Versionsdatenbank, die bei geteilten Exes wie DOSBox.exe auch danebenliegen kann)."""
        def by_name(n):
            if n in ALIASES and ALIASES[n] in self.data:
                return ALIASES[n]
            return self.by_norm.get(norm(n))
        first = by_name(names[0]) if names else None
        if first and save_paths(self.data[first]):
            return first
        for g in gog_ids:                                     # Space Colony HD: Eintrag ohne Pfade, GOG-Id hat sie
            if g in self.by_gog and save_paths(self.data[self.by_gog[g]]):
                return self.by_gog[g]
        for n in names[1:]:
            t = by_name(n)
            if t and save_paths(self.data[t]):
                return t
        return first or next((t for t in map(by_name, names[1:]) if t), None)


def icon_name(n: str) -> str:
    return re.sub(r"[™®]", "", n).strip()


def expand(folder: str, install: str, shell: dict[str, str]) -> str:
    p = folder.replace("{install}", install)
    for k, v in shell.items():
        p = p.replace("{" + k + "}", v)
    return p


def build(manifest: Manifest, icons: list[dict], versions: list[dict]):
    """Spiele aus den Icons zuordnen: (Spiele nach Manifest-Titel, Bericht)."""
    gog_by_md5: dict[str, set[str]] = {}
    for v in versions:
        if v.get("gog_id") and v.get("md5"):
            gog_by_md5.setdefault(v["md5"].lower(), set()).add(str(v["gog_id"]))
    games: dict[str, dict] = {}
    report = {"kein_treffer": [], "keine_pfade": [], "handgepflegt": []}
    for ic in icons:
        name = icon_name(ic["name"])
        root = (ic.get("root") or "").rstrip("\\")
        if ic.get("folder") in SKIP_ICON_FOLDERS or name in SKIP_ICON_NAMES or not root or not ic.get("exe"):
            continue
        # DOSBox.exe teilen sich viele GOG-Spiele (gleiche md5, Versionsdatenbank rät dann daneben, z. B. Pro
        # Pinball als Pizza Connection): dort zählt nur der Icon-Name
        shared = ic["exe"].rsplit("\\", 1)[-1].lower() in SHARED_EXES
        names = [name] + ([ic["db"]["game"]] if ic.get("db") and ic["db"].get("game") and not shared else [])
        md5 = ((ic.get("exe_info") or {}).get("md5") or "").lower()
        gog = set() if shared else gog_by_md5.get(md5, set())
        title = manifest.find(names, sorted(gog) if len(gog) == 1 else [])
        if title is None:
            report["kein_treffer"].append(name)
            continue
        if title in MANUAL_TITLES:
            report["handgepflegt"].append(name)
            continue
        paths = OVERRIDES.get(title) or save_paths(manifest.data[title])
        if not paths:
            report["keine_pfade"].append(f"{name} ({title})")
            continue
        exe_full = ic["exe"]
        exe = exe_full[len(root) + 1:] if exe_full.lower().startswith(root.lower() + "\\") else exe_full.rsplit("\\", 1)[-1]
        g = games.setdefault((title, root.lower()), {"title": title, "id": slug(title), "exe": exe, "root": root,
                                     "processes": [], "paths": paths, "icons": []})
        g["icons"].append(name)
        proc = exe_full.rsplit("\\", 1)[-1]
        if proc.lower() not in {p.lower() for p in g["processes"]}:
            g["processes"].append(proc)
    # Ein Titel in mehreren Installordnern (Earth 2150, Lost Souls, The Moon Project): eigene Einträge, der
    # kürzeste Ordner behält die Id, die anderen bekommen den Ordnernamen ohne die Wörter des Titels dazu
    by_title: dict[str, list[dict]] = {}
    for g in games.values():
        by_title.setdefault(g["title"], []).append(g)
    for gs in by_title.values():
        if len(gs) < 2:
            continue
        gs.sort(key=lambda g: len(g["root"]))
        for g in gs[1:]:
            base = g["root"].rsplit("\\", 1)[-1]
            own = set(g["id"].split("-"))
            suf = "-".join(w for w in slug(base).split("-") if w not in own) or slug(base)
            g["id"], g["title"] = f"{cut(g['id'], 24)}-{cut(suf, 23)}", f"{g['title']} ({base})"
    return games, report


def check(g: dict, ls, shell: dict[str, str]):
    """Kandidaten eines Spiels auf dem Zielrechner prüfen.

    ls(pfad) -> None (fehlt) | ("file",) | ("dir", [relative Dateinamen]). Liefert (Ordner, verworfen):
    Ordner als Liste von (Kandidat, Zahl der Dateien oder 0), verworfen mit Grund.
    """
    keep, dropped = [], []
    root = g["root"].lower()
    for folder, pats in g["paths"]:
        if "screenshot" in folder.rsplit("\\", 1)[-1].lower():
            dropped.append(f"{folder} (Screenshots, kein Spielstand)")
            continue
        full = ntpath.normpath(expand(folder, g["root"], shell))
        fl = full.lower().rstrip("\\")
        if root == fl or root.startswith(fl + "\\"):
            dropped.append(f"{folder} (Installordner oder darüber)")
            continue
        r = ls(full)
        if r is None:
            if looks_like_file(folder):
                dropped.append(f"{folder} (Datei)")
            elif pats and folder.startswith("{install}") and "save" not in folder.rsplit("\\", 1)[-1].lower():
                dropped.append(f"{folder}\\{'|'.join(pats)} (Muster, Ordner fehlt noch)")
            else:
                keep.append((folder, 0))
            continue
        if r[0] == "file":
            dropped.append(f"{folder} (Datei)")
            continue
        names = r[1]
        bad = PROGRAMS if "save" in folder.rsplit("\\", 1)[-1].lower() else PROGRAMS | GAME_DATA
        game = [n for n in names if n.rsplit(".", 1)[-1].lower() in bad]
        if game:
            dropped.append(f"{folder} (enthält Spieldateien, z. B. {game[0]})")
            continue
        if pats and folder.startswith("{install}"):          # im Benutzerprofil liegen keine Spieldaten
            other = [n for n in names if not any(fnmatch.fnmatch(n.rsplit("\\", 1)[-1].lower(), p) for p in pats)]
            if other:
                dropped.append(f"{folder}\\{'|'.join(pats)} (Ordner enthält auch {other[0]})")
                continue
        keep.append((folder, len(names)))
    # Ordner in einem anderen behaltenen Ordner fallen weg (der äußere sichert sie mit)
    out = []
    for f, n in keep:
        fl = f.lower()
        if any(fl.startswith(o.lower() + "\\") for o, _ in keep if o.lower() != fl):
            continue
        out.append((f, n))
    return out, dropped


def cut(s: str, n: int) -> str:
    """Slug auf höchstens n Zeichen, an einem Bindestrich gekürzt."""
    if len(s) <= n:
        return s
    s = s[:n + 1]
    return s[:s.rfind("-")] if "-" in s else s[:n]


def distinct(folders: list[str]) -> list[str]:
    """Die Teile der Ordner, in denen sie sich unterscheiden (gemeinsamer Anfang und gemeinsames Ende weg)."""
    segs = [f.split("\\")[1:] for f in folders]
    while all(len(x) > 1 for x in segs) and len({x[0].lower() for x in segs}) == 1:
        segs = [x[1:] for x in segs]
    while all(len(x) > 1 for x in segs) and len({x[-1].lower() for x in segs}) == 1:
        segs = [x[:-1] for x in segs]
    return ["\\".join(x) for x in segs]


def collisions(entries: list[dict], shell: dict[str, str]) -> list[str]:
    """Paare von Einträgen, deren Ordner gleich sind oder einer im anderen liegt.

    Restore macht den Ordner genau gleich dem Zip und löscht alles andere: ein Ordner im Ordner eines anderen
    Eintrags würde von dessen Restore mit überschrieben. reg:-Kandidaten (handgepflegt) zählen nicht.
    """
    dirs = []
    for e in entries:
        for c in e["saves"]:
            if c.startswith("reg:") or not e.get("install") or "|" in e["install"][0]:
                continue
            dirs.append((e["id"], ntpath.normpath(expand(c, e["install"][0], shell)).lower()))
    out = []
    for i, (a, da) in enumerate(dirs):
        for b, db_ in dirs[i + 1:]:
            if a != b and (da == db_ or da.startswith(db_ + "\\") or db_.startswith(da + "\\")):
                out.append(f"{a} <-> {b}: {da} / {db_}")
    return out


def manual_entries() -> list[dict]:
    db = json.loads(DB_PATH.read_text(encoding="utf-8"))
    return [e for e in db["games"] if not str(e.get("source", "")).startswith("ludusavi")]


def entries_for(g: dict, folders, source: str, checked: str | None) -> list[dict]:
    """Ein Eintrag pro Ordner; bei mehreren Ordnern hängt der unterscheidende Teil an Id und Titel.

    Ids bleiben kurz (höchstens 48 Zeichen): Zielordner und Zip-Name enthalten sie je einmal, XP hat 260.
    """
    out = []
    parts = distinct([f for f, _ in folders]) if len(folders) > 1 else [""]
    for (f, n), part in zip(folders, parts):
        gid, title = cut(g["id"], 48), g["title"]
        if part:
            own = set(g["id"].split("-"))                     # Wörter aus dem Titel bringen nichts
            suf = "-".join(w for w in slug(part).split("-") if w not in own) or slug(part)
            gid, title = f"{cut(g['id'], 24)}-{cut(suf, 23)}", f"{title} ({part})"
            while gid in {e["id"] for e in out}:
                gid += "-2"
        e = {"id": gid, "title": title, "exe": g["exe"], "processes": g["processes"],
             "install": [g["root"]], "saves": [f], "source": source}
        if checked and n:
            e["checked"] = checked
        out.append(e)
    return out


def merge(db: dict, entries: list[dict], stand: str) -> dict:
    """Handgepflegte Einträge behalten, erzeugte ersetzen.

    Die Id ist der Name der Zips auf dem Ziel: Gab es für denselben Installordner und Spielstand-Ordner schon einen
    erzeugten Eintrag, behält der neue dessen Id und Titel (sonst fände Restore die alten Zips nicht mehr, wenn
    ein späteres Manifest einem Spiel einen zweiten Ordner gibt und der Suffix dazukommt).
    """
    manual = [e for e in db["games"] if not str(e.get("source", "")).startswith("ludusavi")]
    ids = {e["id"] for e in manual}
    old = {(e["install"][0].lower(), e["saves"][0].lower()): e for e in db["games"]
           if str(e.get("source", "")).startswith("ludusavi") and e.get("install") and e.get("saves")}
    for e in entries:
        prev = old.get((e["install"][0].lower(), e["saves"][0].lower()))
        if prev and prev["id"] not in ids:
            e["id"], e["title"] = prev["id"], prev["title"]
    seen = set(ids)
    for e in entries:
        if e["id"] in seen:
            raise SystemExit(f"Id doppelt: {e['id']}")
        seen.add(e["id"])
    gen = sorted((e for e in entries if e["id"] not in ids), key=lambda e: e["id"])
    out = dict(db)
    out["stand"] = stand
    out["games"] = manual + gen
    return out


def dump(db: dict) -> str:
    """JSON wie von Hand gepflegt: ein Feld pro Zeile, kurze Listen in einer Zeile."""
    def val(v, ind):
        if isinstance(v, list):
            one = json.dumps(v, ensure_ascii=False)
            if len(one) + ind <= 118:
                return one
            return "[\n" + ",\n".join("    " + json.dumps(x, ensure_ascii=False) for x in v) + "\n   ]"
        return json.dumps(v, ensure_ascii=False)
    lines = ["{"]
    keys = list(db)
    for i, k in enumerate(keys):
        end = "," if i < len(keys) - 1 else ""
        if k == "games":
            lines.append(' "games": [')
            for j, g in enumerate(db["games"]):
                lines.append("  {")
                gk = list(g)
                for n, f in enumerate(gk):
                    lines.append(f'   {json.dumps(f)}: {val(g[f], 3 + len(json.dumps(f)) + 2)}' + ("," if n < len(gk) - 1 else ""))
                lines.append("  }" + ("," if j < len(db["games"]) - 1 else ""))
            lines.append(" ]" + end)
        else:
            lines.append(f" {json.dumps(k)}: {json.dumps(db[k], ensure_ascii=False)}{end}")
    lines.append("}")
    return "\n".join(lines) + "\n"


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("manifest", help="data/manifest.yaml aus ludusavi-manifest")
    ap.add_argument("games", help="Ausgabe von xpctl.py games --json")
    ap.add_argument("--commit", required=True, help="Commit des Manifests (steht in source)")
    ap.add_argument("--probe", action="store_true", help="Kandidaten auf dem XP-Rechner prüfen (XPCTL_HOST)")
    ap.add_argument("--write", action="store_true", help="save-locations.json schreiben")
    ap.add_argument("--stand", default=datetime.date.today().isoformat(), help="stand der Datei (Standard: heute)")
    args = ap.parse_args()

    import yaml
    with open(args.manifest, encoding="utf-8") as f:
        data = yaml.load(f, Loader=getattr(yaml, "CSafeLoader", yaml.SafeLoader))
    manifest = Manifest(data)
    icons = json.loads(Path(args.games).read_text(encoding="utf-8"))
    versions = json.loads(VERSIONS_PATH.read_text(encoding="utf-8"))["games"]
    games, report = build(manifest, icons, versions)
    report.update({"mit_spielstand": [], "ohne_spielstand": [], "verworfen": []})

    ls, shell, checked, sizes = (lambda p: None), {}, None, {}
    if args.probe:
        sys.path.insert(0, str(HERE))
        import xpctl
        host = os.environ.get("XPCTL_HOST") or sys.exit("XPCTL_HOST fehlt")
        try:
            sock = xpctl.connect(host, int(os.environ.get("XPCTL_PORT", "5050")), xpctl.load_key())
        except (OSError, xpctl.Abort) as e:
            sys.exit(f"keine Verbindung zu {host}: {e}")

        def call(req):
            xpctl.send_json(sock, req)
            return xpctl.recv_json(sock)

        for hive, names in (("HKCU", {"AppData": "appdata", "Local AppData": "local_appdata", "Personal": "personal"}),
                            ("HKLM", {"Common AppData": "common_appdata", "Common Documents": "common_documents"})):
            r = call({"op": "reg", "key": hive + r"\Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders",
                      "values": True, "recurse": 0})
            vals = {v["name"]: v["data"] for v in (r.get("tree") or {}).get("values", [])}
            for n, k in names.items():
                if vals.get(n):
                    shell[k] = vals[n]
        shell["profile"] = shell["appdata"].rsplit("\\", 1)[0]
        shell["windows"] = r"C:\WINDOWS"

        def ls(path):
            r = call({"op": "ls", "path": path, "recurse": 6, "limit": 20000})
            if not r.get("ok"):
                return None
            ents = r.get("entries") or []
            if len(ents) == 1 and not ents[0].get("dir") and ents[0]["path"].lower() == path.lower():
                return ("file",)
            pre = len(path.rstrip("\\")) + 1
            sizes[path.lower()] = r.get("total", 0)
            return ("dir", [e["path"][pre:] for e in ents if not e.get("dir")])

        checked = f"{call({'op': 'ping'}).get('host', host)} {datetime.date.today().isoformat()}"

    source = f"ludusavi-manifest {args.commit[:7]}"
    entries = []
    for g in games.values():
        folders, dropped = check(g, ls, shell) if args.probe else ([(f, 0) for f, p in g["paths"] if not p], [])
        report["verworfen"] += [f"{g['id']}: {d}" for d in dropped]
        if not folders:
            report["keine_pfade"].append(f"{', '.join(g['icons'])} ({g['title']}): alle verworfen")
        for e in entries_for(g, folders, source, checked):
            entries.append(e)
            full = expand(e["saves"][0], g["root"], shell)
            (report["mit_spielstand"] if e.get("checked") else report["ohne_spielstand"]).append(
                f"{e['id']}: {full}" + (f" ({n} Dateien, {sizes.get(full.lower(), 0) // 1024} KB)"
                                        if (n := dict(folders)[e['saves'][0]]) else ""))

    if args.probe:
        report["kollision"] = collisions(entries + manual_entries(), shell)
    for k, v in report.items():
        print(f"{k}: {len(v)}")
        for x in sorted(v):
            print("   ", x)
    if args.write and report.get("kollision"):
        sys.exit("nicht geschrieben: Einträge teilen sich Ordner (Restore würde den anderen überschreiben)")
    if args.write:
        db = json.loads(DB_PATH.read_text(encoding="utf-8"))
        out = merge(db, entries, args.stand)
        DB_PATH.write_text(dump(out), encoding="utf-8")
        print(f"geschrieben: {DB_PATH} ({len(out['games'])} Spiele)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
