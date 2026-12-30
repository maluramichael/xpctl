"""xpctl.py compare: the same trial for the original and for the rebuild, one after the other, and one page with both.

run(x, sock, args) is called by xpctl.py, x is that module. The settings are those of trial.json plus "original" and "saves".
The original never runs in its own folder: compare copies it on the XP machine to <remote>-original and starts it there.
After each of the two runs the original's folder and the save folders must be what they were: whatever changed is copied
back with its old time. Saves also come to this computer first, in case nobody is left to put them back.
"""
import argparse
import contextlib
import difflib
import html
import json
import math
import struct
import time
import zlib
from operator import sub
from pathlib import Path
from urllib.parse import quote

import trial
from lang import T

OWN = {"dir", "exe", "args", "cwd", "wait", "timeout", "close_timeout", "end", "fetch", "image"}     # keys of "original"
VISIBLE = 16        # a pixel counts as different if a colour channel is off by more than this (of 255)
MAX_LINES = 2000    # difflib gets slow, a log is compared by its last lines
SIDES = ("original", "rebuild")


def load(x, args):
    """(settings of the original, settings of the rebuild, save folders as written in the file or None)"""
    def bad(text):
        raise x.Abort(x.EXIT_USAGE, f"compare: {text}")
    raw, base, from_file = trial.read(x, args)
    rebuild = trial.settle(x, raw, base, from_file)
    own = rebuild["original"]
    if not own or not isinstance(own.get("dir"), str) or not own.get("exe"):
        bad(T("{} is missing", 'original: {"dir": "C:\\\\Games\\\\X", "exe": "x.exe"}'))
    if unknown := sorted(set(own) - OWN):
        bad(T("original does not know: {} (known: {})", ', '.join(unknown), ', '.join(sorted(OWN))))
    home = x._remote_root(own["dir"])
    if len(home) <= 2:
        bad(T("original.dir must not be a whole drive"))
    remote = rebuild["remote"] + "-original"
    for ours in (rebuild["remote"], remote):
        if inside(home, ours) or inside(ours, home):
            bad(T("{} and the folder of the original {} must not lie inside each other", ours, home))
    if not isinstance(own.get("image", ""), str):
        bad(T("original.image is the path of an image on the XP machine"))
    if len(rebuild["shots"]) < 1:
        bad(T("shots is missing, without pictures there is nothing to compare"))
    raw = {**raw, **{k: v for k, v in own.items() if k not in ("dir", "image")}, "remote": remote, "name": rebuild["name"], "owner": rebuild["owner"]}
    original = trial.settle(x, raw, base, from_file, folder=f"{remote}\\{home.rsplit(chr(92), 1)[-1]}")
    original.update(home=home, keep=True, image=own.get("image"))           # the copy is needed until the end, Compare deletes it
    saves = rebuild["saves"]
    if saves is not None and not all(isinstance(v, str) and v for v in saves):
        bad(T("saves is a list: folders on the XP machine or games from \"saves backup --list\""))
    return original, rebuild, saves


def inside(path, folder):
    return (path.lower() + "\\").startswith(folder.lower() + "\\")


def same_file(a, b):
    """Two rows of a manifest. The md5 counts where both have one."""
    return bool(a and b) and not a.get("error") and not b.get("error") and (a["size"], a["mtime"]) == (b["size"], b["mtime"]) \
        and (not a.get("md5") or not b.get("md5") or a["md5"] == b["md5"])


def differences(want, have):
    """Names that are not the same in two manifests: [(name, changed, new, deleted)]"""
    out = [(f["name"], "changed" if k in have["files"] else "deleted") for k, f in want["files"].items()
           if not same_file(f, have["files"].get(k))]
    out += [(f["name"], "new") for k, f in have["files"].items() if k not in want["files"]]
    out += [(n, "folder deleted") for k, n in want["dirs"].items() if k not in have["dirs"]]
    out += [(n, "new folder") for k, n in have["dirs"].items() if k not in want["dirs"]]
    if have["exists"] and not want["exists"]:
        out.append((".", "new folder"))
    return sorted(out)


class Side(trial.Trial):
    """A run whose pictures show only the inside of the window: one side may be full screen, the other one not."""
    task = "compare"

    def picture(self, name, at):
        done = len(self.r["pictures"])
        super().picture(name, at)
        for p in self.r["pictures"][done:]:
            if p["source"] != "hook" and p["in_front"] and self.inside:
                left, top, right, bottom = self.inside
                left, top, right, bottom = max(left, 0), max(top, 0), min(right, p["width"]), min(bottom, p["height"])
                if left < right and top < bottom and (right - left, bottom - top) != (p["width"], p["height"]):
                    crop(self.x, self.out / p["file"], left, top, right, bottom)
                    p.update(width=right - left, height=bottom - top)


class Original(Side):
    """The original out of a copy of its folder."""

    def folder(self):
        return f"{self.s['remote']}\\{self.s['home'].rsplit(chr(92), 1)[-1]}"

    def bring(self):
        self.mirror(self.s["home"], self.dir, self.want)

    def mirror(self, src, dst, want):
        """Makes dst what the manifest want says, with files from src. Files keep their time. Returns what is still different."""
        x = self.x
        have = x._manifest(self.sock, dst, None, [])
        if want["exists"] and not have["exists"] and want["files"]:
            self.ask(op="copy", src=src, dst=dst, force=True)       # what did not arrive shows up below
            have = x._manifest(self.sock, dst, None, [])
        if not differences(want, have):
            return []
        extra = [n for k, n in have["dirs"].items() if k not in want["dirs"] and not any(p not in want["dirs"] for p in x._parents(k))]
        if have["exists"] and not want["exists"]:
            self.ask(op="rm", paths=[dst], recurse=True, force=True)
        else:
            if extra:
                self.ask(op="rm", paths=[f"{dst}\\{n}" for n in extra], recurse=True, force=True)
            gone = [f["name"] for k, f in have["files"].items() if k not in want["files"] and not any(inside(f["name"], n) for n in extra)]
            for i in range(0, len(gone), 200):
                self.ask(op="rm", paths=[f"{dst}\\{n}" for n in gone[i:i + 200]], force=True)
            for k, n in want["dirs"].items():
                if k not in have["dirs"]:                           # copy leaves empty folders out
                    x._sh(self.sock, f'mkdir "{dst}\\{n}"')
            bad = [k for k, f in want["files"].items() if not same_file(f, have["files"].get(k))]
            source = x._manifest(self.sock, src, [want["files"][k]["name"] for k in bad], [])["files"] if bad else {}
            for k in bad:
                if same_file(want["files"][k], source.get(k)):      # never a file that was changed there too
                    name = want["files"][k]["name"]
                    self.ask(op="copy", src=f"{src}\\{name}", dst=f"{dst}\\{name}", force=True)
        return differences(want, x._manifest(self.sock, dst, None, []))


class Compare:
    def __init__(self, x, sock, args, original, rebuild, saves):
        self.x, self.args, self.wish = x, args, saves
        self.root = trial.new_folder(rebuild)
        self.out = self.root / "compare"
        self.a = Original(x, sock, args, original, self.root / "original")
        self.b = Side(x, sock, args, rebuild, self.root / "rebuild")
        self.saves, self.want, self.touched, self.mounted = [], None, False, False
        self.reasons, self.notes, self.left = [], [], []
        self.r = {"name": rebuild["name"], "verdict": "error", "reasons": self.reasons, "notes": self.notes, "left_behind": self.left,
                  "started": time.strftime("%Y-%m-%d %H:%M:%S"), "folder": {"path": original["home"], "files": None, "bytes": None,
                  "changed": {}, "same": None}, "saves": [], "pairs": [], "logs": [], "runs": dict.fromkeys(SIDES)}

    # ---------- before ----------

    def look(self):
        """The manifest of the original's folder, with every md5."""
        a = self.a
        a.say(f"Manifest: {a.s['home']}")
        self.want = a.want = m = self.x._manifest(a.sock, a.s["home"], None, [])
        if not m["exists"] or self.x._key(a.s["exe"]) not in m["files"]:
            raise self.x.Abort(self.x.EXIT_USAGE, "compare: " + T("{} is missing in {}", a.s['exe'], a.s['home']))
        broken = [e["name"] for e in m["errors"].values()] + [f["name"] for f in m["files"].values() if f.get("error")]
        if m["links"] or broken:
            raise self.x.Abort(self.x.EXIT_FAILED, "compare: " + T("{} cannot be copied completely: ", a.s['home'])
                               + ", ".join([*m["links"].values(), *broken][:5]))
        size = sum(f["size"] for f in m["files"].values())
        self.r["folder"].update(files=len(m["files"]), bytes=size)
        a.lock(a.s["minutes"] + math.ceil(size / 5e6 / 60))         # copying takes a while, 5 MB/s is a slow disk

    def save_folders(self):
        """Without "saves" the game is looked up by its folder in the list of `saves backup`."""
        a, wish, out = self.a, self.wish, []
        ids = [v for v in wish or [] if "\\" not in v and "/" not in v]
        if wish is None or ids:
            r = a.ask(op="savebackup", games=ids, list=True, dialog=False)
            if not r.get("ok"):
                raise self.x.Abort(self.x.EXIT_USAGE, f"compare: saves: {r.get('error')}")
            games = [g for g in r["games"] if ids or (g.get("install_dir") or "").rstrip("\\").lower() == a.s["home"].lower()]
            out = [g["save_dir"] for g in games if g.get("save_dir")]
            for g in games:
                if not g.get("save_dir"):
                    self.notes.append(f"{g['title']} has no save folder yet, a new one would stay.")
            if not games:
                self.notes.append('No save folder is known for this game. Saves outside its folder are not protected, "saves" can name them.')
        out += [v for v in wish or [] if v not in ids]
        folders = []
        for path in out:
            path = self.x._remote_root(path)
            if len(path) <= 2 or inside(a.s["home"], path):
                raise self.x.Abort(self.x.EXIT_USAGE, "compare: saves: " + T("{} is too far up", path))
            if not inside(path, a.s["home"]) and path.lower() not in [f.lower() for f in folders]:     # there the manifest watches
                folders.append(path)
        return folders

    def back_up(self):
        x, a = self.x, self.a
        for n, path in enumerate(self.save_folders(), 1):
            want = x._manifest(a.sock, path, None, [])
            copy, local = f"{a.s['remote']}\\.saves\\{n}", self.root / "saves" / str(n)
            if want["files"]:
                rc, out, err = a.quiet(x.cmd_fetch, remote=path, local=str(local), exclude=[], force=False, dry_run=False)
                if rc:
                    raise x.Abort(x.EXIT_FAILED, f"saves: {err or out}")
            if want["exists"] and (still := a.mirror(path, copy, want)):
                raise x.Abort(x.EXIT_FAILED, "saves: " + T("{} could not be backed up: {}", path, still[0][0]))
            self.saves.append((path, copy, want, local))
            self.r["saves"].append({"path": path, "files": len(want["files"]), "changed": {}, "same": None})
            a.say(T("Saves: {}, {} files", path, len(want['files'])))

    def mount(self):
        """The disc of the original. It stays for the rebuild, which may want it too."""
        if image := self.a.s["image"]:
            self.mounted = True
            r = self.a.need(op="mount", image=image, drive=None, force=False)
            self.a.say(f"{r['drive']} {r['label']}")
            if r["before"]:
                self.notes.append(f"{r['drive']} held {r['before']} before, it is empty now.")

    # ---------- after each run ----------

    def put_back(self, side):
        """Original folder and saves as before, and the copy as well for the next round."""
        a = self.a
        places = [(self.r["folder"], a.s["home"], a.dir, self.want, None)]
        places += [(row, path, copy, want, local) for row, (path, copy, want, local) in zip(self.r["saves"], self.saves)]
        for row, path, copy, want, local in places:
            row["same"] = False
            changed = differences(want, self.x._manifest(a.sock, path, None, []))
            still = a.mirror(copy, path, want) if changed else []
            if changed:
                row["changed"][side] = [f"{name} ({how})" for name, how in changed]
                self.notes.append(f"The {side} changed {len(changed)} files in {path}" + ("." if still else ", they are as before again."))
            row["same"] = not still
            line = f"{path} is not as before: " + ", ".join(f"{n} ({how})" for n, how in still[:10]) \
                + (f". The old files are in {local}" if local else "")
            if still and line not in self.left:
                self.left.append(line)

    def one(self, side, t):
        """One run. Its lines go to stderr, the result is on its own page."""
        t.say(f"== {side}")
        self.touched = True
        try:
            with contextlib.redirect_stdout(self.x.sys.stderr):
                t.run()
        finally:
            self.r["runs"][side] = {k: t.r[k] for k in ("verdict", "reasons", "notes", "exe", "args", "exit", "exit_hex", "end", "run_seconds",
                                                        "wait", "fps", "pictures", "files", "left_behind")}
            self.left += t.left

    def clean_up(self, fresh):
        a = self.a
        if fresh:
            with contextlib.suppress(OSError):
                a.sock.close()
            a.sock = self.x.connect(self.args.host, self.args.port, self.x.load_key())
            if self.touched:
                self.put_back("broken off run")
        if self.mounted and not (r := a.ask(op="mount", image=None, drive=None, force=True)).get("ok"):
            self.left.append(f"{a.s['image']} is still mounted: {r.get('error')}")
        if a.owns_folder and not self.b.s["keep"]:
            for attempt in range(4):
                r = a.ask(op="rm", paths=[a.s["remote"]], recurse=True, force=True)
                if r.get("ok"):
                    break
                time.sleep(0.5)
            else:
                self.left.append(f"{a.s['remote']}: {r.get('error')}")
                a.mark()                        # it went with the files that could be deleted, the next compare wants it

    # ---------- the run ----------

    def run(self):
        x, a, b, held, failure = self.x, self.a, self.b, True, None
        version = a.need(op="ping").get("version")
        if not isinstance(version, int) or version < trial.NEEDS_SERVER:
            raise x.Abort(x.EXIT_FAILED, T("compare needs server v{} (xpctl.py update)", trial.NEEDS_SERVER))
        try:
            held = a.take()
            a.check_free()
            a.notes.clear()                         # run() looks again
            self.look()
            self.out.mkdir(parents=True)
            a.out.mkdir()
            a.claim()
            self.back_up()
            self.mount()
            self.one("original", a)
            self.put_back("original")
            if still := a.mirror(a.s["home"], a.dir, self.want):    # the copy is the way back if the rebuild writes there
                raise x.Abort(x.EXIT_FAILED, "compare: " + T("{} is not like the original again: {}", a.dir, still[0][0]))
            b.sock = a.sock
            self.one("rebuild", b)
            self.put_back("rebuild")
        except BaseException as e:
            failure = e
            self.reasons.append(f"The comparison broke off: {str(e) or type(e).__name__}")
            trial.ignore_signals()
        try:
            try:
                self.clean_up(failure is not None)
            finally:
                if not held and (still := a.release()):
                    self.left.append(still)
        except (x.Abort, OSError, KeyError, ValueError) as e:
            self.left.append(f"cleanup failed: {e}. The saves from before are in {self.root / 'saves'}, the original's folder "
                             f"{a.s['home']} was only read by compare. {a.s['remote']} stays, the next compare deletes it.")
        if self.out.is_dir():
            self.r["pairs"], self.r["logs"] = pairs(x, self.r["runs"], self.root, self.out), logs(self.r["runs"], self.root)
            self.judge(failure)
            keep = [{**row, "diff": None} for row in self.r["logs"]]
            (self.out / "result.json").write_text(json.dumps({**self.r, "logs": keep}, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
            (self.out / "index.html").write_text(page(self.r), encoding="utf-8")
            x.note_file(self.out / "index.html")
        for line in self.left:
            a.say(T("LEFT BEHIND: {}", line))
        if self.args.json and self.out.is_dir():
            print(json.dumps({**self.r, "logs": keep, "page": str(self.out / "index.html")}, ensure_ascii=False))
        if failure is not None:
            a.sock.close()
            if self.out.is_dir():
                a.say(str(self.out / "index.html"))
            raise failure
        if not self.args.json:
            lines = [f"  {p['name']}: " + (T("missing") if p["missing"] else T("different size") if p["share"] is None else T("{} different", f"{p['share']:.2%}"))
                     for p in self.r["pairs"]]
            print("\n".join([self.r["verdict"], *("  " + t for t in self.reasons), *lines, str(self.out / "index.html")]))
        return 0 if self.r["verdict"] == "complete" else x.EXIT_FAILED

    def judge(self, failure):
        """complete: every picture is there twice, the rebuild passed, the machine is as before. How alike they are is for the reader."""
        runs = self.r["runs"]
        if runs["rebuild"] and runs["rebuild"]["verdict"] != "passed":
            self.reasons.append(f"The rebuild: {runs['rebuild']['verdict']}. " + " ".join(runs["rebuild"]["reasons"]))
        if runs["original"] and runs["original"]["verdict"] != "passed":
            self.notes.append(f"The original: {runs['original']['verdict']}. " + " ".join(runs["original"]["reasons"]))
        if missing := [p["name"] for p in self.r["pairs"] if p["missing"]]:
            self.reasons.append(f"Pictures without a counterpart: {', '.join(missing)}.")
        if len(self.r["pairs"]) < len(self.b.s["shots"]) and not failure:
            self.reasons.append(f"{len(self.b.s['shots']) - len(self.r['pairs'])} pictures are missing on both sides.")
        if hidden := [f"{s} {p['name']}" for p in self.r["pairs"] for s in SIDES if p[s] and not p[s]["in_front"]]:
            self.reasons.append(f"The program was not in front, these pictures show something else: {', '.join(hidden)}.")
        if self.left:
            self.reasons.append("Something stayed on the XP machine or is not as before.")
        self.r["verdict"] = "error" if failure else "failed" if self.reasons else "complete"


def run(x, sock, args):
    original, rebuild, saves = load(x, args)
    return trial.with_signals(x, lambda: Compare(x, sock, args, original, rebuild, saves).run())


# ---------- pictures and logs ----------

def read_png(path):
    """(width, height, rgb) of a PNG that xpctl wrote: 8 bit RGB, no row filter."""
    data, at, body, head = path.read_bytes(), 8, b"", None
    while at < len(data):
        size, kind = struct.unpack_from(">I4s", data, at)
        if kind == b"IHDR":
            head = struct.unpack_from(">IIBBBBB", data, at + 8)
        elif kind == b"IDAT":
            body += data[at + 8:at + 8 + size]
        at += size + 12
    if data[:8] != b"\x89PNG\r\n\x1a\n" or not head or head[2:] != (8, 2, 0, 0, 0):
        raise ValueError(f"{path.name} is not a picture of xpctl")
    raw, step = zlib.decompress(body), head[0] * 3 + 1
    if len(raw) != step * head[1] or any(raw[::step]):
        raise ValueError(f"{path.name} is not a picture of xpctl")
    return head[0], head[1], b"".join(raw[y + 1:y + step] for y in range(0, len(raw), step))


def crop(x, path, left, top, right, bottom):
    """Keeps this part of a picture."""
    w, _, rgb = read_png(path)
    cut = bytearray(b"".join(rgb[(y * w + left) * 3:(y * w + right) * 3] for y in range(top, bottom)))
    cut[0::3], cut[2::3] = cut[2::3], cut[0::3]                     # write_png takes BGR
    x.write_png(path, right - left, bottom - top, (right - left) * 3, cut)


def difference(a, b):
    """(share of visibly different pixels, share of pixels that are not exactly the same, picture: the brighter, the further off)"""
    off = bytes(map(abs, map(sub, a, b)))
    worst = bytes(map(max, off[0::3], off[1::3], off[2::3]))        # per pixel
    n = len(worst)
    seen = n - sum(map(worst.count, range(VISIBLE + 1)))
    grey = worst.translate(bytes(min(255, v * 4) for v in range(256)))
    picture = bytearray(n * 3)
    picture[0::3] = picture[1::3] = picture[2::3] = grey
    return seen / n, (n - worst.count(0)) / n, bytes(picture)


def pairs(x, runs, root, out):
    """One row per picture name, in the order they were taken."""
    have = {side: {p["file"]: p for p in runs[side]["pictures"]} if runs[side] else {} for side in SIDES}
    rows = []
    for file in dict.fromkeys([*have["original"], *have["rebuild"]]):
        row = {"name": file[:-4], "missing": [s for s in SIDES if file not in have[s]], "share": None, "exact": None, "diff": None, "why": None,
               **{s: have[s].get(file) for s in SIDES}}
        rows.append(row)
        if row["missing"]:
            continue
        try:
            (w, h, a), (w2, h2, b) = (read_png(root / s / file) for s in SIDES)
            if (w, h) != (w2, h2):
                row["why"] = f"different size: {w}x{h} and {w2}x{h2}"
                continue
            row["share"], row["exact"], picture = difference(a, b)
            x.write_png(out / f"diff-{file}", w, h, w * 3, picture)
            row["diff"] = f"diff-{file}"
        except (OSError, ValueError, struct.error, zlib.error) as e:
            row["why"] = str(e)
    return rows


def logs(runs, root):
    """Files that both or one of them wrote, texts with a diff."""
    have = {side: {f["file"].lower(): f["file"] for f in runs[side]["files"] if f["file"] != "crash.dmp"} if runs[side] else {} for side in SIDES}
    rows = []
    for key in sorted({*have["original"], *have["rebuild"]}):
        row = {"file": have["rebuild"].get(key) or have["original"][key], "state": None, "added": None, "removed": None, "diff": None}
        rows.append(row)
        if missing := [s for s in SIDES if key not in have[s]]:
            row["state"] = f"only the {SIDES[1 - SIDES.index(missing[0])]}"
            continue
        a, b = (root / s / have[s][key] for s in SIDES)
        if a.stat().st_size == b.stat().st_size and a.read_bytes() == b.read_bytes():
            row["state"] = "same"
            continue
        row["state"] = "different"
        texts = [trial.tail(p, 400000) for p in (a, b)]
        if None not in texts:
            lines = list(difflib.unified_diff(*(t.splitlines()[-MAX_LINES:] for t in texts), *SIDES, lineterm="", n=2))
            row["added"] = sum(ln.startswith("+") for ln in lines[2:])
            row["removed"] = sum(ln.startswith("-") for ln in lines[2:])
            row["diff"] = lines
    return rows


# ---------- compare/index.html ----------

STYLE = trial.STYLE + """
.pair{display:grid;gap:12px;grid-template-columns:repeat(auto-fit,minmax(min(100%,420px),1fr))}
.slide{position:relative;--x:50%}.slide .top{position:absolute;inset:0;clip-path:inset(0 calc(100% - var(--x)) 0 0)}
.slide .top img{height:100%}.slide i{position:absolute;top:0;bottom:0;left:var(--x);width:2px;margin-left:-1px;background:#ffd400}
input[type=range]{display:block;width:100%;margin:0;height:28px;accent-color:#2a78d6}
.none{padding:40px 12px;text-align:center;color:#46546a}b.o{color:#2a78d6}b.r{color:#c2510a}
.add{background:#d3efd0}.del{background:#f7d4cf}pre span{display:block}h2 small{float:right;font-size:14px}a{color:#0b4f9e}
"""
COLORS = {"complete": "#0a7a2f", "failed": "#b3261e", "error": "#5b2a86"}


def page(r):
    e = lambda v: html.escape(str(v))  # noqa: E731
    box = lambda title, body, side="": f'<section class=wide><h2>{e(title)}{f"<small>{e(side)}</small>" if side else ""}</h2>{body}</section>'  # noqa: E731
    items = lambda texts: "<div><ul>" + "".join(f"<li>{e(t)}</li>" for t in texts) + "</ul></div>"  # noqa: E731
    runs, folder = r["runs"], r["folder"]

    def cell(side, fn):
        run = runs[side]
        return "not run" if not run else fn(run) or ""
    rows = [("Verdict", lambda t: t["verdict"]), ("Program", lambda t: t["exe"]), ("Arguments", lambda t: " ".join(t["args"]) or "none"),
            ("Exit code", lambda t: "" if t["exit"] is None else f"{t['exit']} ({t['exit_hex']})"),
            ("Ended by", lambda t: {"itself": "itself", "closed": "closing its window", "killed": "kill"}.get(t["end"], "")),
            ("Ran for", lambda t: "" if t["run_seconds"] is None else f"{t['run_seconds']:g} s"),
            ("Wait", lambda t: "" if not t["wait"] else ("met after " if t["wait"]["met"] else "not met, ") + f"{t['wait']['seconds']:g} s"),
            ("FPS", lambda t: "not measured" if not t["fps"] else f"min {t['fps']['min']}, average {t['fps']['avg']}, max {t['fps']['max']}")]
    table = "".join(f"<tr><th>{k}</th>" + "".join(f"<td>{e(cell(s, fn))}</td>" for s in SIDES) + "</tr>" for k, fn in rows)
    links = "".join(f'<td><a href="../{s}/index.html">page of this run</a></td>' if runs[s] else "<td></td>" for s in SIDES)
    parts = [box("Both runs", f'<div><table><tr><th></th><td><b class=o>Original</b></td><td><b class=r>Rebuild</b></td></tr>{table}'
                              f'<tr><th>Evidence</th>{links}</tr></table></div>')]
    for title, texts in (("Why", r["reasons"]), ("Notes", r["notes"]), ("Left behind on the XP machine", r["left_behind"])):
        if texts:
            parts.append(box(title, items(texts)))
    for p in r["pairs"]:
        img = lambda side: f'<img src="../{side}/{e(quote(p[side]["file"]))}" alt="{side}: {e(p["name"])}">'  # noqa: E731, B023
        figs = ""
        for side, cls in zip(SIDES, "or"):
            s = p[side]
            text = "" if not s else (f'{s["at"]:g} s, {s["width"]}x{s["height"]}, {"from the game" if s["source"] == "hook" else "from the screen"}'
                                     + ("" if s["in_front"] else ", program not in front"))
            figs += f'<figure>{img(side) if s else "<p class=none>no picture</p>"}<figcaption><b class={cls}>{side.capitalize()}</b> {e(text)}</figcaption></figure>'
        if not p["missing"]:
            figs += (f'<figure><div class=slide>{img("rebuild")}<div class=top>{img("original")}</div><i></i></div><input type=range min=0 max=100 '
                     f'step=0.1 value=50 aria-label="Original or rebuild" oninput="this.previousElementSibling.style.setProperty(\'--x\',this.value+\'%\')">'
                     f'<figcaption><b class=o>Original</b> on the left, <b class=r>rebuild</b> on the right</figcaption></figure>')
        if p["diff"]:
            figs += (f'<figure><img src="{e(quote(p["diff"]))}" alt="difference"><figcaption><b>Difference</b>, the brighter, the further off. '
                     f'{p["exact"]:.2%} of the pixels are not exactly the same</figcaption></figure>')
        side = p["why"] or ("no pair" if p["missing"] else f"{p['share']:.2%} of the pixels differ")
        parts.append(box(p["name"], f'<div class=pair>{figs}</div>', side))
    fps = [(runs[s] or {}).get("fps") for s in SIDES]
    if any(fps):
        chart = trial.fps_chart(*fps) if all(fps) else trial.fps_chart(next(f for f in fps if f))
        who = "<b class=o>Original</b>, <b class=r>rebuild</b>" if all(fps) else f"only the {SIDES[0] if fps[0] else SIDES[1]} was measured"
        parts.append(box("Frames per second", f"<div>{chart}{who}</div>"))
    if r["logs"]:
        body = "".join(f"<tr><td>{e(f['file'])}</td><td>{e(f['state'])}"
                       + (f", {f['added']} lines only in the rebuild, {f['removed']} only in the original" if f["diff"] else "") + "</td></tr>" for f in r["logs"])
        parts.append(box("Files they wrote", f"<div><table>{body}</table></div>"))
    for f in r["logs"]:
        if f["diff"]:
            lines = "".join(f'<span class="{ {"+": "add", "-": "del"}.get(ln[:1], "") }">{e(ln) or " "}</span>' for ln in f["diff"][:1000])
            parts.append(box(f"Differences in {f['file']}", f"<pre>{lines}</pre>", "first 1000 lines" if len(f["diff"]) > 1000 else ""))
    state = lambda v: {True: "same as before", False: "NOT as before", None: "not checked"}[v]  # noqa: E731
    size = "" if folder["files"] is None else f"{folder['files']} files, {folder['bytes'] / 1e6:.0f} MB"
    body = "".join(f"<tr><td>{e(p)}</td><td>{e(n)}</td><td>{e(state(same))}</td></tr>" for p, n, same in
                   [(folder["path"], size, folder["same"]), *((s["path"], f"{s['files']} files", s["same"]) for s in r["saves"])])
    parts.append(box("Original folder and saves", f"<div><table>{body}</table></div>"))
    for row in (folder, *r["saves"]):
        for side, names in row["changed"].items():
            parts.append(box(f"Written by the {side} into {row['path']}, put back", items(names[:200])))
    return (f'<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width">'
            f'<title>{e(r["name"])}: original and rebuild</title><style>{STYLE}</style></head><body>'
            f'<header style="background:{COLORS[r["verdict"]]}"><h1>{e(r["name"])}: original and rebuild, {e(r["verdict"])}</h1>'
            f'<p>{e(r["started"])}</p></header><main>{"".join(parts)}</main></body></html>\n')
