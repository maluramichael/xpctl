"""xpctl.py trial: bring a build to the XP machine, run it, collect the evidence, leave nothing behind.

run(x, sock, args) is called by xpctl.py, x is that module. The settings come from a JSON file, flags win over it (KEYS).
Order: lock, sync into a folder of its own, start with a time limit, wait, pictures and FPS, close, crash report, files,
clean up, unlock. The cleanup runs in every case over a connection of its own if the first one is gone. If the client is
killed, the server ends the program at its limit and drops the lock when its time is up (server v37).
"""
import argparse
import contextlib
import html
import io
import json
import math
import os
import re
import signal
import time
from pathlib import Path

from lang import T

NEEDS_SERVER = 37
MARKER = ".xpctl-trial"             # a folder without it is never emptied or deleted
MAX_FILE = 64 * 1024 * 1024         # bigger files the program wrote are named, not fetched (extra "fetch" entries always are)
CONDITIONS = ("window", "no_window", "process", "file", "stable", "log", "grep", "fps_above")
SIGNALS = [n for n in ("SIGINT", "SIGTERM", "SIGHUP") if hasattr(signal, n)]

# key -> (type, default). {dir} in args, cwd, wait and fetch is the trial folder on the XP machine.
KEYS = {
    "name": (str, None),            # default: name of the exe
    "build": (str, None),           # local folder, relative to the JSON file
    "exclude": (list, []),
    "remote": (str, None),          # folder on the XP machine that belongs to the trial alone
    "exe": (str, None),             # relative to the build
    "args": (list, []),
    "cwd": (str, None),             # default: the trial folder
    "wait": (dict, {}),             # conditions of `wait`, all optional
    "timeout": (float, 60.0),       # for wait
    "shots": (list, []),            # seconds after the wait: 5 or {"at": 5, "name": "menu"}
    "seconds": (float, 10.0),       # how long it runs after the wait, at least until the last picture
    "end": (str, "close"),          # close: ask the windows, then kill. exit: it ends by itself. kill: at once
    "close_timeout": (float, 10.0),
    "fetch": (list, []),            # more files, full paths; new files in the trial folder come by themselves
    "minutes": (float, 10.0),       # lock time on top of the run
    "owner": (str, None),           # name in the lock
    "keep": (bool, False),          # leave the trial folder there, the next sync is faster
    "out": (str, "trials"),         # local folder, every run gets a folder of its own in it
    "original": (dict, None),       # only for compare.py, trial ignores both
    "saves": (list, None),
}


def bad_setting(x, text):
    raise x.Abort(x.EXIT_USAGE, f"trial: {text}")


def read(x, args):
    """What the file and the flags say, unchecked: (settings, folder of the file, keys that come from the file)."""
    def bad(text):
        bad_setting(x, text)
    spec, base = {}, Path.cwd()
    if args.file:
        path = Path(args.file)
        try:
            spec = json.loads(path.read_text(encoding="utf-8-sig"))
        except (OSError, ValueError) as e:
            bad(f"{path}: {e}")
        if not isinstance(spec, dict):
            bad(T("{} is not a JSON object", path))
        base = path.resolve().parent
    from_file = set(spec)
    for key in KEYS:
        value = getattr(args, key, None)
        if value is not None and value is not False and value != []:
            spec[key] = value
            from_file.discard(key)
    wait = {k: v for k in CONDITIONS if (v := getattr(args, "wait_" + k, None)) is not None}
    if wait:
        spec["wait"] = wait
        from_file.discard("wait")
    return spec, base, from_file


def load(x, args):
    """Settings from the file and the flags. Aborts on everything that is wrong before the XP machine is touched."""
    return settle(x, *read(x, args))


def settle(x, spec, base, from_file, folder=None):
    """Checked settings with all defaults. folder: the program is on the XP machine already and {dir} is this folder."""
    def bad(text):
        bad_setting(x, text)
    if unknown := sorted(set(spec) - set(KEYS)):
        bad(T("unknown: {} (known: {})", ', '.join(unknown), ', '.join(KEYS)))
    out = {}
    for key, (kind, default) in KEYS.items():
        value = spec.get(key, default)
        if kind is float and isinstance(value, (int, float)) and not isinstance(value, bool):
            value = float(value)
        if value is not None and not isinstance(value, kind):
            bad(T("{} has the wrong type", key))
        out[key] = value
    for key in ("remote", "exe") if folder else ("build", "remote", "exe"):
        if not out[key]:
            bad(T("{} is missing", key))
    for key in ("exclude", "args", "fetch"):
        out[key] = [str(v) for v in out[key]]
    for key in ("timeout", "seconds", "close_timeout", "minutes"):
        if not 0 <= out[key] <= 86400:
            bad(T("{} must be between 0 and 86400", key))
    if out["end"] not in ("close", "exit", "kill"):
        bad(T("end is close, exit or kill"))
    if unknown := sorted(set(out["wait"]) - set(CONDITIONS)):
        bad(T("wait does not know: {}", ', '.join(unknown)))
    if ("log" in out["wait"]) != ("grep" in out["wait"]) or "stable" in out["wait"] and "file" not in out["wait"]:
        bad(T("wait: log and grep belong together, stable belongs to file"))
    for key in ("out",) if folder else ("build", "out"):
        path = Path(out[key]).expanduser()
        out[key] = path if path.is_absolute() else (base if key in from_file else Path.cwd()) / path
    out["exe"] = out["exe"].replace("/", "\\").lstrip("\\")
    if ".." in out["exe"].split("\\") or ":" in out["exe"]:
        bad(T("exe is a name in the build folder"))
    if not folder and not out["build"].joinpath(*out["exe"].split("\\")).is_file():
        bad(T("{} is missing in {}", out['exe'], out['build']))
    out["remote"] = x._remote_root(out["remote"])
    if len(out["remote"].rstrip("\\")) <= 2:
        bad(T("remote must not be a whole drive"))
    out["name"] = re.sub(r"[^\w.-]+", "-", out["name"] or out["exe"].split("\\")[-1].rsplit(".", 1)[0]).strip(".-") or "trial"
    out["owner"] = out["owner"] or re.sub(r"[^\w.-]", "-", f"trial-{out['name']}-{os.getpid()}")
    if not re.fullmatch(r"[\w.-]+", out["owner"]):
        bad(T("owner needs a name without spaces"))
    shots, names = [], set()
    for s in out["shots"]:
        s = {"at": s} if not isinstance(s, dict) else s
        at = s.get("at")
        if isinstance(at, bool) or not isinstance(at, (int, float)) or not 0 <= at <= 86400 or set(s) - {"at", "name"}:
            bad(T("shots: seconds or {{\"at\": 5, \"name\": \"menu\"}}, not {}", s))
        name = re.sub(r"[^\w.-]+", "-", str(s.get("name") or f"at-{at:g}s")).strip(".-") or "shot"
        while name in names:
            name += "-2"
        names.add(name)
        shots.append({"at": float(at), "name": name})
    out["shots"] = sorted(shots, key=lambda s: s["at"])
    fill = lambda v: v.replace("{dir}", folder or out["remote"]) if isinstance(v, str) else v  # noqa: E731
    out["args"], out["fetch"] = [fill(v) for v in out["args"]], [x._remote_root(fill(v)) for v in out["fetch"]]
    out["wait"] = {k: fill(v) for k, v in out["wait"].items()}
    out["cwd"] = fill(out["cwd"]) if out["cwd"] else None
    return out


def is_crash_code(code):
    """NTSTATUS errors (0xC...) and breakpoints. exit(-1) is no crash."""
    return code is not None and (0xC0000000 <= code & 0xFFFFFFFF <= 0xCFFFFFFF or code & 0xFFFFFFFF == 0x80000003)


class Trial:
    task = "trial"                      # what the lock says

    def __init__(self, x, sock, args, spec, out=None):
        self.x, self.sock, self.args, self.s = x, sock, args, spec
        self.dir = self.folder()
        self.exe = f"{self.dir}\\{spec['exe']}"
        self.job, self.pids, self.ended, self.over = None, set(), False, False
        self.owns_folder, self.outside, self.inside = False, {}, None
        self.reasons, self.notes, self.left = [], [], []
        self.out = out or new_folder(spec)
        self.r = {"name": spec["name"], "verdict": "error", "reasons": self.reasons, "notes": self.notes,
                  "started": time.strftime("%Y-%m-%d %H:%M:%S"), "exe": self.exe, "args": spec["args"], "server": None,
                  "job": None, "pid": None, "exit": None, "exit_hex": None, "run_seconds": None, "wait": None, "end": None,
                  "fps": None, "pictures": [], "files": [], "crash": None, "dump": None, "left_behind": self.left}

    def folder(self):
        """Where the program lies on the XP machine."""
        return self.s["remote"]

    # ---------- small helpers ----------

    def ask(self, **req):
        """The answer, also of a failed op."""
        self.x.send_json(self.sock, req)
        return self.x.recv_json(self.sock)

    def need(self, **req):
        r = self.ask(**req)
        if not r.get("ok"):
            raise self.x.Abort(self.x.EXIT_FAILED, f"{req['op']}: {r.get('error')}")
        return r

    def quiet(self, fn, **kw):
        """A command of xpctl.py without its lines on the screen: (exit code, stdout, stderr)."""
        out, err = io.StringIO(), io.StringIO()
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
            rc = fn(self.sock, argparse.Namespace(**kw))
        return rc, out.getvalue().strip(), err.getvalue().strip()

    def say(self, text):
        print(text, file=self.x.sys.stderr, flush=True)

    def take(self):
        """The lock for the whole run. True if the caller held it already, then it stays."""
        holder = self.x._holder(self.sock)
        held = bool(holder and holder[0] == self.s["owner"])
        self.held_until = holder[1] + holder[2] * 60 if held else 0
        self.lock(self.s["minutes"])
        return held

    def release(self):
        """What still holds the lock, or None."""
        rc, _, err = self.quiet(self.x.cmd_unlock, owner=self.s["owner"], force=False)
        return f"lock: {err}" if rc else None

    def lock(self, minutes):
        minutes = max(minutes, (self.held_until - time.time()) / 60)     # never shorten the lock of the caller
        rc, _, err = self.quiet(self.x.cmd_lock, status=False, owner=self.s["owner"], minutes=minutes, reason=f"{self.task} {self.s['name']}")
        if rc:
            raise self.x.Abort(self.x.EXIT_LOCKED, err or T("held"))

    def until_exit(self, seconds):
        """Blocks until the program has ended, at most this long. True if it has."""
        if not self.ended:
            self.ended = self.need(op="wait", exit=self.job, timeout=max(0, seconds))["met"]
        return self.ended

    # ---------- steps ----------

    def check_free(self):
        """Refuses while somebody plays: a measured game, or a window over the whole screen that is not the desktop."""
        fps, ui, game = self.need(op="fps"), self.need(op="ui", all=True), None
        for w in ui["windows"]:
            if w["hwnd"] != ui["foreground"] or w["minimized"] or w["class"].lower() in ("progman", "workerw"):
                continue
            left, top, right, bottom = w["rect"]
            full = left <= 0 and top <= 0 and right >= ui["screen"][0] and bottom >= ui["screen"][1]
            if full or fps.get("game") and fps["pid"] == w["pid"]:      # a game that just ended is measured for a moment longer
                game = w["exe"] or w["text"]
        if game:
            raise self.x.Abort(self.x.EXIT_LOCKED, T("a game is running in the foreground on the XP machine: {}", game))
        self.fps_on = fps["enabled"]
        if not self.fps_on and not self.notes:
            self.notes.append("The FPS counter is switched off on the XP machine: no FPS, pictures come from the screen.")

    def claim(self):
        """Makes the folder on the XP machine ours, or refuses."""
        x, root = self.x, self.s["remote"]
        have = x._manifest(self.sock, root, [], [])
        if have["exists"] and MARKER not in have["files"] and (have["files"] or have["dirs"] or have["links"] or have["errors"]):
            raise x.Abort(x.EXIT_USAGE, T("{} does not belong to a trial ({} is missing), the folder would be emptied. remote must be a new folder or one of its own.", root, MARKER))
        if error := self.mark():
            raise x.Abort(x.EXIT_FAILED, f"{root}: {error}")
        self.owns_folder = True

    def mark(self):
        marker = self.out / MARKER
        marker.write_text("This folder belongs to xpctl.py trial, which empties and deletes it.\n", encoding="utf-8")
        error = self.x._send_file(self.sock, marker, f"{self.s['remote']}\\{MARKER}", True)[0]
        marker.unlink()
        return error

    def bring(self):
        x, root = self.x, self.s["remote"]
        rc, out, err = self.quiet(x.cmd_sync, local=str(self.s["build"]), remote=root, delete=True, dry_run=False,
                                  exclude=[*self.s["exclude"], MARKER])
        if rc:
            raise x.Abort(x.EXIT_FAILED, f"sync: {err or out}")
        self.say(out.splitlines()[-1])

    def sync(self):
        self.claim()
        self.bring()
        self.before = self.x._manifest(self.sock, self.dir, [], [])["files"]
        for path in self.s["fetch"]:
            self.outside[path] = self.look(path)

    def look(self, path):
        """Size, time and md5 of one file outside the trial folder, None if it is not there."""
        folder, _, name = path.rpartition("\\")
        r = self.need(op="manifest", path=folder if len(folder) > 2 else folder + "\\", only=[name])
        return next((f for f in r["files"] if f["name"].lower() == name.lower()), None)

    def start(self):
        s = self.s
        self.last = max([s["seconds"], *[p["at"] for p in s["shots"]]])
        budget = math.ceil((s["timeout"] if s["wait"] else 0) + self.last + s["close_timeout"] + 30 + 10 * len(s["shots"]))
        self.lock(math.ceil(budget / 60) + s["minutes"])         # also proves that the lock is still ours after a long sync
        self.t_start = time.monotonic()
        self.may_run = True
        r = self.ask(op="start", exe=self.exe, args=s["args"], cwd=s["cwd"], limit=budget)
        if not r.get("ok"):
            self.reasons.append(f"The program did not start: {r.get('error')}")
            return False
        self.job, self.r["job"], self.r["pid"] = r["id"], r["id"], r["pid"]
        self.pids = {r["pid"]}
        self.say(f"{r['id']}  pid {r['pid']}  {self.exe}")
        return True

    def wait(self):
        s = self.s
        if not s["wait"]:
            return True
        r = self.need(op="wait", **s["wait"], exit=self.job, timeout=s["timeout"])
        met = r["met"] and r["condition"] != "exit"
        self.r["wait"] = {"for": s["wait"], "met": met, "seconds": r["waited"], "seen": r.get("seen") if met else r.get("last")}
        if r["met"] and not met:
            self.ended = True
            self.reasons.append("The program ended before the wait condition was met.")
        elif not met:
            last = "; ".join(str(v) for k, v in r["last"].items() if k != "exit")
            self.reasons.append(f"The wait condition was not met within {s['timeout']:g} s ({last}).")
        return met

    def in_front(self):
        """Is a window of the program in front? If not, it is brought there: a picture of the desktop proves nothing."""
        for attempt in range(2):
            ui = self.need(op="ui", all=True)
            mine = [w for w in ui["windows"] if w["pid"] in self.pids]
            if front := [w for w in mine if w["hwnd"] == ui["foreground"]]:
                self.inside = front[0].get("client")        # server v40
                return True
            top = [w for w in mine if not w["owner"] and w["text"]]
            if attempt or not top or not self.ask(op="focus", hwnd=top[0]["hwnd"]).get("ok"):
                return False
            time.sleep(0.5)                     # a minimised game needs a moment to draw again

    def picture(self, name, at):
        x = self.x
        front = self.in_front()
        file = self.out / f"{name}.png"
        head, error = x._shot(self.sock, {"op": "shot", "scale": 1.0}, lambda _: file)
        if error:
            self.reasons.append(f"No picture {name}: {error}")
            return
        self.r["pictures"].append({"file": file.name, "at": round(at, 1), "source": head.get("source", "gdi"),
                                   "width": head["width"], "height": head["height"], "in_front": front, "note": head.get("note")})
        if not front:
            self.notes.append(f"{file.name}: the program was not in front, the picture shows something else.")
        self.say(f"{file.name}  {head['width']}x{head['height']}  {head.get('source', 'gdi')}")

    def watch(self):
        """Pictures at their moments, in between one FPS sample per second."""
        self.pids |= {p["pid"] for p in self.need(op="job", id=self.job, tail=0)["procs"]}
        t0, todo, samples = time.monotonic(), list(self.s["shots"]), []
        while True:
            now = time.monotonic() - t0
            f = self.need(op="fps")
            if f.get("pid") in self.pids and f["age_ms"] < 3000 and (f["fps"] or samples) and (not samples or now - samples[-1][0] >= 0.9):
                samples.append([round(now, 1), f["fps"]])
            if todo and now >= todo[0]["at"]:
                self.picture(todo.pop(0)["name"], now)
                continue
            if not todo and now >= self.last:
                break
            now = time.monotonic() - t0
            if self.until_exit(min(1.0, (todo[0]["at"] if todo else self.last) - now)):
                break
        if samples:
            v = [n for _, n in samples]
            self.r["fps"] = {"min": min(v), "avg": round(sum(v) / len(v), 1), "max": max(v), "samples": samples}
        elif self.last >= 2 and self.fps_on:
            self.notes.append("No FPS: the counter did not measure this program (it knows Direct3D 8 and 9, DirectDraw and OpenGL).")
        if self.ended and (todo or self.s["end"] != "exit"):
            self.reasons.append(f"The program ended {time.monotonic() - t0:.1f} s after the wait, before the trial was over"
                                + (f", {len(todo)} pictures are missing." if todo else "."))

    def end(self):
        s = self.s
        how = "itself" if self.ended or s["end"] == "exit" and self.until_exit(s["close_timeout"]) else None
        if not how and s["end"] == "close":
            asked = 0
            for w in self.need(op="ui", all=True)["windows"]:
                if w["pid"] in self.pids and not w["owner"]:
                    asked += bool(self.ask(op="close", hwnd=w["hwnd"]).get("ok"))
            if asked and self.until_exit(s["close_timeout"]):
                how = "closed"
            elif not asked:
                self.notes.append("The program had no window that could be closed.")
        j = self.need(op="job", id=self.job, tail=0)
        if not how:
            how = "killed"
            if s["end"] != "kill":
                self.reasons.append(f"The program did not end within {s['close_timeout']:g} s and was killed.")
        elif j["procs"]:
            self.notes.append("Processes it left behind were ended: " + ", ".join(p["name"] for p in j["procs"]))
        if how == "killed" or j["procs"]:
            j = self.need(op="job", id=self.job, tail=0, kill=True)
        self.ended = self.over = True
        self.r.update(end=how, exit=j["exit"], run_seconds=j["seconds"],
                      exit_hex=None if j["exit"] is None else f"0x{j['exit'] & 0xFFFFFFFF:08X}")
        self.output = {n: j[n] for n in ("stdout", "stderr") if j[n]["size"]}
        if how != "killed" and j["exit"] != 0:
            self.reasons.append("The exit code was lost." if j["exit"] is None else f"Exit code {j['exit']} ({self.r['exit_hex']}).")

    def crash(self):
        """Only asked if something went wrong. A crash of an earlier run of the same exe does not count."""
        since = time.monotonic() - self.t_start + 5
        r = self.ask(op="crash", since=round(since, 1), exe=self.exe)
        if not r.get("ok"):
            self.notes.append(f"No crash report: {r.get('error')}")
            return
        r["crashes"] = [c for c in r["crashes"] if not self.pids or c["pid"] in self.pids]
        r["jobs"] = [j for j in r["jobs"] if j["id"] == self.job]
        self.r["crash"] = {k: r[k] for k in ("crashes", "events", "jobs", "imports", "notes")}
        d = r["dump"]
        if d and d["pid"] in self.pids:
            self.get(d["path"], "crash.dmp", "dump")

    def verdict(self):
        c = self.r["crash"]
        if is_crash_code(self.r["exit"]) and self.r["end"] != "killed" or c and c["crashes"]:
            return "crashed"
        if self.r["end"] == "killed" and self.s["end"] != "kill":
            return "hung"
        return "failed" if self.reasons else "passed"

    def get(self, remote, name, kind="file"):
        """Fetches one file to <out>/<name>, names from the XP machine are checked."""
        parts = name.split("\\")
        if any(p in ("", ".", "..") or self.x.BAD_NAME.search(p) for p in parts):
            self.notes.append(f"Not fetched, bad name: {name!r}")
            return
        dst = self.out.joinpath(*parts)
        dst.parent.mkdir(parents=True, exist_ok=True)
        error, size, _ = self.x._recv_file(self.sock, remote, dst)
        if error:
            self.notes.append(f"Not fetched: {remote}: {error}")
            return
        rel = "/".join(parts)
        self.r["files"].append({"file": rel, "size": size, "from": remote})
        if kind == "dump":
            self.r["dump"] = rel

    def files(self):
        """What the program wrote: its output, everything new in the trial folder, the extra files."""
        for name, o in self.output.items():
            self.get(o["path"], name + ".txt")
        for key, f in self.x._manifest(self.sock, self.dir, [], [])["files"].items():
            old = self.before.get(key)
            if key == MARKER or f.get("error") or old and (old.get("size"), old.get("mtime")) == (f["size"], f["mtime"]):
                continue
            if f["size"] > MAX_FILE:
                self.notes.append(f"Not fetched, {f['size']} bytes: {f['name']}")
            else:
                self.get(f"{self.dir}\\{f['name']}", "files\\" + f["name"])
        for path, old in self.outside.items():
            now = self.look(path)
            if now is None:
                self.reasons.append(f"The program did not write {path}.")
            elif old and (old.get("size"), old.get("md5")) == (now.get("size"), now.get("md5")):
                self.reasons.append(f"{path} is from before the trial, the program did not change it.")
            else:
                self.get(path, "files\\" + re.sub(r"[:\\/]+", "_", path))

    def cleanup(self, fresh):
        """Ends what still runs, deletes what the trial brought. What does not work is named in left_behind."""
        x = self.x
        if fresh:
            with contextlib.suppress(OSError):
                self.sock.close()
            self.sock = x.connect(self.args.host, self.args.port, x.load_key())
        if self.may_run and not self.over:
            for j in self.need(op="job")["jobs"]:
                if j["exe"].lower() == self.exe.lower() and j["procs"]:     # also a start whose answer never came
                    if not self.ask(op="job", id=j["id"], tail=0, kill=True).get("ok"):
                        self.left.append(f"process {self.exe}")
        mine = [p for p, old in self.outside.items() if old is None and self.may_run and self.look(p)]
        folder = [self.s["remote"]] if self.owns_folder and not self.s["keep"] else []
        for paths, recurse in ((mine, False), (folder, True)):
            for attempt in range(4):                # Windows holds the exe for a moment after the end
                if not paths:
                    break
                r = self.ask(op="rm", paths=paths, recurse=recurse, force=True)
                if r.get("ok"):
                    break
                gone = {p.lower() for p in r.get("removed") or []}
                paths = [p for p in paths if p.lower() not in gone]
                time.sleep(0.5 if attempt < 3 else 0)
            else:
                self.left.append(f"{', '.join(paths)}: {r.get('error')}")
                if recurse:
                    self.mark()                 # it went with the files that could be deleted, the next trial wants it

    # ---------- the run ----------

    def run(self):
        """Exit code. result.json and index.html are written as soon as there is a folder for them."""
        x, s = self.x, self.s
        self.before, self.output, self.may_run, failure = {}, {}, False, None
        self.r["server"] = self.need(op="ping").get("version")
        if not isinstance(self.r["server"], int) or self.r["server"] < NEEDS_SERVER:
            raise x.Abort(x.EXIT_FAILED, T("trial needs server v{} (xpctl.py update)", NEEDS_SERVER))
        held = True                             # nothing to give back before take()
        try:
            held = self.take()
            self.check_free()
            self.out.mkdir(parents=True, exist_ok=True)
            self.sync()
            if self.start():
                if self.wait():
                    self.watch()
                elif not self.ended:
                    self.picture("timeout", s["timeout"])
                self.end()
            if self.reasons:
                self.crash()
            self.files()
            self.r["verdict"] = self.verdict()
        except BaseException as e:              # also Ctrl+C and SIGTERM: clean up first, then go on with it
            failure = e
            self.reasons.append(f"The trial broke off: {str(e) or type(e).__name__}")
            ignore_signals()
        try:
            try:
                self.cleanup(failure is not None)
            finally:
                if not held and (still := self.release()) and self.may_run:
                    self.left.append(still)
        except (x.Abort, OSError, KeyError, ValueError) as e:
            self.left.append(f"cleanup failed: {e}. The server ends the program at its limit and drops the lock when its time is up.")
        if self.out.is_dir():
            (self.out / "result.json").write_text(json.dumps(self.r, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
            (self.out / "index.html").write_text(page(self.r, self.out), encoding="utf-8")
        for line in self.left:
            self.say(T("LEFT BEHIND: {}", line))
        if self.args.json and self.out.is_dir():
            print(json.dumps({**self.r, "folder": str(self.out)}, ensure_ascii=False))
        if failure is not None:
            self.sock.close()
            if self.out.is_dir():
                self.say(str(self.out / "index.html"))
            raise failure
        if not self.args.json:
            print("\n".join([self.r["verdict"], *("  " + t for t in self.reasons), str(self.out / "index.html")]))
        return 0 if self.r["verdict"] == "passed" and not self.left else x.EXIT_FAILED


def new_folder(spec):
    """A folder for one run that does not exist yet."""
    first = out = spec["out"] / f"{spec['name']}-{time.strftime('%Y%m%d-%H%M%S')}"
    n = 1
    while out.exists():
        n += 1
        out = first.with_name(f"{first.name}-{n}")
    return out


def run(x, sock, args):
    spec = load(x, args)
    return with_signals(x, lambda: Trial(x, sock, args, spec).run())


def ignore_signals():
    """A second Ctrl+C must not stop the cleanup, with_signals() puts them back."""
    for name in SIGNALS:
        with contextlib.suppress(ValueError):
            signal.signal(getattr(signal, name), signal.SIG_IGN)


def with_signals(x, fn):
    """fn(), a signal becomes an Abort in it, so that it can clean up."""
    def stop(number, _):
        raise x.Abort(x.EXIT_FAILED, f"signal {number}")
    old = {}
    for name in SIGNALS:
        with contextlib.suppress(ValueError):           # not in the main thread
            old[name] = signal.signal(getattr(signal, name), stop)
    try:
        return fn()
    finally:
        for name, handler in old.items():
            signal.signal(getattr(signal, name), handler)


# ---------- index.html ----------

LINES = ("#2a78d6", "#c2510a")       # one per run in the FPS chart
COLORS = {"passed": "#0a7a2f", "failed": "#b3261e", "crashed": "#b3261e", "hung": "#a35200", "error": "#5b2a86"}
STYLE = """
body{margin:0;background:#dfe7f1;color:#16202c;font:14px/1.45 "Segoe UI",Tahoma,Verdana,sans-serif}
header{padding:12px 20px;color:#fff}h1{margin:0;font-size:20px}header p{margin:2px 0 0}
main{padding:14px 20px;display:grid;gap:14px;grid-template-columns:repeat(auto-fit,minmax(min(100%,420px),1fr));align-items:start}
section{background:#fff;border:1px solid #9fb2c9;border-radius:4px;overflow:hidden}section.wide{grid-column:1/-1}
h2{margin:0;padding:6px 12px;font-size:14px;background:#c5d5e8;border-bottom:1px solid #9fb2c9}
section>div{padding:10px 12px}table{border-collapse:collapse;width:100%}td,th{padding:3px 8px;text-align:left;vertical-align:top}
tr:nth-child(even){background:#eef3f9}th{font-weight:600;white-space:nowrap;width:1%}td{overflow-wrap:anywhere}
ul{margin:0;padding-left:20px}pre{margin:0;padding:10px 12px;background:#f3f6e9;font:12px/1.4 Consolas,Menlo,monospace;
white-space:pre-wrap;overflow-wrap:anywhere;max-height:420px;overflow:auto}
.pics{display:grid;gap:12px;grid-template-columns:repeat(auto-fit,minmax(min(100%,380px),1fr))}
figure{margin:0;background:#eef3f9;border:1px solid #9fb2c9}figure img{display:block;width:100%}figcaption{padding:5px 8px}
svg{display:block;width:100%;height:auto}svg text{font:16px "Segoe UI",Tahoma,sans-serif;fill:#46546a}
"""


def fps_chart(*runs):
    """A line over time per run, from zero, all on one scale. Every sample has its value as a tooltip."""
    w, h, left, top, bottom = 800, 240, 48, 16, 30
    peak = max(1, *(r["max"] for r in runs))
    t0, end = min(r["samples"][0][0] for r in runs), max(r["samples"][-1][0] for r in runs)
    span = max(end - t0, 1)
    lines = "".join(f'<line x1="{left}" x2="{w - 12}" y1="{y:.1f}" y2="{y:.1f}" stroke="#d5dde8"/><text x="{left - 6}" y="{y + 4:.1f}" '
                    f'text-anchor="end">{v:g}</text>' for v, y in ((0, h - bottom), (peak, top)))
    body = ""
    for r, color in zip(runs, LINES):
        pts = r["samples"]
        xy = [(left + (t - t0) / span * (w - left - 12), h - bottom - v / peak * (h - top - bottom)) for t, v in pts]
        path = " ".join(f"{a:.1f},{b:.1f}" for a, b in xy)
        body += f'<polyline points="{path}" fill="none" stroke="{color}" stroke-width="2" stroke-linejoin="round"/>'
        body += "".join(f'<circle cx="{a:.1f}" cy="{b:.1f}" r="4" fill="{color}"/>' for a, b in xy) if len(xy) < 3 else ""
        body += "".join(f'<circle cx="{a:.1f}" cy="{b:.1f}" r="8" fill="transparent"><title>{t:g} s: {v} FPS</title></circle>'
                        for (a, b), (t, v) in zip(xy, pts))
    return (f'<svg viewBox="0 0 {w} {h}" role="img" aria-label="Frames per second over time">{lines}'
            f'{body}'
            f'<text x="{left}" y="{h - 6}">{t0:g} s</text><text x="{w - 12}" y="{h - 6}" text-anchor="end">{end:g} s</text></svg>')


def crash_lines(c):
    out = []
    for e in c["crashes"]:
        out += [f"{e['time']}  {e['exe']}  pid {e['pid']}  {e['code']} {e['name'] or ''}",
                f"  at {e['module']} + {e['offset']}" if e["module"] else f"  at {e['address']}, in no module"]
        out += [f"  {e['fault']}"] if e["fault"] else []
        out += [f"    {line}" for line in e["stack"]]
    out += [f"{e['time']}  {e['source']} {e['id']}: {' '.join(e['text'].split())}" for e in c["events"]]
    i = c["imports"]
    if i:
        out += [f"missing DLL: {m['dll']}  (needed by {m['by']})" for m in i["dlls"]]
        out += [f"missing function: {m['dll']}!{m['function']}  (needed by {m['by']})" for m in i["functions"]]
        out += [f"cannot be loaded: {m['path']}: {m['why']}" for m in i["broken"]]
    return out or ["Windows recorded nothing about this program."]


def tail(path, limit=20000):
    """End of a text file for the page, None for binary data."""
    with path.open("rb") as f:
        f.seek(max(0, path.stat().st_size - limit))
        data = f.read()
    if b"\0" in data:
        return None
    try:
        return data.decode("utf-8")
    except UnicodeDecodeError:
        return data.decode("cp1252", "replace")


def page(r, folder):
    from urllib.parse import quote
    e = lambda v: html.escape(str(v))  # noqa: E731
    link = lambda f: f'<a href="{e(quote(f))}">{e(f)}</a>'  # noqa: E731
    box = lambda title, body, wide=False: f'<section{" class=wide" if wide else ""}><h2>{e(title)}</h2>{body}</section>'  # noqa: E731
    rows = [("Program", r["exe"]), ("Arguments", " ".join(r["args"]) or "none"), ("Started", r["started"]),
            ("Ran for", "" if r["run_seconds"] is None else f"{r['run_seconds']:g} s"),
            ("Exit code", "" if r["exit"] is None else f"{r['exit']} ({r['exit_hex']})"),
            ("Ended by", {"itself": "itself", "closed": "closing its window", "killed": "kill"}.get(r["end"], "")),
            ("Waited for", "" if not r["wait"] else ", ".join(f"{k}: {v}" for k, v in r["wait"]["for"].items())
             + f" ({'met' if r['wait']['met'] else 'not met'}, {r['wait']['seconds']:g} s)"),
            ("FPS", "" if not r["fps"] else f"min {r['fps']['min']}, average {r['fps']['avg']}, max {r['fps']['max']}"),
            ("Job, server", f"{r['job'] or 'none'}, xpserver v{r['server']}")]
    parts = [box("Run", "<div><table>" + "".join(f"<tr><th>{e(k)}</th><td>{e(v)}</td></tr>" for k, v in rows if v) + "</table></div>")]
    for title, texts in (("Why", r["reasons"]), ("Notes", r["notes"]), ("Left behind on the XP machine", r["left_behind"])):
        if texts:
            parts.append(box(title, "<div><ul>" + "".join(f"<li>{e(t)}</li>" for t in texts) + "</ul></div>"))
    if r["fps"]:
        parts.append(box("Frames per second", f"<div>{fps_chart(r['fps'])}</div>"))
    if r["crash"]:
        parts.append(box("Crash report", f"<pre>{e(chr(10).join(crash_lines(r['crash'])))}</pre>", True))
    if r["pictures"]:
        figs = "".join(f'<figure><a href="{e(quote(p["file"]))}"><img src="{e(quote(p["file"]))}" alt="{e(p["file"])}"></a><figcaption>'
                       f'<b>{e(p["file"])}</b>, {p["at"]:g} s, {p["width"]}x{p["height"]}, '
                       f'{"from the game" if p["source"] == "hook" else "from the screen"}{"" if p["in_front"] else ", program not in front"}</figcaption></figure>' for p in r["pictures"])
        parts.append(box("Pictures", f'<div class="pics">{figs}</div>', True))
    if r["files"]:
        parts.append(box("Files", "<div><table>" + "".join(f"<tr><td>{link(f['file'])}</td><td>{f['size']} bytes</td><td>{e(f['from'])}</td></tr>"
                                                           for f in r["files"]) + "</table></div>", True))
    for f in r["files"]:
        if f["file"].lower().endswith((".txt", ".log", ".ini", ".cfg", ".json", ".csv")) and (text := tail(folder / f["file"])):
            parts.append(box(f["file"], f"<pre>{e(text)}</pre>", True))
    return (f'<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width">'
            f'<title>{e(r["name"])}: {e(r["verdict"])}</title><style>{STYLE}</style></head><body>'
            f'<header style="background:{COLORS[r["verdict"]]}"><h1>{e(r["name"])}: {e(r["verdict"])}</h1><p>{e(r["started"])}</p></header>'
            f'<main>{"".join(parts)}</main></body></html>\n')
