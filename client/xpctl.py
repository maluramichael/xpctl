#!/usr/bin/env -S uv run --script
# /// script
# requires-python = ">=3.9"
# ///
"""xpctl: Client für xpserver auf dem Retro-XP-Rechner.

  xpctl.py init NAME ADRESSE     Rechner unter einem Namen speichern (fragt nach dem Passwort), danach: xpctl.py -m NAME ping
  xpctl.py machines [--json]     gespeicherte Rechner und wann sie zuletzt erreichbar waren
  xpctl.py ping
  xpctl.py run [--timeout 60] [--cwd DIR] [--detach] BEFEHL...
  xpctl.py start [--cwd DIR] [--limit SEK] EXE [ARG...]   Programm direkt starten, liefert Job-Nummer und echte pid (Server v32)
  xpctl.py job ID [--tail N] [--kill] [--json] | job --list   Zustand, Exit-Code, Laufzeit, Ausgabe
  xpctl.py crash [--since 1h|ZEIT] [--exe NAME|PFAD] [--get ORDNER] [--json]   warum ein Programm gestorben ist (Server v35)
  xpctl.py crash --setup | --undo             Dr. Watson als Debugger, Dumps nach C:\\xpctl\\dumps, und zurück
  xpctl.py put LOKAL REMOTE      (REMOTE = Datei oder Ordner mit \\ am Ende)
  xpctl.py get REMOTE LOKAL
  xpctl.py sync ORDNER REMOTE [--delete] [--dry-run] [--exclude MUSTER]   Ordner auf den XP, nur was sich geändert hat (Server v34)
  xpctl.py fetch REMOTE ORDNER [--dry-run] [--exclude MUSTER]             dasselbe zurück, z. B. Logs und Bilder
  xpctl.py compare trial.json [--out ORDNER] [--json]   Original und Rebuild nacheinander, Bilder nebeneinander, Seite compare/index.html
  xpctl.py trial trial.json [--out ORDNER] [--json]   Build hinbringen, starten, Bilder, FPS, Logs, Absturz holen, aufräumen (Server v37)
  xpctl.py ui [--hwnd H] [--all]          Fenster + Controls als Text mit Klick-Koordinaten (zuerst)
  xpctl.py shot [--hwnd H] [--region l,t,r,b] [--scale 0.5|--full] [--jpeg 90] [--game|--gdi]
                                  PNG (nur wenn ui nicht reicht). Steht ein Spiel mit FPS-Anzeige vorn, kommt das Bild
                                  direkt aus dem Spiel (--game: nur so, volle Größe; --gdi: immer der Bildschirm)
  xpctl.py click X Y [--right] [--double] | press HWND | settext HWND TEXT
  xpctl.py type TEXT | key ENTER ALT+F4 ... | focus HWND | close HWND
  xpctl.py wait --window REGEX | --no-window REGEX | --process NAME | --exit PID|NAME|JOB | --file PFAD [--stable 2]
                | --log DATEI --grep TEXT | --fps-above N  [--timeout 60] [--json]
                                               blockiert, bis es so weit ist (Exit 0, 124 = Timeout), statt ui/ps/sleep in Schleife (Server v31)
  xpctl.py do 'ui' 'press --label "Weiter >"' 'wait --window Fertig' 'shot' [--keep-going]
                                               mehrere Befehle über eine Verbindung, hält beim ersten Fehler an
  xpctl.py --json BEFEHL ...                   die Antwort des Servers als eine Zeile JSON plus "exit", für jeden Befehl
  xpctl.py updates [--grep TEXT] [--json]      Hotfixes/Updates, SP-Stand, POSReady
  xpctl.py programs [--all] [--grep TEXT] [--json]   installierte Programme
  xpctl.py sysinfo [--json]                    Windows, CPU, RAM, Laufwerke, IE, DirectX, .NET
  xpctl.py temps [--source acpi,smart,nvidia,hwinfo,speedfan] [--json]   Temperaturen (xpserver.exe)
  xpctl.py uxtheme status|patch|restore [--json]   Signaturprüfung für Visual Styles in uxtheme.dll aus-/einschalten (Server v26)
  xpctl.py visualstyle status|apply PFAD.msstyles [--color C] [--size S]|restore-previous|classic [--json]   Visual Style anwenden (Server v27)
  xpctl.py saves [SPIEL [show|set|repair|backup] [PROFIL] [FELD=WERT ...]] [--json] [--dry-run]
                                               Spielstände und Profile (client/savegames)
  xpctl.py saves backup [SPIEL ...] [--list] [--to ORDNER] [--no-dialog]   Spielstände auf dem XP als Zip sichern (Server v21)
  xpctl.py saves restore SPIEL [ZEITPUNKT] [--dry-run]   Sicherungen zeigen oder einen Stand zurückholen (Server v22)
  xpctl.py saves target [ORDNER]               Zielordner der Sicherung zeigen oder setzen (auf dem XP-Rechner)
  xpctl.py reg KEY [--values] [--recurse N] [--json]   Registry-Schlüssel lesen (HKLM/HKCU/HKU/HKCR)
  xpctl.py settings [--only abschnitt,...] [--paths] [--json]   kuratierte Einstellungen
  xpctl.py productkey --out DATEI              XP-Produktschlüssel nur in Datei (chmod 600)
  xpctl.py update [--file xpserver.exe]  (Server auf dem XP ersetzen + neu starten)
  xpctl.py migrate                       (alten Python-Server durch xpserver.exe ersetzen)
  Spiele-Werkzeuge (Server v6):
  xpctl.py press --label "Weiter >" [--window REGEX]   Button per Beschriftung, zeigt danach den Dialog
  xpctl.py lnk show|make|launcher|icon|style ...       Verknüpfungen
  xpctl.py desk list|move|foldericon|group|ungroup     Gruppenordner nach desktop-gruppen.txt
  xpctl.py deskpos list|move|grid|row                  Desktop-Icons verschieben
  xpctl.py mount IMG | unmount | eject | vol           Alcohol-Laufwerk G:, CD-Laufwerk E:
  xpctl.py ripiso ZIEL.iso | pesec EXE...                CD als ISO lesen, Kopierschutz-Sektionen
  xpctl.py driver list [FILTER] | install INF [--hwid ID]   Geräte, INF-Treiber (Server v7)
  xpctl.py games [FILTER] [--db DATEI] [--json DATEI]            Spiele-Icons: Exe-Version, GOG-Info, Uninstall (Server v8)
  xpctl.py gamecheck [--alle] [--fast] [--push-db]               bekannte Spiele: installiert vs. neuester Stand (Server v17)
  Dateien/Prozesse/Discs (Server v9, statt run mit dir/findstr/type/tasklist/taskkill/xcopy/del):
  xpctl.py ls PFAD [-r [TIEFE]] [-p MUSTER...] [--files]   Größe, Datum, Summe
  xpctl.py cat DATEI [-g TEXT|/regex/] [--head N] [--tail N]
  xpctl.py ps [FILTER] [--cmdline] | kill NAME|PID... [--tree] [--force]
  xpctl.py hash DATEI... [--sha1] | copy QUELLE ZIEL [--verify] | rm PFAD... [-r] [--force]
  xpctl.py disc [E:]          Label, Wurzel, Kopierschutz-Dateien, PE-Sektionen der Exes
  xpctl.py setupapi [-g TEXT] [--last N]   letzte Treiberinstallationen aus setupapi.log
  xpctl.py uninstall NAME [--run]          Uninstall-Eintrag zeigen, mit --run Deinstaller starten
  xpctl.py ver DATEI...                    VERSIONINFO, Größe, Datum, md5
  xpctl.py toc [--drive E:] | ripcd ORDNER NAME   Spuren zeigen / Mixed-Mode-CD als CUE+ISO+BIN rippen
  xpctl.py nv [vsync on|off|app] [triplebuffer on|off]  globale NVIDIA-3D-Einstellungen
  xpctl.py ini KEY DATEI... [-s ABSCHNITT] [-v WERT]   INI/CONF-Wert lesen/setzen
  xpctl.py install SETUP ZIEL [--kind] [--force]   Installer still (Inno/NSIS/MSI, GOG-EULA), Log geprüft

Rechner: -m NAME oder XPCTL_MACHINE (aus hosts.ini, siehe init), sonst --host oder XPCTL_HOST, Port 5050 (XPCTL_PORT).
Exit: 0 ok, 1 Op fehlgeschlagen, 2 Aufruf falsch, 3 nicht erreichbar, 4 Anmeldung abgelehnt, 5 gesperrt/belegt, 124 Zeitlimit
(run reicht den Exit-Code des Befehls durch). Zeitlimit ohne Antwort: --read-timeout oder XPCTL_READ_TIMEOUT.
Passwort: XPCTL_KEY oder die Datei aus XPCTL_KEY_FILE (Standard: Datei "key" im Ordner xpctl der Benutzer-Konfiguration).
Screenshots: --out oder XPCTL_SHOTS (Ordner, sonst xpctl-shots im Home-Ordner).
GOG-Versionen per SSH (games --gog-ssh): XPCTL_GOG_SSH (SSH-Host), XPCTL_GOG_DIR (Ordner mit <slug>/setup_*.exe).
Desktop-Gruppen: --map DATEI oder XPCTL_GROUPS (Zuordnungsdatei, Beispiel desktop-gruppen.example.txt).
"""
import argparse
import configparser
import contextlib
import fnmatch
import hashlib
import hmac
import io
import json
import math
import os
import re
import shlex
import socket
import statistics
import struct
import sys
import tempfile
import threading
import time
import unicodedata
import zlib
from pathlib import Path

import clihelp

MAX_FRAME = 16 * 1024 * 1024
CHUNK = 256 * 1024

# Exit codes, documented in client/README.md. `run` passes the exit code of the remote command through.
EXIT_FAILED, EXIT_USAGE, EXIT_UNREACHABLE, EXIT_AUTH, EXIT_LOCKED, EXIT_TIMEOUT = 1, 2, 3, 4, 5, 124
# "code" of an error that arose here and not on the server, see docs/protocol.md
ERROR_CODES = {EXIT_USAGE: "bad_request", EXIT_UNREACHABLE: "unreachable", EXIT_AUTH: "refused", EXIT_LOCKED: "busy", EXIT_TIMEOUT: "timeout"}


class Abort(Exception):
    """Ends the command with one line on stderr and this exit code. kind: the "code" for --json."""

    def __init__(self, code, text, kind=None):
        super().__init__(text)
        self.code = code
        self.kind = kind or ERROR_CODES.get(code, "failed")


class Lost(Abort):
    """The connection broke, the server may or may not have finished the op."""

    def __init__(self, why):
        super().__init__(EXIT_UNREACHABLE, f"Verbindung abgebrochen ({why}). "
                         "Der Befehl kann auf dem XP trotzdem gelaufen sein.")


READ_TIMEOUT = None     # --read-timeout, replaces every limit below
DEFAULT_SECONDS = 30
GRACE = 10              # the server gets this much longer than the op itself
# Seconds an op may stay silent, where 30 is too short: big files, slow discs, dialogs somebody has to answer.
OP_SECONDS = {
    "put": 60, "get": 60, "ls": 300, "cat": 60, "ps": 60, "kill": 60, "rm": 600, "hash": 1800, "manifest": 1800, "copy": 7200, "ver": 300,
    "toc": 60, "vol": 60, "eject": 60, "disc": 300, "pesec": 60, "mount": 150, "ripiso": 7200, "ripcd": 7200,
    "savebackup": 1800, "saverestore": 1800, "driver": 1800, "games": 600, "gamescan": 1800,
    "updates": 120, "programs": 60, "sysinfo": 60, "settings": 60, "temps": 60, "reg": 120, "setupapi": 60,
    "desk": 120, "deskpos": 60, "uxtheme": 60, "visualstyle": 60, "crash": 120,
}


def read_timeout(req):
    """Longest silence to accept from the server for this request, in seconds. None: no limit."""
    if READ_TIMEOUT:
        return READ_TIMEOUT
    op = req.get("op")
    if op == "run" and not req.get("detach") or op == "install" and not req.get("detect_only"):
        own = req.get("timeout", 60)
        if op == "run" and own <= 0:    # the server runs it without a limit
            return None
        return max(own, 0) + GRACE
    if op == "wait":
        return max(req.get("timeout", 60), 0) + GRACE
    return OP_SECONDS[op] + GRACE if op in OP_SECONDS else DEFAULT_SECONDS


def _wire(sock, fn, *a):
    """One socket call, its errors turned into Abort. So every other OSError in a command is a local one."""
    try:
        return fn(*a)
    except socket.timeout as e:
        if e.errno is None:
            raise Abort(EXIT_TIMEOUT, f"keine Antwort innerhalb von {sock.gettimeout():g} s. Der Befehl kann auf dem XP "
                        "weiterlaufen (längeres Limit: --read-timeout)") from None
        raise Lost(e.strerror) from None            # ETIMEDOUT: keep-alive gave up
    except OSError as e:
        raise Lost(e.strerror or e) from None


def recv_exact(sock, n):
    buf = bytearray()
    while len(buf) < n:
        chunk = _wire(sock, sock.recv, min(n - len(buf), 1024 * 1024))
        if not chunk:
            raise Lost("vom Server geschlossen")
        buf.extend(chunk)
    return bytes(buf)


def send_frame(sock, data):
    _wire(sock, sock.sendall, struct.pack(">I", len(data)) + data)


def recv_frame(sock):
    (n,) = struct.unpack(">I", recv_exact(sock, 4))
    if n > MAX_FRAME:
        raise ValueError(f"Frame zu groß: {n}")
    return recv_exact(sock, n)


# What --json prints: while a command runs, "answers" has one entry per op, several answers to one op (get, shot) merged.
# Per thread, because the fake server of the tests uses the functions below too.
_recorded = threading.local()


def _answers():
    return getattr(_recorded, "answers", None)


def send_json(sock, obj):
    """Send a request. An op also sets how long its answers may take (read_timeout)."""
    if "op" in obj:
        _wire(sock, sock.settimeout, read_timeout(obj))
        if _answers() is not None:
            _answers().append({"op": obj["op"]})
    send_frame(sock, json.dumps(obj).encode("utf-8"))


def recv_json(sock, login=False):
    r = json.loads(recv_frame(sock).decode("utf-8"))
    if _answers() and not login and isinstance(r, dict):
        _answers()[-1].update(r)
    return r


def note_file(path):
    """The local file a command wrote, for --json."""
    if _answers():
        _answers()[-1]["file"] = str(path)


def mac(key: bytes, role: bytes, nonce: str) -> str:
    return hmac.new(key, role + b"|" + nonce.encode("ascii"), hashlib.sha256).hexdigest()


def config_dir():
    return Path.home() / ".config" / "xpctl"


MACHINE = None          # name and fields of the machine from hosts.ini (-m, XPCTL_MACHINE), None without one
MACHINE_NAME = re.compile(r"(?!DEFAULT$)\w[\w.-]*")       # also a file name, and never mistaken for an option


def machines():
    """hosts.ini as {name: {"address", "port", "key_file", "shots"}}, the last two are a Path or None."""
    f, ini = config_dir() / "hosts.ini", configparser.ConfigParser(interpolation=None)
    try:
        ini.read_string(f.read_text(encoding="utf-8-sig"))
        found = {}
        for name in ini.sections():
            m = ini[name]
            if not MACHINE_NAME.fullmatch(name):
                raise ValueError(f"[{name}] ist kein gültiger Name")
            if not m.get("address"):
                raise ValueError(f"[{name}] hat keine address")
            # a relative path counts from the folder of hosts.ini
            path = {k: f.parent / Path(m[k]).expanduser() if m.get(k) else None for k in ("key_file", "shots")}
            found[name] = {"address": m["address"], "port": int(m.get("port") or 5050), **path}
        return found
    except FileNotFoundError:
        return {}
    except (configparser.Error, ValueError) as e:
        raise Abort(EXIT_USAGE, f"{f}: {e}") from None


def save_machine(name, fields):
    """Set these fields in one section of hosts.ini. Every other line stays as it is, comments included."""
    f = config_dir() / "hosts.ini"
    text = f.read_text(encoding="utf-8-sig") if f.exists() else ""
    m = re.search(rf"(?ms)^\[{re.escape(name)}\].*?(?=^\[|\Z)", text)
    if not m:
        text = f"{text.rstrip()}\n\n" if text.strip() else ""
    start, end = m.span() if m else (len(text), len(text))
    head, _, body = (m[0] if m else f"[{name}]").partition("\n")
    for k, v in reversed(list(fields.items())):
        line = f"{k} = {v}\n"
        body, known = re.subn(rf"(?mi)^{k}[ \t]*[=:].*(?:\n|\Z)", lambda _: line, body, count=1)
        body = body if known else line + body
    _write_private(f, f"{text[:start]}{head}\n{body}{text[end:]}".encode("utf-8"))


def _write_private(path, data):
    """Replace a file in one step, readable only by this user (mode 600) from the first byte on."""
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_name(f"{path.name}.{os.getpid()}.tmp")
    try:
        with open(os.open(tmp, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600), "wb") as f:
            f.write(data)
        os.replace(tmp, path)
    finally:
        with contextlib.suppress(FileNotFoundError):
            tmp.unlink()


def choose_machine(args):
    """Fill in args.host and args.port: --host/--port, then the named machine, then XPCTL_HOST/XPCTL_PORT."""
    global MACHINE
    env_host, name = os.environ.get("XPCTL_HOST"), args.machine
    if not name and not args.host:          # --host alone means some other machine, not the usual one
        name = os.environ.get("XPCTL_MACHINE")
    if name:
        known = machines()
        if name not in known:
            hint = clihelp.suggest(name, known) or (f" Bekannt: {', '.join(known)}." if known else "")
            raise Abort(EXIT_USAGE, f"kein Rechner '{name}' in {config_dir() / 'hosts.ini'}.{hint} Anlegen: xpctl.py init NAME ADRESSE")
        MACHINE = {"name": name, **known[name]}
        if not args.machine and env_host and env_host != MACHINE["address"]:
            raise Abort(EXIT_USAGE, f"XPCTL_MACHINE={name} ({MACHINE['address']}) und XPCTL_HOST={env_host} widersprechen sich: "
                        "eine der beiden Variablen löschen oder -m NAME angeben")
        args.host = args.host or MACHINE["address"]
        args.port = args.port or MACHINE["port"]
    args.host = args.host or env_host
    args.port = args.port or env_port()


def env_port():
    try:
        return int(os.environ.get("XPCTL_PORT") or 5050)
    except ValueError:
        raise Abort(EXIT_USAGE, "XPCTL_PORT ist keine Zahl") from None


def load_key() -> bytes:
    if MACHINE and MACHINE["key_file"]:
        p = MACHINE["key_file"]
        if p.exists():
            return p.read_bytes().strip()
        raise Abort(EXIT_USAGE, f"Kein Passwort: die Datei {p} fehlt. Neu anlegen: xpctl.py init {MACHINE['name']} {MACHINE['address']}")
    k = os.environ.get("XPCTL_KEY")
    if k:
        return k.strip().encode()
    p = Path(os.environ.get("XPCTL_KEY_FILE") or config_dir() / "key")
    if p.exists():
        return p.read_bytes().strip()
    raise Abort(EXIT_USAGE, f"Kein Passwort: xpctl.py init NAME ADRESSE aufrufen, XPCTL_KEY setzen oder Datei {p} anlegen "
                "(XPCTL_KEY_FILE ändert den Pfad).")


def _keepalive(sock):
    """Notice a machine that vanished (power off, cable) after about a minute, also during ops without a limit."""
    sock.setsockopt(socket.SOL_SOCKET, socket.SO_KEEPALIVE, 1)
    idle = getattr(socket, "TCP_KEEPIDLE", None) or getattr(socket, "TCP_KEEPALIVE", None)
    if idle is None and sys.platform == "darwin":
        idle = 0x10                                 # TCP_KEEPALIVE, has a name since Python 3.10
    for opt, val in ((idle, 30), (getattr(socket, "TCP_KEEPINTVL", None), 10), (getattr(socket, "TCP_KEEPCNT", None), 3)):
        if opt is not None:
            try:
                sock.setsockopt(socket.IPPROTO_TCP, opt, val)
            except OSError:
                pass                                # the system keeps its own interval


def connect(host: str, port: int, key: bytes) -> socket.socket:
    """Connect and log in. OSError: no TCP connection. Abort: connected, but no login."""
    limit = min(READ_TIMEOUT or 10, 10)
    sock = socket.create_connection((host, port), timeout=limit)
    try:
        with contextlib.suppress(OSError):          # macOS refuses it once the server hung up, the login says why
            sock.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
        _keepalive(sock)
        try:
            hello = recv_json(sock, login=True)
        except Lost:
            raise Abort(EXIT_LOCKED, "xpserver nimmt gerade keine Verbindung an: gesperrt (Tray-Menü auf dem XP) "
                        "oder diese Adresse ist nicht erlaubt (allow in xpserver.json)") from None
        cnonce = os.urandom(16).hex()
        send_json(sock, {"auth": mac(key, b"client", hello["nonce"]), "cnonce": cnonce})
        resp = recv_json(sock, login=True)
        if not resp.get("ok"):
            raise Abort(EXIT_AUTH, "Anmeldung abgelehnt (falsches Passwort?)")
        if not hmac.compare_digest(resp.get("auth", ""), mac(key, b"server", cnonce)):
            raise Abort(EXIT_AUTH, "Server konnte sich nicht ausweisen, Abbruch.")
    except BaseException:
        sock.close()
        raise
    return sock


def _last_host_file(name=None):
    """Address and time of the last contact, over all machines or with one of hosts.ini."""
    return config_dir() / "last" / name if name else config_dir() / "last-host"


def remember_host(host, port):
    try:
        names = [MACHINE["name"]] if MACHINE else [n for n, m in machines().items() if (m["address"], m["port"]) == (host, port)]
    except Abort:
        names = []                                  # broken hosts.ini, but nobody asked for a name
    for f in (_last_host_file(), *map(_last_host_file, names)):
        try:
            f.parent.mkdir(parents=True, exist_ok=True)
            f.write_text(f"{host}:{port} {time.strftime('%Y-%m-%d %H:%M')}\n", encoding="utf-8")
        except OSError:
            pass                                    # only a hint for the next error message


def last_contact(name=None):
    """(address:port, time) of the last contact, None if there was none."""
    try:
        addr, when = _last_host_file(name).read_text(encoding="utf-8").strip().split(" ", 1)
    except (OSError, ValueError):
        return None
    return addr, when


def last_host():
    """Hint for error messages: the address that worked last, "" if none is known."""
    last = last_contact(MACHINE and MACHINE["name"])
    return f" Zuletzt erreichbar: {last[0]} am {last[1]}." if last else ""


def open_connection(host, port, key):
    """connect() for a command: no connection is an Abort with the reason, a good one is remembered."""
    try:
        sock = connect(host, port, key)
    except OSError as e:
        raise unreachable(host, port, e) from e
    remember_host(host, port)
    return sock


def read_password(prompt):
    """From the terminal without echo, or the first line of stdin if that is a file or a pipe. Never an argument."""
    if sys.stdin is None or not sys.stdin.isatty():
        return sys.stdin.readline().strip() if sys.stdin else ""
    import getpass
    return getpass.getpass(prompt).strip()


def cmd_init(args):
    """Save a machine in hosts.ini and its password in NAME.key, then ping it. A refused password saves nothing."""
    global MACHINE
    name, address = args.name, args.address
    if not MACHINE_NAME.fullmatch(name):
        raise Abort(EXIT_USAGE, f"'{name}' geht nicht als Name: Buchstaben, Ziffern, Punkt, _ und -, z. B. usagi")
    if not re.fullmatch(r"\w[\w.-]*", address):
        raise Abort(EXIT_USAGE, f"'{address}' ist keine Adresse, z. B. 192.168.1.50 (Port davor: xpctl.py --port N init ...)")
    old = machines().get(name)
    port = args.port or (old["port"] if old else env_port())
    has_key = bool(old and old["key_file"] and old["key_file"].exists())
    typed = read_password(f"Passwort für {name}{' (leer: das gespeicherte behalten)' if has_key else ''}: ").encode()
    if not typed and not has_key:
        raise Abort(EXIT_USAGE, "Kein Passwort eingegeben, nichts gespeichert")
    fields = {"address": address, "port": port}
    if typed:
        fields["key_file"] = f"{name}.key"
    if args.shots:
        fields["shots"] = Path(args.shots).expanduser().absolute()
    MACHINE = {"name": name, **(old or {})}

    failed = sock = None
    try:
        sock = open_connection(address, port, typed or old["key_file"].read_bytes().strip())
    except Abort as e:
        if e.code == EXIT_AUTH:
            raise Abort(e.code, f"{e} Nichts gespeichert.") from None
        failed = e
    with sock or contextlib.nullcontext():
        if typed:
            _write_private(config_dir() / f"{name}.key", typed)
        save_machine(name, fields)
        if failed:
            raise Abort(failed.code, f"{failed} {name} ist trotzdem gespeichert, das Passwort ist ungeprüft.")
        print(f"{name} gespeichert in {config_dir() / 'hosts.ini'}, Aufruf: xpctl.py -m {name} BEFEHL")
        rc = cmd_ping(sock, args)
        with contextlib.suppress(Abort):
            send_json(sock, {"op": "bye"})
        return rc


def cmd_machines(args):
    rows = []
    for name, m in machines().items():
        last = last_contact(name)
        rows.append({"name": name, "address": m["address"], "port": m["port"], "last_contact": last and last[1],
                     "last_address": last and last[0], "key_file": m["key_file"] and str(m["key_file"]),
                     "shots": m["shots"] and str(m["shots"])})
    if args.json:
        print(json.dumps(rows, ensure_ascii=False, indent=2))
        return 0
    if not rows:
        print("noch kein Rechner gespeichert: xpctl.py init NAME ADRESSE")
    wide = max((len(r["name"]) for r in rows), default=0)
    for r in rows:
        here = f"{r['address']}:{r['port']}"
        last = f"zuletzt erreichbar {r['last_contact']}" if r["last_contact"] else "noch nie erreicht"
        moved = f" unter {r['last_address']}" if r["last_address"] not in (None, here) else ""
        print(f"{r['name']:<{wide}}  {here:<21}  {last}{moved}")
    return 0


def _out(*cmd):
    """(exit code, output) of a short local command, (1, "") if it is missing or too slow."""
    import subprocess
    try:
        r = subprocess.run(cmd, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, timeout=3)
        return r.returncode, r.stdout.decode("ascii", "replace")
    except (OSError, subprocess.TimeoutExpired):
        return 1, ""


def host_trace(host):
    """Sign of life after a TCP time-out: "ping", "arp" or "". XP's firewall drops packets to closed ports and pings,
    then only the ARP entry, which the connection attempt just asked for, shows that the machine is there."""
    if _out("ping", "-n" if os.name == "nt" else "-c", "1", host)[0] == 0:
        return "ping"
    try:
        ip = socket.gethostbyname(host)
    except OSError:
        return ""
    for arp in ("arp", "/usr/sbin/arp"):
        if re.search(r"\b[0-9a-f]{1,2}([:-][0-9a-f]{1,2}){5}\b", _out(arp, "-a" if os.name == "nt" else "-n", ip)[1], re.I):
            return "arp"
    return ""


def unreachable(host, port, e):
    """Why there is no TCP connection, as an Abort."""
    if isinstance(e, socket.gaierror):
        why = f"der Name {host} lässt sich nicht auflösen"
    elif isinstance(e, ConnectionRefusedError):
        why = f"der Rechner antwortet, aber auf Port {port} lauscht nichts (läuft xpserver?)"
    else:
        why = {"ping": f"der Rechner antwortet auf ping, aber nicht auf Port {port} (läuft xpserver, Firewall?)",
               "arp": f"der Rechner ist im Netz (ARP), aber Port {port} schweigt (läuft xpserver, Firewall, oder gerade erst aus?)",
               "": "der Rechner antwortet gar nicht (aus, im Ruhezustand oder andere Adresse?)"}[host_trace(host)]
    return Abort(EXIT_UNREACHABLE, f"keine Verbindung zu {host}:{port}: {why}.{last_host()}")


def cmd_ping(sock, args):
    send_json(sock, {"op": "ping"})
    r = recv_json(sock)
    for k, v in r.items():
        if k != "ok":
            print(f"{k}: {v}")
    return 0


def cmd_run(sock, args):
    req = {"op": "run", "cmd": " ".join(args.command), "timeout": args.timeout}
    if args.cwd:
        req["cwd"] = args.cwd
    if args.detach:
        req["detach"] = True
    send_json(sock, req)
    r = recv_json(sock)
    if not r.get("ok"):
        print("Fehler:", r.get("error"), file=sys.stderr)
        return 1
    if r.get("detached"):
        print(f"gestartet (pid {r['pid']}, das ist die cmd.exe; Exit-Code und Ausgabe behält nur: start EXE)")
        return 0
    sys.stdout.write(r["stdout"])
    sys.stderr.write(r["stderr"])
    if r["timed_out"]:
        print(f"[Timeout nach {args.timeout:g}s, Prozess beendet]", file=sys.stderr)
        return 124
    return r["exit"]


def cmd_start(sock, args):
    req = {"op": "start", "exe": args.exe, "args": args.args, "cwd": args.cwd}
    if args.limit:
        req["limit"] = math.ceil(args.limit)
    r = rpc(sock, req)
    if r is None:
        return 1
    if args.json:
        print(json.dumps(r, ensure_ascii=False))
    else:
        print(f"{r['id']}  pid {r['pid']}  {r['exe']}")
    return 0


NTSTATUS = {0xC0000005: "Zugriffsverletzung", 0xC0000094: "Division durch 0", 0xC00000FD: "Stapelüberlauf",
            0xC0000135: "DLL fehlt", 0xC0000139: "Funktion fehlt in einer DLL", 0xC0000142: "DLL-Start fehlgeschlagen",
            0xC000013A: "Strg+C", 0xC0000409: "Stapel beschädigt", 0x80000003: "Haltepunkt",
            0xC0000006: "Lesefehler beim Nachladen", 0xC000001D: "ungültiger Befehl", 0xC000007B: "falsches Programmformat",
            0xC0000095: "Ganzzahl-Überlauf", 0xC0000096: "privilegierter Befehl", 0xC0000138: "Ordinal fehlt in einer DLL",
            0xC0000374: "Heap beschädigt", 0xC0150002: "Side-by-Side-Baugruppe fehlt"}


def job_line(j):
    """State of one job on one line, e.g. "j3  exit 3  0.4 s  C:\\x\\game.exe -w"."""
    code = j["exit"]
    text = "exit ?" if code is None else f"exit {code}"
    if code is not None and code < 0:
        code &= 0xFFFFFFFF
        text += f" (0x{code:08X}{', ' + NTSTATUS[code] if code in NTSTATUS else ''})"
    state = {"running": "läuft", "killed": f"beendet, Zeitlimit {j.get('limit')} s" if j.get("expired") else "beendet per --kill", "lost": "zu Ende, Exit-Code verloren (Server lief nicht)"}.get(j["state"], text)
    return f"{j['id']}  {state}  pid {j['pid']}  {j['started']}  {j['seconds']:g} s  {' '.join([j['exe'], *j['args']])}"


def cmd_job(sock, args):
    """Exit 0 also for a program that failed: its exit code is in the text and in --json."""
    if args.list:
        r = rpc(sock, {"op": "job"})
    else:
        r = rpc(sock, {"op": "job", "id": args.id, "tail": args.tail, "kill": args.kill})
    if r is None:
        return 1
    if args.json:
        print(json.dumps(r, ensure_ascii=False, indent=2))
        return 0
    if args.list:
        for j in r["jobs"]:
            print(job_line(j) + (f"  ({len(j['procs'])} Prozesse)" if j["procs"] else ""))
        if not r["jobs"]:
            print("keine Jobs")
        return 0
    print(job_line(r))
    if r["procs"]:
        print("Prozesse: " + ", ".join(f"{p['name']} {p['pid']}" for p in r["procs"]))
    for name in ("stdout", "stderr"):
        o = r[name]
        if o["size"]:
            print(f"--- {name}, {_size(o['size'])}, {o['path']}")
            print("\n".join(o["lines"]))
    return 0


def _send_file(sock, src, remote, mkdir=False):
    """One put: (error text or None, server's last answer, bytes sent, their md5)."""
    size = src.stat().st_size
    with src.open("rb") as f:
        send_json(sock, {"op": "put", "path": remote, "size": size, "name": src.name, "mkdir": mkdir})
        r = recv_json(sock)
        if not r.get("ready"):
            return r.get("error") or "?", r, 0, None
        h, md5, left = hashlib.sha256(), hashlib.md5(), size
        while left:
            data = f.read(min(CHUNK, left))
            if not data:
                raise Abort(EXIT_FAILED, f"{src} wurde beim Senden kürzer")
            h.update(data)
            md5.update(data)
            send_frame(sock, data)
            left -= len(data)
    r = recv_json(sock)
    if not r.get("ok"):
        return r.get("error") or "?", r, size, None
    if r["sha256"] != h.hexdigest():
        return "Prüfsumme stimmt nicht!", r, size, None
    return None, r, size, md5.hexdigest()


def since_arg(text):
    """--since: 30s, 10m, 2h, 1d back from now (seconds, the server counts from its own clock), else a local time on the XP machine."""
    m = re.fullmatch(r"(\d+(?:\.\d+)?)([smhd])", text)
    return float(m[1]) * {"s": 1, "m": 60, "h": 3600, "d": 86400}[m[2]] if m else text


def code_text(code, name):
    """0xC0000005 STATUS_ACCESS_VIOLATION (Zugriffsverletzung)"""
    german = NTSTATUS.get(int(code, 16))
    return " ".join([code, *([name] if name else []), *([f"({german})"] if german else [])])


def print_crash(r):
    for c in r["crashes"]:
        print(f"{c['time']}  {c['exe']}  pid {c['pid']}  {code_text(c['code'], c['name'])}")
        where = f"{c['module']} + {c['offset']}" if c["module"] else "in keinem Modul"
        print(f"  Stelle: {where}  (Adresse {c['address'] or '?'}{', ' + c['function'] if c['function'] else ''})")
        if c["fault"]:
            print(f"  Befehl: {c['fault']}")
        for f in c["stack"]:
            print(f"    {f}")
    for e in r["events"]:
        print(f"{e['time']}  Ereignis {e['source']} {e['id']}: {one(e['text'], 300)}")
    for j in r["jobs"]:
        print("Job " + job_line(j) + (f"  {j['name']}" if j["name"] else ""))
    d = r["dump"]
    if d:
        print(f"Dump: {d['path']}  {_size(d['size'])}  {d['time']}  {d['exe'] or 'Programm unbekannt'}")
    i = r["imports"]
    if i:
        for m in i["dlls"]:
            print(f"DLL fehlt: {m['dll']}  (gebraucht von {m['by']})")
        for m in i["functions"]:
            print(f"Funktion fehlt: {m['dll']}!{m['function']}  (gebraucht von {m['by']})")
        for m in i["broken"]:
            print(f"nicht ladbar: {m['path']}: {m['why']}")
        if not (i["dlls"] or i["functions"] or i["broken"]):
            print(f"Importe vollständig: {i['exe']} ({i['modules']} Module)")
    for n in r["notes"]:
        print("Hinweis: " + n)
    if not (r["crashes"] or r["events"] or r["jobs"]):
        print(f"kein Absturz seit {r['since']}")
    if not r["setup"]:
        print("(crash --setup ist nicht aktiv, Dr. Watson läuft mit den Einstellungen des Rechners)")


def cmd_crash(sock, args):
    if args.setup or args.undo:
        r = rpc(sock, {"op": "crash", "action": "setup" if args.setup else "undo"})
        if r is None:
            return 1
        if args.json:
            print(json.dumps(r, ensure_ascii=False, indent=2))
        elif args.setup:
            print(f"Dr. Watson ist der Debugger, Dump und Log nach {r['dumps']}, alte Werte in {r['backup']}" + ("" if r["first"] else " (vom ersten --setup)"))
        else:
            print(f"{r['restored']} Registry-Werte wie vorher, {r['dumps']} bleibt liegen")
        return 0
    r = rpc(sock, {"op": "crash", "since": since_arg(args.since), "exe": args.exe})
    if r is None:
        return 1
    if args.json:
        print(json.dumps(r, ensure_ascii=False, indent=2))
    else:
        print_crash(r)
    if not args.get:
        return 0
    d = r["dump"]
    if not d:
        print("kein Dump da" + (f" von {args.exe}" if args.exe else ""), file=sys.stderr)
        return 1
    folder = Path(args.get)
    folder.mkdir(parents=True, exist_ok=True)
    name = re.split(r"[\\/]", d["exe"])[-1] + f"-{d['pid']}" if d["exe"] else "user"
    args.remote, args.local = d["path"], str(folder / f"{name}.dmp")
    with contextlib.redirect_stdout(sys.stderr if args.json else sys.stdout):
        return cmd_get(sock, args)


def _recv_file(sock, remote, dst):
    """One get, dst is only written when everything arrived: (error text or None, size, md5)."""
    send_json(sock, {"op": "get", "path": remote})
    r = recv_json(sock)
    if not r.get("ready"):
        return r.get("error") or "?", 0, None
    size = r["size"]
    h, md5, got = hashlib.sha256(), hashlib.md5(), 0
    part = dst.with_name(dst.name + ".part")
    with part.open("wb") as f:
        while got < size:
            data = recv_frame(sock)
            f.write(data)
            h.update(data)
            md5.update(data)
            got += len(data)
    r = recv_json(sock)
    if not r.get("ok") or r["sha256"] != h.hexdigest():
        part.unlink()
        return r.get("error") or "Prüfsumme stimmt nicht!", size, None
    part.replace(dst)
    return None, size, md5.hexdigest()


def cmd_put(sock, args):
    src = Path(args.local)
    if not src.is_file():
        raise Abort(EXIT_USAGE, f"keine Datei: {src}")
    error, r, size, _ = _send_file(sock, src, args.remote, args.mkdir)
    if error:
        print("Fehler:", error, file=sys.stderr)
        return 1
    print(f"{size} Bytes -> {r['target']} (sha256 ok)")
    return 0


def cmd_get(sock, args):
    dst = Path(args.local)
    if dst.is_dir():
        dst = dst / args.remote.replace("\\", "/").rsplit("/", 1)[-1]
    error, size, _ = _recv_file(sock, args.remote, dst)
    if error:
        print("Fehler:", error, file=sys.stderr)
        return 1
    note_file(dst)
    print(f"{size} Bytes -> {dst} (sha256 ok)")
    return 0


# ---------- bench ----------

def cmd_bench(sock, args):
    """How long the usual commands take and how fast files travel. Leaves nothing on the XP machine."""
    rows = []

    def measure(what, n, fn, size=0):
        took = []
        for _ in range(n):
            t = time.perf_counter()
            error = fn()
            took.append((time.perf_counter() - t) * 1000)
            if error:
                raise Abort(EXIT_FAILED, f"{what}: {error}")
        ms = statistics.median(took)
        row = {"what": what, "n": n, "ms": round(ms, 1), "min": round(min(took), 1), "max": round(max(took), 1),
               "mb_s": round(size / 1e6 / (ms / 1000), 2) if size else None}
        rows.append(row)
        if not args.json:
            speed = f"{row['mb_s']:>9.2f}" if size else ""
            print(f"{what:<28}{n:>4}{row['ms']:>10.1f}{row['min']:>10.1f}{row['max']:>10.1f}{speed}", flush=True)

    def ask(s, op):
        send_json(s, {"op": op})
        r = recv_json(s)
        return None if r.get("ok") else r.get("error") or "?"

    def login(then=None):
        with connect(args.host, args.port, load_key()) as s:
            error = then and ask(s, then)
            send_json(s, {"op": "bye"})
            return error

    send_json(sock, {"op": "ping"})
    server = recv_json(sock)
    if not args.json:
        print(f"{server['host']}, xpserver v{server['version']}, {args.host}:{args.port}. Zeiten in ms, Median, 1 MB = 10^6 Bytes")
        print(f"{'':<28}{'n':>4}{'ms':>10}{'min':>10}{'max':>10}{'MB/s':>9}")
    measure("connect + login", 20, login)
    measure("ping, one connection", 20, lambda: ask(sock, "ping"))
    measure("ping, new connection each", 20, lambda: login("ping"))
    measure("ui", 5, lambda: ask(sock, "ui"))
    for name, scale in (("shot 0.5", 0.5), ("shot full", 1.0)):
        measure(name, 5, lambda: _recv_shot(sock, {"op": "shot", "scale": scale, "source": "gdi"})[1])

    remote = f"{server['script'].rpartition(chr(92))[0]}\\xpctl-bench-{os.urandom(4).hex()}.tmp"
    with tempfile.TemporaryDirectory(prefix="xpctl-bench-") as tmp:
        src, dst = Path(tmp) / "out", Path(tmp) / "in"
        try:
            for mb in args.mb:
                with src.open("wb") as f:                   # random: nothing on the way can compress it
                    for _ in range(mb):
                        f.write(os.urandom(10 ** 6))
                n = 3 if mb <= 10 else 1
                measure(f"put {mb} MB", n, lambda: _send_file(sock, src, remote)[0], mb * 10 ** 6)
                measure(f"get {mb} MB", n, lambda: _recv_file(sock, remote, dst)[0], mb * 10 ** 6)
        finally:
            with contextlib.suppress(Abort, OSError, ValueError), connect(args.host, args.port, load_key()) as s:
                send_json(s, {"op": "rm", "paths": [remote, remote + ".part"], "force": True})     # the old one may hang in a transfer
                recv_json(s)
    if args.json:
        print(json.dumps({"host": server["host"], "address": args.host, "server": server["version"], "rows": rows}, ensure_ascii=False))
    return 0


# ---------- sync, fetch ----------
# Names are relative to the folder, with \\ and in NFC (macOS may hand out decomposed umlauts). Windows ignores case,
# so files are matched by _key(name).

BAD_NAME = re.compile(r'[<>:"/\\|?*\x00-\x1f]|[. ]$|^(con|prn|aux|nul|com[1-9]|lpt[1-9])(\.|$)', re.I)


def _key(name):
    return name.lower()


def _parents(key):
    parts = key.split("\\")
    return ["\\".join(parts[:i]) for i in range(1, len(parts))]


def _excluded(name, globs):
    """A glob counts for the path from the root and for every single folder or file name, so *.pdb, .git and data/cache work."""
    key = _key(name)
    tries = [p.replace("\\", "/") for p in [*_parents(key), key, *key.split("\\")]]
    return any(fnmatch.fnmatchcase(t, g.replace("\\", "/").rstrip("/").lower()) for g in globs for t in tries)


def _remote_root(path):
    root = path.replace("/", "\\").rstrip("\\")
    if not re.match(r"[A-Za-z]:(\\|$)|\\\\[^\\]+\\[^\\]", root) or path[1:].startswith(":") and path[2:3] not in ("\\", "/") \
            or ".." in root.split("\\"):
        raise Abort(EXIT_USAGE, f"REMOTE muss ein voller Pfad ohne .. sein, z. B. C:\\Games\\Spiel: {path}")
    return root


def _local_files(root, globs):
    """{key: (name, path)} of everything below root. Aborts on names that Windows cannot store or would take as a path."""
    files = {}

    def fail(e):
        raise e

    for folder, dirs, names in os.walk(root, onerror=fail):
        rel = Path(folder).relative_to(root).parts
        for d in sorted(dirs):
            if (Path(folder) / d).is_symlink() and not _excluded("\\".join([*rel, d]), globs):
                print(f"übersprungen, Link auf einen Ordner: {Path(folder) / d}", file=sys.stderr)
        for n in sorted(names):
            parts = [unicodedata.normalize("NFC", p) for p in (*rel, n)]
            name = "\\".join(parts)
            if _excluded(name, globs):
                continue
            path = Path(folder) / n
            if any(BAD_NAME.search(p) for p in parts):
                raise Abort(EXIT_FAILED, f"dieser Name geht unter Windows nicht: {path} (--exclude lässt ihn weg)")
            if _key(name) in files:
                raise Abort(EXIT_FAILED, f"zwei Dateien, für Windows derselbe Name: {files[_key(name)][1]} und {path}")
            if not path.is_file():
                raise Abort(EXIT_FAILED, f"keine lesbare Datei: {path} (--exclude lässt sie weg)")
            files[_key(name)] = (name, path)
    return files


def _md5(path):
    h = hashlib.md5()
    with path.open("rb") as f:
        for data in iter(lambda: f.read(CHUNK), b""):
            h.update(data)
    return h.hexdigest()


def _manifest(sock, root, only, globs, force=False):
    """Answer of the op manifest without the excluded names. files, dirs, links and errors become dicts by key."""
    req = {"op": "manifest", "path": root if len(root) > 2 else root + "\\", "only": only}
    if force:
        req["force"] = True
    send_json(sock, req)
    r = recv_json(sock)
    if not r.get("ok"):
        raise Abort(EXIT_FAILED, r.get("error") or "?")
    for k in ("files", "errors"):
        r[k] = {_key(f["name"]): f for f in r[k] if not _excluded(f["name"], globs)}
    for k in ("dirs", "links"):
        r[k] = {_key(n): n for n in r[k] if not _excluded(n, globs)}
    return r


def _plan(kind, names, sizes=None):
    for i, n in enumerate(names):
        print(f"{kind:9}  {n}" + (f"  ({_size(sizes[i])})" if sizes else ""))


def _report(problems):
    for name, why in problems:
        print(f"FEHLER     {name}: {why}", file=sys.stderr)
    return 1 if problems else 0


def cmd_sync(sock, args):
    src, root, globs = Path(args.local), _remote_root(args.remote), args.exclude
    if not src.is_dir():
        raise Abort(EXIT_USAGE, f"kein Ordner: {src}")
    if args.delete and len(root) == 2:
        raise Abort(EXIT_USAGE, f"--delete nicht auf ein ganzes Laufwerk ({root})")
    local = _local_files(src, globs)
    if args.delete and not local:
        raise Abort(EXIT_USAGE, f"{src} ist leer, --delete würde alles in {root} löschen")
    names = [name for name, _ in local.values()]
    before = _manifest(sock, root, names, globs)
    remote = before["files"]
    for key, (name, _) in local.items():
        for p in [*_parents(key), key]:
            if p in before["links"]:
                raise Abort(EXIT_FAILED, f"{before['links'][p]} ist auf dem XP eine Verknüpfung (Junction), {name} läge außerhalb von {root}")
        if key in before["dirs"]:
            raise Abort(EXIT_FAILED, f"{name} ist hier eine Datei, auf dem XP ein Ordner")
        for p in _parents(key):
            if p in remote:
                raise Abort(EXIT_FAILED, f"{remote[p]['name']} ist hier ein Ordner, auf dem XP eine Datei")

    want = {}                                           # key -> md5 the file must have on the XP machine afterwards
    new, changed = [], []
    for key, (_, path) in local.items():
        have = remote.get(key)
        if have is None:
            new.append(key)
            continue
        if have.get("size") == path.stat().st_size:
            want[key] = _md5(path)
            if want[key] == have.get("md5"):
                continue
        changed.append(key)
    extra = [k for k in remote if k not in local]
    if args.dry_run:
        for kind, keys in (("neu", new), ("geändert", changed)):
            _plan(kind, [local[k][0] for k in keys], [local[k][1].stat().st_size for k in keys])
        if args.delete:
            _plan("gelöscht", [remote[k]["name"] for k in extra])

    problems = [(e["name"] or root, e["error"]) for e in before["errors"].values()]
    failed, sent, total, deleted = set(), 0, 0, 0
    if not args.dry_run:
        for kind, keys in (("neu", new), ("geändert", changed)):
            for key in keys:
                name, path = local[key]
                error, _, size, want[key] = _send_file(sock, path, f"{root}\\{name}", True)
                total += size
                if error:
                    problems.append((name, error))
                    failed.add(key)
                else:
                    sent += 1
                    _plan(kind, [name], [size])
        if args.delete:
            for i in range(0, len(extra), 200):
                part = extra[i:i + 200]
                send_json(sock, {"op": "rm", "paths": [f"{root}\\{remote[k]['name']}" for k in part], "force": True})
                r = recv_json(sock)
                gone = {_key(p) for p in r.get("removed") or []}
                for k in part:
                    if _key(f"{root}\\{remote[k]['name']}") in gone:
                        deleted += 1
                        _plan("gelöscht", [remote[k]["name"]])
                if not r.get("ok"):
                    problems.append(("löschen", r.get("error") or "?"))
        if new or changed or deleted:                   # look again: the XP machine may have written meanwhile
            after = _manifest(sock, root, names, globs)
            for key, (name, _) in local.items():
                now = after["files"].get(key)
                if key in failed or now and now.get("md5") == want[key]:
                    continue
                problems.append((name, "während des Abgleichs auf dem XP " + ("gelöscht" if now is None else "geändert")
                                 + (f" ({now['error']})" if now and now.get("error") else "")))
            if args.delete:
                problems += [(f["name"], "während des Abgleichs auf dem XP dazugekommen")
                             for k, f in after["files"].items() if k not in local and k not in remote]
    if args.dry_run:
        line = f"Probelauf: {len(new)} neu, {len(changed)} geändert, {len(extra) if args.delete else 0} zu löschen"
    else:
        line = f"{sent} gesendet ({_size(total)}), {deleted} gelöscht"
    line += f", {len(local) - len(new) - len(changed)} unverändert"
    if extra and not args.delete:
        line += f", {len(extra)} nur auf dem XP (bleiben, --delete löscht sie)"
    rc = _report(problems)
    print(f"{line} -> {root}" + (f", {len(problems)} Fehler" if problems else ""))
    return rc


def cmd_fetch(sock, args):
    root, dst, globs = _remote_root(args.remote), Path(args.local), args.exclude
    if dst.exists() and not dst.is_dir():
        raise Abort(EXIT_USAGE, f"kein Ordner: {dst}")
    before = _manifest(sock, root, [], globs, args.force)
    if not before["exists"]:
        raise Abort(EXIT_FAILED, f"gibt es nicht: {root}")
    files, paths = before["files"], {}
    for key, f in files.items():
        parts = f["name"].split("\\")
        if any(p in ("", ".", "..") or re.search(r"[/:\x00]", p) for p in parts):
            raise Abort(EXIT_FAILED, f"unerlaubter Name vom Server: {f['name']!r}")
        paths[key] = dst.joinpath(*parts)
        if dst.resolve() not in paths[key].parent.resolve().parents and dst.resolve() != paths[key].parent.resolve():
            raise Abort(EXIT_FAILED, f"{paths[key].parent} führt aus {dst} hinaus (Link)")
        if paths[key].is_dir():
            raise Abort(EXIT_FAILED, f"{f['name']} ist auf dem XP eine Datei, hier ein Ordner")
    # md5 only where the size alone cannot tell
    maybe = [k for k, f in files.items() if paths[k].is_file() and paths[k].stat().st_size == f.get("size")]
    hashes = _manifest(sock, root, [files[k]["name"] for k in maybe], globs, args.force)["files"] if maybe else {}
    want = {}
    for k in maybe:
        md5 = _md5(paths[k])
        if hashes.get(k, {}).get("md5") == md5:
            want[k] = md5
    same = len(want)
    problems = [(e["name"] or root, e["error"]) for e in before["errors"].values()]
    problems += [(f["name"], f["error"]) for f in files.values() if f.get("error")]
    todo = [k for k, f in files.items() if k not in want and not f.get("error")]
    for name in before["links"].values():
        print(f"übersprungen, Verknüpfung (Junction): {name}", file=sys.stderr)
    got = total = 0
    for k in todo:
        kind, name = "geändert" if paths[k].exists() else "neu", files[k]["name"]
        if args.dry_run:
            _plan(kind, [name], [files[k]["size"]])
            continue
        paths[k].parent.mkdir(parents=True, exist_ok=True)
        error, size, md5 = _recv_file(sock, f"{root}\\{name}", paths[k])
        total += size
        if error:
            problems.append((name, error))
            continue
        got += 1
        want[k] = md5
        _plan(kind, [name], [size])
    if got:                                             # look again: a log may have grown meanwhile
        after = _manifest(sock, root, [files[k]["name"] for k in want], globs, args.force)["files"]
        for k, md5 in want.items():
            if after.get(k, {}).get("md5") != md5:
                problems.append((files[k]["name"], "während des Holens auf dem XP " + ("geändert" if k in after else "gelöscht")
                                 + ", hier liegt der Stand davor"))
        problems += [(f["name"], "während des Holens auf dem XP dazugekommen") for k, f in after.items() if k not in files]
    line = f"Probelauf: {len(todo)} zu holen" if args.dry_run else f"{got} geholt ({_size(total)})"
    rc = _report(problems)
    print(f"{line}, {same} unverändert -> {dst}" + (f", {len(problems)} Fehler" if problems else ""))
    return rc


SERVER_DIR = Path(__file__).resolve().parent.parent / "server"


def default_server_exe():
    """Gebaute xpserver.exe: server/dist (build.sh) oder server/bin/Release/net35 (dotnet build)."""
    for p in (SERVER_DIR / "dist" / "xpserver.exe", SERVER_DIR / "bin" / "Release" / "net35" / "xpserver.exe"):
        if p.exists():
            return p
    return None


def is_net(ping):
    return ping.get("kind") == "net"


def wait_for_server(host, port, want_sha=None, want_net=None, seconds=40):
    """Wartet, bis der Server wieder antwortet. Liefert die ping-Antwort oder None."""
    key = load_key()
    deadline = time.time() + seconds
    time.sleep(1.5)
    while time.time() < deadline:
        try:
            with connect(host, port, key) as s2:
                send_json(s2, {"op": "ping"})
                after = recv_json(s2)
                send_json(s2, {"op": "bye"})
        except (OSError, Abort) as e:
            if getattr(e, "code", None) == EXIT_AUTH:
                raise
            time.sleep(1)
            continue
        if want_net is not None and is_net(after) != want_net:
            time.sleep(1)
            continue
        return after
    return None


def cmd_update(sock, args):
    send_json(sock, {"op": "ping"})
    before = recv_json(sock)
    if "sha256" not in before:
        print("Der Server auf dem XP ist v1 und kennt kein update. Einmal von Hand "
              "xpserver.py + xpserver.bat auf den XP-Rechner kopieren und neu starten.",
              file=sys.stderr)
        return 1
    if args.file:
        src = Path(args.file)
    elif is_net(before):
        src = default_server_exe()
        if src is None:
            print("Keine gebaute xpserver.exe gefunden. Erst bauen: cd server && ./build.sh", file=sys.stderr)
            return 1
    else:
        src = SERVER_DIR / "legacy-python" / "xpserver.py"
        print("Hinweis: auf dem XP läuft noch der alte Python-Server. Umstieg auf den .NET-Server: xpctl.py migrate",
              file=sys.stderr)
    if is_net(before) and src.suffix.lower() != ".exe":
        print(f"Der Server ist die .NET-Version, {src.name} passt nicht (xpserver.exe schicken).", file=sys.stderr)
        return 1
    if not is_net(before) and src.suffix.lower() == ".exe":
        print("Der Python-Server kann sich nicht durch eine Exe ersetzen. Dafür gibt es: xpctl.py migrate", file=sys.stderr)
        return 1
    data = src.read_bytes()
    want = hashlib.sha256(data).hexdigest()
    if before["sha256"] == want and not args.force:
        print(f"Server ist schon auf Stand (v{before['version']}, sha256 {want[:12]}), nichts zu tun.")
        return 0
    send_json(sock, {"op": "update", "size": len(data), "sha256": want})
    r = recv_json(sock)
    if not r.get("ready"):
        print("Fehler:", r.get("error"), file=sys.stderr)
        return 1
    for i in range(0, len(data), CHUNK):
        send_frame(sock, data[i:i + CHUNK])
    r = recv_json(sock)
    if not r.get("ok"):
        print("Fehler:", r.get("error"), file=sys.stderr)
        return 1
    print(f"eingespielt (v{before['version']} -> {src.name}), warte auf Neustart ...")
    sock.close()
    after = wait_for_server(args.host, args.port)
    if after is None:
        print("Server nach 40 s nicht wieder erreichbar, siehe xpserver.log auf dem XP.", file=sys.stderr)
        return 1
    if after["sha256"] == want:
        print(f"neu gestartet, läuft v{after['version']} (sha256 {want[:12]})")
        return 0
    print(f"Server läuft, aber mit alter/anderer Version (v{after['version']}): "
          "vermutlich Rollback nach Startfehler, siehe xpserver.log auf dem XP.", file=sys.stderr)
    return 1


def _put_bytes(sock, data, path):
    send_json(sock, {"op": "put", "path": path, "size": len(data), "name": path.rsplit("\\", 1)[-1]})
    r = recv_json(sock)
    if not r.get("ready"):
        raise RuntimeError(f"put {path}: {r.get('error')}")
    for i in range(0, len(data), CHUNK):
        send_frame(sock, data[i:i + CHUNK])
    r = recv_json(sock)
    if not r.get("ok") or r.get("sha256") != hashlib.sha256(data).hexdigest():
        raise RuntimeError(f"put {path}: {r.get('error') or 'Prüfsumme falsch'}")


def _run(sock, cmd, timeout=60):
    r = rpc(sock, {"op": "run", "cmd": cmd, "timeout": timeout})
    if r is None:
        raise RuntimeError(f"run fehlgeschlagen: {cmd}")
    return r


def cmd_migrate(sock, args):
    """Alter Python-Server -> .NET-Server (xpserver.exe) auf demselben Rechner und Port."""
    send_json(sock, {"op": "ping"})
    before = recv_json(sock)
    if is_net(before):
        print(f"Auf {args.host} läuft schon der .NET-Server (v{before['version']}). Für neue Versionen: xpctl.py update")
        return 0
    src = Path(args.file) if args.file else default_server_exe()
    if src is None or not src.exists():
        print("Keine gebaute xpserver.exe gefunden. Erst bauen: cd server && ./build.sh", file=sys.stderr)
        return 1
    folder = before["script"].rsplit("\\", 1)[0]
    exe = folder + "\\xpserver.exe"
    print(f"Python-Server v{before['version']} in {folder}")

    # Prozesse: python.exe mit xpserver.py und die cmd.exe der xpserver.bat-Schleife darüber
    r = rpc(sock, {"op": "ps", "filter": "python", "cmdline": True})
    py = [p for p in (r or {}).get("procs", []) if "xpserver.py" in (p.get("cmdline") or "")]
    if len(py) != 1:
        print(f"python.exe mit xpserver.py nicht eindeutig gefunden ({len(py)} Treffer), Abbruch.", file=sys.stderr)
        return 1
    pypid = py[0]["pid"]
    out = _run(sock, f"wmic process where ProcessId={pypid} get ParentProcessId /value")["stdout"]
    m = re.search(r"ParentProcessId=(\d+)", out)
    cmdpid = int(m.group(1)) if m else 0
    if cmdpid:
        out = _run(sock, f"wmic process where ProcessId={cmdpid} get CommandLine /value")["stdout"]
        if "xpserver.bat" not in out.lower():
            cmdpid = 0
    print(f"  python.exe PID {pypid}" + (f", xpserver.bat-Schleife PID {cmdpid}" if cmdpid else ", ohne .bat-Schleife"))

    # Dateien
    _put_bytes(sock, src.read_bytes(), exe)
    print(f"  {src.name} -> {exe}")
    has = _run(sock, f'if exist "{folder}\\xpserver.json" (echo json) & if exist "{folder}\\xpctl.key" (echo key)')["stdout"]
    if "json" not in has:
        ip = sock.getsockname()[0]
        net = args.allow or ".".join(ip.split(".")[:3]) + ".0/24"
        cfg = json.dumps({"allow": [net]}, indent=2) + "\n"
        _put_bytes(sock, cfg.encode("utf-8"), folder + "\\xpserver.json")
        print(f"  xpserver.json angelegt, erlaubt: {net}")
    if "key" not in has:
        _put_bytes(sock, load_key(), folder + "\\xpctl.key")
        print("  xpctl.key angelegt (Passwort einmalig unverschlüsselt im LAN übertragen)")

    # Firewall und Autostart
    fw = _run(sock, f'netsh firewall add allowedprogram program="{exe}" name=xpserver mode=ENABLE scope=SUBNET')
    print("  Firewall-Freigabe: " + (fw["stdout"].strip() or fw["stderr"].strip() or "?"))
    if not args.no_autostart:
        moved = []
        for hive, name in (("HKCU", "Startup"), ("HKLM", "Common Startup")):
            rr = rpc(sock, {"op": "reg", "key": f"{hive}\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Shell Folders",
                            "values": True, "recurse": 0})
            d = None
            for v in (rr or {}).get("tree", {}).get("values", []):
                if v.get("name") == name:
                    d = v.get("data")
            if not d:
                continue
            lst = rpc(sock, {"op": "ls", "path": d, "files_only": True})
            for e in (lst or {}).get("entries", []):
                pth = e.get("path", "")
                if not pth.lower().endswith((".bat", ".cmd")):
                    continue
                c = rpc(sock, {"op": "cat", "path": pth})
                if c and "xpserver.bat" in "\n".join(c.get("lines") or []).lower():
                    # Aus dem Autostart-Ordner heraus (dort würde Explorer jede Datei beim Login öffnen)
                    dst = folder + "\\autostart-alt-" + pth.rsplit("\\", 1)[-1] + ".txt"
                    _run(sock, f'move /y "{pth}" "{dst}"')
                    moved.append((pth, dst))
        _run(sock, f'reg add HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run /v xpserver /t REG_SZ /d "\\"{exe}\\"" /f')
        for a_, b_ in moved:
            print(f"  alter Autostart entfernt: {a_} -> {b_}")
        print("  Autostart: HKCU\\...\\Run\\xpserver -> xpserver.exe")

    # Umschalten: Hilfs-Batch beendet .bat-Schleife und Python und startet die Exe
    bat = "\r\n".join([
        "@echo off",
        "ping -n 3 127.0.0.1 >nul",
        f"taskkill /F /PID {cmdpid} >nul 2>&1" if cmdpid else "rem keine .bat-Schleife",
        f"taskkill /F /PID {pypid} >nul 2>&1",
        "ping -n 2 127.0.0.1 >nul",
        f'start "" /d "{folder}" "{exe}"',
        'del "%~f0"',
    ]) + "\r\n"
    helper = folder + "\\xpctl-migrate.bat"
    _put_bytes(sock, bat.encode("ascii"), helper)
    rpc(sock, {"op": "run", "cmd": f'"{helper}"', "detach": True})
    print("Umschalten ... (Python-Server wird beendet, xpserver.exe startet)")
    sock.close()
    after = wait_for_server(args.host, args.port, want_net=True, seconds=60)
    if after is None:
        print("Der .NET-Server meldet sich nicht. Auf dem XP nachsehen (xpserver.log, Symbol im Infobereich). "
              "Zurück zum alten Server: xpserver.bat starten.", file=sys.stderr)
        return 1
    print(f"fertig: .NET-Server v{after['version']} läuft ({after.get('runtime', '')}). "
          "Die alten Dateien (xpserver.py, xpserver.bat) können weg, wenn alles passt.")
    return 0


def rpc(sock, req):
    send_json(sock, req)
    r = recv_json(sock)
    if not r.get("ok"):
        print("Fehler:", r.get("error"), file=sys.stderr)
        return None
    return r


def one(s, n=90):
    s = " ".join(str(s).split())
    return s if len(s) <= n else s[:n - 1] + "…"


def center(r):
    return (r[0] + r[2]) // 2, (r[1] + r[3]) // 2


INTERACTIVE = {"button", "edit", "combobox", "comboboxex32", "listbox", "syslistview32",
               "systreeview32", "systabcontrol32", "richedit20a", "richedit20w", "richedit50w",
               "msctls_trackbar32", "msctls_updown32", "scrollbar"}
HIDE_TOP = {"progman", "shell_traywnd", "consolewindowclass"}


def cmd_ui(sock, args):
    req = {"op": "ui"}
    if args.hwnd:
        req["hwnd"] = int(args.hwnd, 0)
    if args.all:
        req["all"] = True
    r = rpc(sock, req)
    if r is None:
        return 1
    if args.json:
        print(json.dumps(r, ensure_ascii=False))
        return 0
    print(f"Bildschirm {r['screen'][0]}x{r['screen'][1]}, Vordergrund {r['foreground']:#x}. "
          "Koordinaten = Bildschirm, Klick-Mitte steht bei jedem Eintrag als @x,y")
    print("Fenster (vorne zuerst):")
    n = 0
    for w in r["windows"]:
        if not args.all and w["class"].lower() in HIDE_TOP:
            continue
        n += 1
        if n > 15 and not args.all:
            print("  ... (weitere mit --all)")
            break
        flags = ("*" if w["hwnd"] == r["foreground"] else " ")
        extra = []
        if w["hung"]:
            extra.append("HÄNGT")
        if w["minimized"]:
            extra.append("minimiert")
        if w["owner"]:
            extra.append(f"Owner {w['owner']:#x}")
        if not w["enabled"]:
            extra.append("gesperrt")
        l, t, rr, b = w["rect"]
        print(f"{flags}{w['hwnd']:#x} \"{one(w['text'], 70)}\" {w['exe']} pid={w['pid']} "
              f"{l},{t}-{rr},{b} {' '.join(extra)}".rstrip())
    tw = next((w for w in r["windows"] if w["hwnd"] == r["target"]), None)
    title = f" \"{one(tw['text'], 50)}\"" if tw else ""
    print(f"Controls von {r['target']:#x}{title}:")
    cnt = 0
    for c in r["controls"]:
        interactive = c["class"].lower() in INTERACTIVE
        if not args.all and not c["text"] and not interactive:
            continue
        cnt += 1
        l, t, rr, b = c["rect"]
        cx, cy = center(c["rect"])
        flags = []
        if not c["enabled"]:
            flags.append("aus")
        if c.get("checked") is not None:
            flags.append("an" if c["checked"] == 1 else "teil" if c["checked"] == 2 else "leer")
        print(f"  {c['hwnd']:#x} {c['class']} \"{one(c['text'])}\" @{cx},{cy} {rr - l}x{b - t}"
              f"{' [' + ','.join(flags) + ']' if flags else ''}")
    if cnt == 0:
        print("  (keine Controls, vermutlich selbstgezeichnetes Fenster: shot benutzen)")
    return 0


def _grep(rows, text, key):
    if not text:
        return rows
    t = text.lower()
    return [r for r in rows if t in key(r).lower()]


def cmd_updates(sock, args):
    r = rpc(sock, {"op": "updates"})
    if r is None:
        return 1
    ups = _grep(r["updates"], args.grep,
                lambda u: " ".join([u["kb"], u["title"], u["product"], u["category"], u["date"]]))
    if args.json:
        print(json.dumps({"state": r["state"], "updates": ups}, ensure_ascii=False, indent=1))
        return 0
    st = r["state"]
    sp = st["csd"] or "kein Service Pack"
    print(f"{st['product']} {st['version']}.{st['build']}, {sp}")
    if st["posready_key"]:
        print(f"POSReady-Hack: ja (HKLM\\SYSTEM\\WPA\\PosReady vorhanden, Werte {st['posready']})")
    else:
        print("POSReady-Hack: nein (HKLM\\SYSTEM\\WPA\\PosReady fehlt)")
    for u in ups:
        print(f"{u['kb'] or '-':<9} {u['date'] or '?':<10}  {u['category']:<15} "
              f"{one(u['product'], 28):<28}  {one(u['title'], 70)}")
    suffix = f" (Filter: {args.grep})" if args.grep else ""
    print(f"Summe: {len(ups)} Updates{suffix}")
    return 0


def cmd_programs(sock, args):
    r = rpc(sock, {"op": "programs"})
    if r is None:
        return 1
    rows = r["programs"]
    hidden = sum(1 for p in rows if p["kind"])
    if not args.all:
        rows = [p for p in rows if not p["kind"]]
    rows = _grep(rows, args.grep, lambda p: " ".join([p["name"], p["publisher"], p["version"]]))
    if args.json:
        print(json.dumps(rows, ensure_ascii=False, indent=1))
        return 0
    for p in rows:
        tag = f" [{p['kind']}]" if p["kind"] else ""
        print(f"{one(p['name'], 60):<60} {one(p['version'], 18):<18} {p['date'] or '':<10} "
              f"{one(p['publisher'], 30)}{tag}")
    extra = "" if args.all else f", {hidden} Updates/Systemkomponenten ausgeblendet (--all)"
    print(f"Summe: {len(rows)} Programme{extra}")
    return 0


def _mb(n):
    return f"{n / 1024:.1f} GB" if n >= 1024 else f"{n} MB"


TEMP_SOURCES = ["acpi", "smart", "nvidia", "hwinfo", "speedfan"]


def cmd_fps(sock, args):
    """FPS des laufenden Spiels (gemessen von der FPS-Anzeige in xpserver), live bis Strg+C. Speichert nichts."""
    try:
        while True:
            r = rpc(sock, {"op": "fps"})
            if r is None:
                return 1
            if args.json:
                print(json.dumps(r, ensure_ascii=False))
            elif not r["enabled"]:
                print("FPS-Anzeige ist aus (xpserver: Tray-Menü oder Reiter FPS)")
            elif r.get("game") is None:
                print("kein Spiel misst gerade" + ("" if r["hooked"] else " (Hook nicht gesetzt, siehe Log)"))
            else:
                print(f"{r['fps']:4d} FPS  {r['game']}  {r['api']}  {r['frames']} Bilder", flush=True)
            if args.once:
                return 0
            time.sleep(1)
    except KeyboardInterrupt:
        return 0


def cmd_temps(sock, args):
    """Temperaturen aller Quellen, die der Rechner hergibt. Quellen ohne Sensor erscheinen als Hinweis."""
    req = {"op": "temps"}
    if args.source:
        req["sources"] = [s.strip() for x in args.source for s in x.split(",") if s.strip()]
    r = rpc(sock, req)
    if r is None:
        return 1
    if args.json:
        print(json.dumps(r, ensure_ascii=False, indent=1))
        return 0
    sens = r["sensors"]
    if sens:
        wn = max(len(s["name"]) for s in sens)
        ws = max(len(s["source"]) for s in sens)
        for s in sens:
            c, warn, crit = s["celsius"], s.get("warn"), s.get("crit")
            lim = []
            if warn is not None:
                lim.append(f"drosselt ab {warn:g}")
            if crit is not None:
                lim.append(f"kritisch {crit:g}")
            mark = "  KRITISCH" if crit is not None and c >= crit else "  warm" if warn is not None and c >= warn else ""
            extra = f"  ({', '.join(lim)})" if lim else ""
            print(f"{s['source']:<{ws}}  {s['name']:<{wn}}  {c:5.1f} °C{mark}{extra}")
    else:
        print("keine Temperatur gefunden")
    for st in r["sources"]:
        msg = st.get("note") or st.get("error")
        if msg:
            print(f"  {st['name']}: {msg}")
    return 0


def cmd_uxtheme(sock, args):
    """uxtheme.dll (XP SP3, 6.0.2900.5512): Signaturprüfung für Visual Styles abschalten (patch), zurücknehmen (restore)
    oder nur den Zustand zeigen (status). patch/restore tauschen system32 erst beim nächsten Start, ein Neustart wird nie ausgelöst."""
    send_json(sock, {"op": "uxtheme", "action": args.action})
    r = recv_json(sock)   # kein rpc(): bei Fehlern kommen trotzdem Zustand und Protokoll mit
    if args.json:
        print(json.dumps(r, ensure_ascii=False, indent=1))
        return 0 if r.get("ok", True) else 1
    for cp in r.get("copies", []):
        if cp["exists"]:
            print(f"{cp['name']:<17} {cp['state']:<9} {cp['md5']}  {cp.get('version') or ''}")
        else:
            print(f"{cp['name']:<17} fehlt      {cp['path']}")
    pend = r.get("pending", {})
    if pend.get("system32"):
        print("Austausch von system32\\uxtheme.dll steht an (beim nächsten Start)" + ("" if pend.get("ours") else ", FREMDER Eintrag"))
    else:
        print("kein Austausch vorgemerkt")
    b = r.get("backup", {})
    print(f"Sicherung: {b.get('path')} " + (("(md5 ok)" if b.get("ok") else "(md5 FALSCH)") if b.get("exists") else "(fehlt)"))
    for line in r.get("log", []):
        print("  " + line)
    if r.get("message"):
        print(r["message"])
    if not r.get("ok", True):
        print("Fehler: " + str(r.get("error")), file=sys.stderr)
        return 1
    return 0


def cmd_visualstyle(sock, args):
    """Visual Style (.msstyles) in der laufenden Sitzung anwenden (uxtheme SetSystemVisualStyle, Ordinal 65), ohne Abmelden und
    ohne Neustart. status liest nur. apply PFAD (Pfad auf dem XP-Rechner), restore-previous (Sicherung vor dem letzten Anwenden),
    classic (Visual Styles aus, Notausgang). Bei einem Fehler bleibt der alte Zustand und das HRESULT wird gemeldet."""
    req = {"op": "visualstyle", "action": args.action}
    if args.action == "apply":
        if not args.path:
            print("apply braucht den Pfad der .msstyles auf dem XP-Rechner", file=sys.stderr)
            return 2
        req["path"] = args.path
        req["color"] = args.color
        req["size"] = args.size
    elif args.path:
        print(f"{args.action} nimmt keinen Pfad", file=sys.stderr)
        return 2
    send_json(sock, req)
    r = recv_json(sock)   # kein rpc(): bei Fehlern kommen trotzdem Zustand und Details mit
    if args.json:
        print(json.dumps(r, ensure_ascii=False, indent=1))
        return 0 if r.get("ok", True) else 1
    act = r.get("active", {})
    print(f"aktiv:    {'ja' if act.get('theme_active') else 'nein (klassisch)'}   IsThemeActive: {r.get('is_theme_active')}")
    print(f"Style:    {act.get('dll_name')}  ({act.get('color_name')} / {act.get('size_name')})")
    f = r.get("file")
    if f:
        print("Datei:    " + (f"{f['size']} Bytes, md5 {f['md5']}" if f.get("exists") else f"FEHLT ({f['path']})"))
    ux = r.get("uxtheme", {})
    print(f"uxtheme:  {ux.get('state')}  {ux.get('version')}  md5 {ux.get('md5')}")
    prev = r.get("previous", {})
    if prev.get("exists") and prev.get("state"):
        ps = prev["state"]
        print(f"vorher:   {'aktiv' if ps.get('theme_active') else 'klassisch'}  {ps.get('dll_name')}  ({ps.get('color_name')} / {ps.get('size_name')})")
    else:
        print("vorher:   keine Sicherung")
    d = r.get("details")
    if d:
        print(f"HRESULT:  {d.get('hresult')}")
    if r.get("message"):
        print(r["message"])
    if not r.get("ok", True):
        print("Fehler: " + str(r.get("error")), file=sys.stderr)
        return 1
    return 0


def _savegames():
    """client/savegames erst bei Bedarf laden: eine einzeln kopierte xpctl.py läuft auch ohne."""
    sys.path.insert(0, str(Path(__file__).resolve().parent))
    try:
        import savegames
    except ImportError:
        raise Abort(EXIT_USAGE, "saves braucht den Ordner savegames/ neben xpctl.py (aus dem Repo, client/savegames)")
    globals()["savegames"] = savegames
    return savegames


class XpRemote:
    """Dateizugriff für client/savegames über xpserver (eine Verbindung, mehrere Ops).
    Erfüllt die Schnittstelle savegames.Remote."""

    def __init__(self, sock):
        self.sock = sock

    def _call(self, req):
        send_json(self.sock, req)
        return recv_json(self.sock)

    def read(self, path):
        send_json(self.sock, {"op": "get", "path": path})
        r = recv_json(self.sock)
        if not r.get("ready"):
            raise savegames.SaveError(f"{path}: {r.get('error')}")
        buf = bytearray()
        while len(buf) < r["size"]:
            buf += recv_frame(self.sock)
        end = recv_json(self.sock)
        if not end.get("ok") or end["sha256"] != hashlib.sha256(buf).hexdigest():
            raise savegames.SaveError(f"{path}: Prüfsumme der Übertragung stimmt nicht")
        return bytes(buf)

    def write(self, path, data, mkdir=False):
        send_json(self.sock, {"op": "put", "path": path, "size": len(data),
                              "name": path.rsplit("\\", 1)[-1], "mkdir": mkdir})
        r = recv_json(self.sock)
        if not r.get("ready"):
            raise savegames.SaveError(f"{path}: {r.get('error')}")
        for i in range(0, len(data), CHUNK):
            send_frame(self.sock, data[i:i + CHUNK])
        r = recv_json(self.sock)
        if not r.get("ok") or r.get("sha256") != hashlib.sha256(data).hexdigest():
            raise savegames.SaveError(f"{path}: {r.get('error') or 'Prüfsumme der Übertragung falsch'}")

    def files(self, folder):
        r = self._call({"op": "ls", "path": folder, "files_only": True})
        if not r.get("ok"):
            return []
        return [savegames.Entry(e["path"].rsplit("\\", 1)[-1], e.get("size", 0), e.get("mtime", ""))
                for e in r["entries"] if not e.get("dir") and not e.get("error")]

    def md5(self, path):
        r = self._call({"op": "hash", "paths": [path], "algo": "md5"})
        h = (r.get("hashes") or {}).get(path, "") if r.get("ok") else ""
        return h if re.fullmatch(r"[0-9a-f]{32}", h or "") else None

    def running(self, exe_name):
        r = self._call({"op": "ps", "filter": exe_name})
        if not r.get("ok"):
            raise savegames.SaveError(f"Prozessliste nicht lesbar ({r.get('error')}), schreibe vorsichtshalber nicht")
        return any(p["name"].lower() == exe_name.lower() for p in r.get("procs", []))

    def reg(self, key, name):
        r = self._call({"op": "reg", "key": key, "values": True, "recurse": 0})
        if not r.get("ok"):
            return None
        for v in r["tree"].get("values", []):
            if v.get("name", "").lower() == name.lower():
                return str(v.get("data"))
        return None


SAVES_BACKUP = r"C:\xpctl\backup\saves"     # Sicherung vor set/repair, auf dem XP-Rechner


def _saves_call(sock, req):
    """Op an xpserver; unbekannte Op heißt: Server zu alt."""
    send_json(sock, req)
    r = recv_json(sock)
    if not r.get("ok") and str(r.get("error", "")).startswith("unbekannte op"):
        print(f"{req['op']} braucht xpserver v21 oder neuer (xpctl.py update)", file=sys.stderr)
        return None
    return r


def _bytes(n):
    return f"{n} B" if n < 1024 else f"{n / 1024:.1f} KB" if n < 1024 * 1024 else f"{n / 1024 / 1024:.1f} MB"


def _saves_backup(sock, ids, args):
    """Sicherung läuft auf dem XP-Rechner (Op savebackup, Server v21): ein Zip pro Spiel im Zielordner."""
    req = {"op": "savebackup", "games": ids, "list": bool(args.list), "dialog": not args.no_dialog}
    if args.to:
        req["dest"] = args.to
    r = _saves_call(sock, req)
    if r is None:
        return 1
    if args.json:
        print(json.dumps(r, ensure_ascii=False, indent=1))
        return 0 if r.get("ok") and not any(g.get("status") == "fehler" for g in r.get("games", [])) else 1
    if not r.get("ok"):
        print(f"Fehler: {r.get('error')}", file=sys.stderr)
        return 1
    print(f"Ziel: {r['dest']}" + ("  (nur anzeigen)" if args.list else ""))
    rc = 0
    for g in r["games"]:
        st, gid = g["status"], g["game"]
        if args.list:
            where = g.get("save_dir") or "-"
            print(f"  {gid:<6} {g['title']}: {st}" + (f", {g.get('files', 0)} Dateien, {_bytes(g.get('size', 0))} in {where}"
                                                       if st == "installiert" else ""))
            continue
        if st == "neu":
            print(f"  {gid:<6} neu: {g['zip']}  ({g['files']} Dateien, {_bytes(g['size'])} -> {_bytes(g['zip_size'])})")
        elif st == "unverändert":
            print(f"  {gid:<6} unverändert seit {g['zip']}")
        elif st == "leer":
            print(f"  {gid:<6} " + (f"keine Dateien in {g['save_dir']}" if g.get("save_dir")
                                     else "noch kein Spielstand-Ordner") + ", kein Zip")
        elif st == "fehler":
            print(f"  {gid:<6} Fehler: {g.get('error')}", file=sys.stderr)
            rc = 1
        else:
            print(f"  {gid:<6} {st}")
            if ids and st == "nicht installiert":
                rc = 1
        if g.get("running"):
            print(f"         Achtung: {', '.join(g['running'])} lief beim Sichern, eine Datei kann halb geschrieben sein")
        if g.get("pruned"):
            print(f"         {len(g['pruned'])} alte Zips gelöscht (höchstens 50 pro Spiel): {', '.join(g['pruned'])}")
        if st == "neu" and g.get("error"):
            print(f"         Achtung: {g['error']}", file=sys.stderr)
    return rc


def _saves_target(sock, folder, as_json):
    req = {"op": "savetarget"}
    if folder is not None:
        req["set"] = folder
    r = _saves_call(sock, req)
    if r is None:
        return 1
    if not r.get("ok"):
        print(f"Fehler: {r.get('error')}", file=sys.stderr)
        return 1
    if as_json:
        print(json.dumps(r, ensure_ascii=False, indent=1))
        return 0
    if not r.get("dest"):
        print("kein Zielordner eingestellt (xpctl.py saves target ORDNER oder im xpserver-Fenster, Reiter Sicherung)")
        return 0
    print(f"Zielordner: {r['dest']}" + ("" if r.get("exists") else "  (gibt es gerade nicht, Sicherung bricht ab)"))
    return 0


def _saves_restore(sock, gid, when, args):
    """Stand zurückholen (Op saverestore, Server v22): ohne ZEITPUNKT nur die Liste der Sicherungen."""
    if not gid:
        print("Spiel fehlt: xpctl.py saves restore SPIEL [ZEITPUNKT]", file=sys.stderr)
        return 2
    req = {"op": "saverestore", "game": gid}
    if when:
        req["zip"] = when
        req["dry_run"] = bool(args.dry_run)
    if args.to:
        req["dest"] = args.to
    send_json(sock, req)
    r = recv_json(sock)
    if not r.get("ok") and str(r.get("error", "")).startswith("unbekannte op"):
        print("saves restore braucht xpserver v22 oder neuer (xpctl.py update)", file=sys.stderr)
        return 1
    if args.json:
        print(json.dumps(r, ensure_ascii=False, indent=1))
        return 0 if r.get("ok") else 1
    if not r.get("ok"):
        print(f"Fehler: {r.get('error')}", file=sys.stderr)
        return 1
    if not when:
        stands = r.get("stands", [])
        print(f"{r['title']}: {len(stands)} Sicherung{'' if len(stands) == 1 else 'en'} in {r['dest']}\\{r['game']}  (Ordner: {r.get('save_dir') or '-'})")
        for s in stands:
            files = "unlesbar" if s["files"] < 0 else f"{s['files']} Dateien"
            print(f"  {s['when']}  {s['name']}  ({files}, {_bytes(s['size'])})")
        if stands:
            print(f"\nZurückholen: xpctl.py saves restore {r['game']} {stands[0]['when'].replace(' ', '_').replace(':', '-')}"
                  " [--dry-run]")
        return 0
    head = "Probelauf, würde zurückholen:" if r.get("dry_run") else "zurückgeholt:"
    print(f"{r['title']} {head} {r['zip']} -> {r['save_dir']}")
    if r.get("zip_save_dir"):
        print(f"  Hinweis: gesichert wurde aus {r['zip_save_dir']}")
    b = r.get("backup")
    if b:
        print(f"  vorher gesichert: {b.get('zip') or '-'} ({b['status']})")
    verb = ("schreiben", "löschen") if r.get("dry_run") else ("geschrieben", "gelöscht")
    for n in r["written"]:
        print(f"  {verb[0]:<11} {n}")
    for n in r["removed"]:
        print(f"  {verb[1]:<11} {n}  (nicht im Zip)")
    print(f"  {r['same']} Datei{'' if r['same'] == 1 else 'en'} schon gleich" + ("" if r.get("dry_run") else ", Ordner Byte für Byte gleich dem Zip"))
    return 0


def _saves_overview(rem, as_json):
    rows = []
    for fam in savegames.games():
        g = savegames.resolve(rem, fam)
        row = {"id": fam.id, "title": fam.title, "installed": g is not None}
        if g is not None:
            row.update(install_dir=g.install_dir, version=g.version_text, writable=g.writable,
                       profiles=g.profiles())
        rows.append(row)
    if as_json:
        print(json.dumps(rows, ensure_ascii=False, indent=1))
        return 0
    for r in rows:
        if not r["installed"]:
            print(f"{r['id']:<8} {r['title']}: nicht installiert")
            continue
        print(f"{r['id']:<8} {r['title']}  [{r['version']}]")
        print(f"         {len(r['profiles'])} Profile: {', '.join(r['profiles']) or '-'}")
    print("\nDetails: xpctl.py saves SPIEL [PROFIL]   Formate: xpctl.py saves formats")
    return 0


def _saves_formats():
    for fam in savegames.games():
        print(f"{fam.id:<8} {fam.title}  (Klasse {fam.__name__}, ohne bekannte Exe nur lesen)")
        for v in savegames.versions(fam):
            print(f"         {v.__name__}: {v.version}, md5 {', '.join(sorted(v.exe_md5))}")
    return 0


def _field_json(f, x):
    return {"file": f.name, "key": f"{f.kind}.{x.key}", "label": x.label, "value": x.value,
            "shown": x.shown(), "writable": x.writable, "verified": x.verified, "note": x.note}


def _print_profile(g, p):
    print(f"{g.title}, Profil {p.name}  [{g.version_text}]")
    for f in p.files:
        if f.sensitive:
            print(f"\n  {f.name}: {f.label}")
            continue
        print(f"\n  {f.name} ({f.label}, {len(f.original)} Byte)")
        for x in f.fields():
            flags = ("schreibbar" if x.writable else "") + (", im Spiel geprüft" if x.verified and x.writable else "")
            note = f"  [{x.note}]" if x.note else ""
            print(f"    {f.kind + '.' + x.key:<22} {x.label:<28} {x.shown()}{note}" + (f"  ({flags})" if flags else ""))
    probs = p.problems()
    if probs:
        print("\n  Probleme:")
        for f, msg in probs:
            print(f"    {f.name}: {msg}")
        print("  Reparieren: xpctl.py saves " + g.id + " repair " + p.name)


def cmd_saves(sock, args):
    _savegames()
    savegames.Remote.register(XpRemote)
    rem = XpRemote(sock)
    try:
        if not args.game:
            return _saves_overview(rem, args.json)
        if args.game == "backup":                       # saves backup [SPIEL ...]
            ids = [x for x in (args.action, args.profile, *args.assign) if x]
            return _saves_backup(sock, ids, args)
        if args.game == "restore":                      # saves restore SPIEL [ZEITPUNKT]
            return _saves_restore(sock, args.action, args.profile, args)
        if args.game == "target":                       # saves target [ORDNER]
            return _saves_target(sock, args.action, args.json)
        if args.game == "formats":
            return _saves_formats()
        fam = savegames.find_game(args.game)
        g = savegames.resolve(rem, fam)
        if g is None:
            print(f"{fam.title} ist auf diesem Rechner nicht installiert (oder die Registry kennt es nicht)")
            return 1
        action, prof = args.action, args.profile
        if action and action not in ("show", "set", "repair", "backup"):
            action, prof = "show", action              # saves nfsu Michael
        if not action:
            names = g.profiles()
            if args.json:
                print(json.dumps({"game": fam.id, "version": g.version_text, "writable": g.writable,
                                  "save_dir": g.save_dir(), "profiles": names}, ensure_ascii=False, indent=1))
                return 0
            print(f"{g.title}  [{g.version_text}]\n  Ordner: {g.save_dir()}")
            for n in names:
                p = g.load(n)
                probs = p.problems()
                state = "ok" if not probs else f"{len(probs)} Problem(e)"
                print(f"  {n:<16} {', '.join(f.name for f in p.files)}  [{state}]")
            for note in g.notes:
                print(f"\n  Hinweis: {note}")
            return 0
        if action == "backup":
            if prof:
                print(f"backup sichert immer den ganzen Spielstand-Ordner, ohne Profil: xpctl.py saves {fam.id} backup",
                      file=sys.stderr)
                return 2
            return _saves_backup(sock, [fam.id], args)
        if not prof:
            print(f"Profil fehlt. Vorhanden: {', '.join(g.profiles())}", file=sys.stderr)
            return 2
        p = g.load(prof)
        if action == "show":
            if args.json:
                print(json.dumps({"game": fam.id, "version": g.version_text, "profile": p.name,
                                  "fields": [_field_json(f, x) for f, x in p.fields()],
                                  "files": [{"name": f.name, "kind": f.kind, "size": len(f.original),
                                             "sensitive": f.sensitive} for f in p.files],
                                  "problems": [f"{f.name}: {m}" for f, m in p.problems()]},
                                 ensure_ascii=False, indent=1))
            else:
                _print_profile(g, p)
            return 0
        if action == "set":
            if not args.assign:
                print("set braucht FELD=WERT", file=sys.stderr)
                return 2
            for a in args.assign:
                if "=" not in a:
                    print(f"{a}: FELD=WERT erwartet", file=sys.stderr)
                    return 2
                k, v = a.split("=", 1)
                before = p.find(k)[1].shown()
                p.set(k.strip(), v.strip())
                print(f"  {k}: {before} -> {p.find(k)[1].shown()}")
        else:  # repair
            fixed = [f.name for f in p.files if not f.sensitive and f.repair()]
            if not fixed:
                print("nichts zu reparieren")
                return 0
            print("  repariert: " + ", ".join(fixed) + " (dass das Spiel reparierte Binärdateien annimmt, ist nicht geprüft)")
        if args.dry_run:
            print("--dry-run: nichts geschrieben (" + ", ".join(f.name for f in p.dirty()) + ")")
            return 0
        bdir, written = g.store(p, SAVES_BACKUP, ignore_running=args.force)
        if not written:
            print("keine Änderung")
            return 0
        print(f"geschrieben und zurückgelesen: {', '.join(w.rsplit(chr(92), 1)[-1] for w in written)}")
        print(f"Sicherung der alten Dateien: {bdir}")
        return 0
    except savegames.SaveError as e:
        print(f"Fehler: {e}", file=sys.stderr)
        return 1


def cmd_sysinfo(sock, args):
    r = rpc(sock, {"op": "sysinfo"})
    if r is None:
        return 1
    if args.json:
        print(json.dumps(r, ensure_ascii=False, indent=1))
        return 0
    w, c = r["windows"], r["cpu"]
    print(f"Rechner:    {r['host']}")
    print(f"Windows:    {w['product']} {w['version']}.{w['build']} {w['sp']}".rstrip()
          + (", POSReady-Hack" if w["posready"] else ""))
    if w["installed"] or w["owner"]:
        print(f"Installiert: {w['installed']}  Besitzer: {w['owner']}")
    lg = r.get("language", {})
    if "error" not in lg:
        print(f"Sprache:    System {lg['system']} ({lg['system_lcid']}), Oberfläche {lg['ui']} ({lg['ui_lcid']})")
    mhz = f", {c['mhz']} MHz" if c["mhz"] else ""
    print(f"CPU:        {c['name']}{mhz}, {c['cores']} logische(r) Kern(e)")
    if "ram" in r:
        m = r["ram"]
        print(f"RAM:        {_mb(m['total_mb'])} gesamt, {_mb(m['free_mb'])} frei ({m['load_pct']} % belegt)")
    for d in r["drives"]:
        size = f"{_mb(d['free_mb'])} frei von {_mb(d['total_mb'])}" if "total_mb" in d else "kein Medium/nicht lesbar"
        print(f"Laufwerk:   {d['drive']:<4} {d['type']:<8} {size}")
    print(f"IE:         {r['ie'] or '?'}")
    dx = r["directx"]
    print(f"DirectX:    {dx['name'] or '?'} (Registry {dx['raw'] or '?'})")
    if r["dotnet"]:
        for n in r["dotnet"]:
            sp = f" SP{n['sp']}" if n.get("sp") else ""
            print(f".NET:       {n['name']} {n['version']}{sp}")
    else:
        print(".NET:       keins")
    return 0


def _reg_line(v):
    d = v["data"]
    if isinstance(d, list):
        d = " | ".join(str(x) for x in d)
    return f"{v['name'] or '(Standard)'} [{v['type']}] = {d}"


def _reg_print(n, indent, top):
    pad = "  " * indent
    name = n["path"].rsplit("\\", 1)[-1] if not top else n["path"]
    print(f"{pad}[{name or '(Wurzel)'}]")
    if "error" in n:
        print(f"{pad}  Fehler: {n['error']}")
        return
    for v in n["values"]:
        print(f"{pad}  {_reg_line(v)}")
    if not n["values"] and n.get("nvalues"):
        print(f"{pad}  ({n['nvalues']} Werte, mit --values anzeigen)")
    if "children" in n:
        for c in n["children"]:
            _reg_print(c, indent + 1, False)
        if n.get("truncated"):
            print(f"{pad}  ... abgeschnitten (zu viele Schlüssel)")
    elif n["subkeys"]:
        print(f"{pad}  Unterschlüssel: {', '.join(n['subkeys'])}")


def cmd_reg(sock, args):
    r = rpc(sock, {"op": "reg", "key": args.key, "values": args.values, "recurse": args.recurse})
    if r is None:
        return 1
    if args.json:
        print(json.dumps(r["tree"], ensure_ascii=False, indent=1))
        return 0
    _reg_print(r["tree"], 0, True)
    return 0


def cmd_settings(sock, args):
    req = {"op": "settings"}
    if args.only:
        req["only"] = [x.strip() for x in args.only.split(",")]
    r = rpc(sock, req)
    if r is None:
        return 1
    if args.json:
        print(json.dumps(r, ensure_ascii=False, indent=1))
        return 0
    print(f"Rechner {r['host']}, Server läuft als Benutzer {r['user']} (HKCU = dieser Benutzer)")
    for sec in r["sections"]:
        print(f"\n== {sec['title']} ({sec['id']}) ==")
        for it in sec["items"]:
            v = it["v"]
            v = "(nicht gesetzt)" if v is None else " | ".join(str(x) for x in v) if isinstance(v, list) else v
            note = f"  [{it['note']}]" if it.get("note") else ""
            path = f"   <- {it['reg']}" if args.paths and it.get("reg") else ""
            print(f"  {one(it['k'], 70)}: {one(v, 300)}{note}{path}")
    return 0


def cmd_productkey(sock, args):
    r = rpc(sock, {"op": "productkey"})
    if r is None:
        return 1
    out = Path(args.out)
    out.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
    fd = os.open(out, os.O_WRONLY | os.O_CREAT | os.O_TRUNC, 0o600)
    with os.fdopen(fd, "w") as f:
        f.write(r["key"] + "\n")
    os.chmod(out, 0o600)
    note_file(out)
    parts = r["key"].split("-")
    ok = r["format_ok"] and len(parts) == 5 and all(len(x) == 5 for x in parts)
    print(f"Key gespeichert in {out}, Format {'ok (5x5)' if ok else 'NICHT ok'}")
    return 0 if ok else 1


def write_png(path: Path, w: int, h: int, stride: int, bgr: bytes) -> None:
    rows = []
    for y in range(h):
        row = bgr[y * stride:y * stride + w * 3]
        rgb = bytearray(len(row))
        rgb[0::3] = row[2::3]
        rgb[1::3] = row[1::3]
        rgb[2::3] = row[0::3]
        rows.append(b"\x00" + bytes(rgb))

    def chunk(t: bytes, d: bytes) -> bytes:
        return struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d) & 0xFFFFFFFF)
    png = (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0))
           + chunk(b"IDAT", zlib.compress(b"".join(rows), 9)) + chunk(b"IEND", b""))
    path.write_bytes(png)


def _recv_shot(sock, req):
    """One picture as it was sent: (server's answer, error text or None, data)."""
    send_json(sock, req)
    r = recv_json(sock)
    if not r.get("ready"):
        return r, r.get("error") or "?", None
    payload = bytearray()
    while len(payload) < r["size"]:
        payload += recv_frame(sock)
    fin = recv_json(sock)
    if not fin.get("ok") or fin["sha256"] != hashlib.sha256(payload).hexdigest():
        return r, "Prüfsumme stimmt nicht!", None
    return r, None, payload


def _shot(sock, req, target):
    """One picture into the file target(is it a jpeg): (server's answer plus "file", error text or None)."""
    r, error, payload = _recv_shot(sock, req)
    if error:
        return r, error
    if req.get("source") == "hook" and r.get("source") != "hook":   # a server before this option ignores it and sends the black screen
        return r, "der Server kennt --game noch nicht (xpctl.py update)"
    jpeg = r.get("format") == "jpeg"
    out = r["file"] = target(jpeg)
    out.parent.mkdir(parents=True, exist_ok=True)
    if jpeg:
        out.write_bytes(payload)
    else:
        write_png(out, r["width"], r["height"], r["stride"], zlib.decompress(bytes(payload)))
    note_file(out)
    return r, None


def cmd_shot(sock, args):
    scale = args.scale if args.scale is not None else 1.0 if args.game else 0.5
    req = {"op": "shot", "scale": 1.0 if args.full else scale}
    if args.game or args.gdi:
        req["source"] = "hook" if args.game else "gdi"
    if args.jpeg is not None:
        req["jpeg"] = args.jpeg
    if args.hwnd:
        req["hwnd"] = int(args.hwnd, 0)
    if args.region:
        req["region"] = [int(v) for v in args.region.split(",")]

    def target(jpeg):
        if args.out:
            return Path(args.out)
        shots = (MACHINE and MACHINE["shots"]) or Path(os.environ.get("XPCTL_SHOTS") or Path.home() / "xpctl-shots")
        return shots / f"xp-{time.strftime('%Y%m%d-%H%M%S')}.{'jpg' if jpeg else 'png'}"

    r, error = _shot(sock, req, target)
    if error:
        print("Fehler:", error, file=sys.stderr)
        return 1
    out, source = r["file"], r.get("source", "gdi")
    l, t, rr, b = r["rect"]
    s = r["scale"]
    print(f"{out}  ({r['width']}x{r['height']}, Bereich {l},{t}-{rr},{b}, Faktor {s:g}; "
          f"Bildpunkt (x,y) = Bildschirm ({l}+x/{s:g}, {t}+y/{s:g}))  source: {source}")
    if r.get("note"):
        print("Kein Bild aus dem Spiel: " + r["note"], file=sys.stderr)
    return 0


WAIT_CONDITIONS = ("window", "no_window", "process", "exit", "file", "log", "fps_above")


def _wait_line(condition, s):
    """What wait saw, as one line. window: the handle comes first, ready for press, focus or shot."""
    if condition == "window":
        return f"{s['hwnd']:#x} \"{one(s['text'], 70)}\" {s['exe']} pid={s['pid']}"
    if condition == "no_window":
        return "Fenster ist weg"
    if condition == "process":
        return f"{s['name']} läuft, pid={s['pid']}"
    if condition == "exit":
        if not s["was_running"]:
            return f"{s['name'] or s['pid']} lief schon zu Beginn nicht"
        return f"{s['name']}{'' if s['pid'] is None else ' ' + str(s['pid'])} beendet, exit={'unbekannt' if s['exit'] is None else s['exit']}"
    if condition == "file":
        return f"{s['path']}  {s['size']} Bytes"
    if condition == "log":
        return f"{s['line_no']}: {s['line']}" if s["line_no"] else s["line"]
    return f"{s['fps']} FPS  {s['game']}  {s['api']}"


def cmd_wait(sock, args):
    """Blocks until one of the conditions holds. The server looks four times a second and answers once."""
    req = {"op": "wait", "timeout": args.timeout}
    for k in WAIT_CONDITIONS + ("grep", "stable"):
        if getattr(args, k) is not None:
            req[k] = getattr(args, k)
    r = rpc(sock, req)
    if r is None:
        return 1
    if args.json:
        print(json.dumps(r, ensure_ascii=False))
    elif r["met"]:
        print(f"{_wait_line(r['condition'], r['seen'])}  ({r['waited']:g} s)")
    else:
        for k, last in r["last"].items():
            print(f"[Timeout nach {args.timeout:g}s] --{k.replace('_', '-')}: {last}", file=sys.stderr)
    return 0 if r["met"] else 124


def cmd_trial(sock, args):
    """trial and compare live in files of their own beside this one."""
    import importlib
    sys.path.insert(0, str(Path(__file__).resolve().parent))
    try:
        module = importlib.import_module(args.cmd)
    except ImportError:
        raise Abort(EXIT_USAGE, f"{args.cmd} braucht trial.py und compare.py neben xpctl.py (aus dem Repo, client/)")
    return module.run(sys.modules[__name__], sock, args)


def cmd_click(sock, args):
    req = {"op": "click", "x": args.x, "y": args.y,
           "button": "right" if args.right else "left", "double": args.double,
           "move_only": args.move}
    return 0 if rpc(sock, req) else 1


def cmd_settext(sock, args):
    return 0 if rpc(sock, {"op": "settext", "hwnd": int(args.hwnd, 0), "text": args.text}) else 1


def cmd_type(sock, args):
    return 0 if rpc(sock, {"op": "type", "text": args.text}) else 1


def cmd_key(sock, args):
    return 0 if rpc(sock, {"op": "key", "keys": args.keys}) else 1


def cmd_focus(sock, args):
    r = rpc(sock, {"op": "focus", "hwnd": int(args.hwnd, 0)})
    if r:
        print("im Vordergrund" if r["foreground"] else "nicht im Vordergrund (XP-Fokussperre), ggf. per click")
    return 0 if r else 1


def cmd_close(sock, args):
    return 0 if rpc(sock, {"op": "close", "hwnd": int(args.hwnd, 0)}) else 1


def tile_rects(n, cols, sw, sh, top=0, bottom=0, gap=0):
    """Gitter für n Fenster: Liste (x, y, w, h), Zeilen von oben, gleich große Zellen."""
    if n <= 0:
        return []
    cols = max(1, min(cols or math.ceil(math.sqrt(n)), n))
    rows = math.ceil(n / cols)
    w = (sw - gap * (cols + 1)) // cols
    h = (sh - top - bottom - gap * (rows + 1)) // rows
    return [(gap + (i % cols) * (w + gap), top + gap + (i // cols) * (h + gap), w, h) for i in range(n)]


def cmd_win(sock, args):
    if args.action == "move":
        r = rpc(sock, {"op": "winmove", "hwnd": int(args.hwnd, 0), "x": args.x, "y": args.y, "w": args.w, "h": args.h})
        if r:
            print("{:#x} -> {},{}-{},{}".format(int(args.hwnd, 0), *r["rect"]))
        return 0 if r else 1
    u = rpc(sock, {"op": "ui"})
    if u is None:
        return 1
    rx = re.compile(args.title, re.I)
    wins = [w for w in u["windows"] if rx.search(w["text"]) and (not args.exe or w["exe"].lower() == args.exe.lower())]
    if not wins:
        raise Abort(EXIT_FAILED, f"kein Fenster passt auf {args.title!r}", "not_found")
    wins.sort(key=lambda w: w["text"].lower())
    sw, sh = u["screen"]
    rc = 0
    for w, (x, y, ww, hh) in zip(wins, tile_rects(len(wins), args.cols, sw, sh, bottom=args.taskbar, gap=args.gap)):
        r = rpc(sock, {"op": "winmove", "hwnd": w["hwnd"], "x": x, "y": y, "w": ww, "h": hh})
        print(f"{w['hwnd']:#x} \"{one(w['text'], 50)}\" -> {x},{y} {ww}x{hh}" if r else f"{w['hwnd']:#x}: Fehler")
        rc |= 0 if r else 1
    return rc


BUTTON_CLASSES = ("button", "tnewbutton", "tbutton")

GROUPS_FILE = Path(os.environ["XPCTL_GROUPS"]) if os.environ.get("XPCTL_GROUPS") else None


def _lnk_print(links):
    for l in links:
        print(l["path"])
        print(f"  Ziel:    {l['target']}")
        if l["args"]:
            print(f"  Args:    {l['args']}")
        print(f"  Ordner:  {l['dir']}")
        print(f"  Icon:    {l['icon']}" + (f"  (angezeigt: {l['icon_used']})" if l["icon"].startswith(",") else ""))
        print(f"  Fenster: {ws_name(l['show'])}")


def ws_name(n):
    return {1: "normal", 3: "maximiert", 7: "minimiert"}.get(n, str(n))


def _group_after(sock, args):
    if getattr(args, "no_group", False) or GROUPS_FILE is None:
        return 0
    r = rpc(sock, {"op": "desk", "action": "group", "map": GROUPS_FILE.read_text(encoding="utf-8")})
    if r is None:
        return 1
    for m in r["messages"]:
        if "->" in m or m.startswith("ohne Gruppe"):
            print(f"  {m}")
    return 0


def cmd_lnk(sock, args):
    a = args.action
    if a == "show":
        req = {"op": "lnk", "action": "show", "names": args.names}
    elif a == "make":
        req = {"op": "lnk", "action": "make", "name": args.name, "target": args.target,
               "args": args.args, "dir": args.dir, "icon": args.icon, "folder": args.folder}
    elif a == "launcher":
        req = {"op": "lnk", "action": "launcher", "name": args.name, "image": args.image,
               "dir": args.dir, "exe": args.exe, "icon": args.icon, "folder": args.folder}
    elif a == "icon":
        req = {"op": "lnk", "action": "icon", "name": args.name, "icon": args.icon}
    else:
        req = {"op": "lnk", "action": "style", "name": args.name,
               "show": {"normal": 1, "max": 3, "min": 7}[args.show]}
    r = rpc(sock, req)
    if r is None:
        return 1
    _lnk_print(r["links"])
    if a in ("make", "launcher") and not args.folder:
        return _group_after(sock, args)
    return 0


def cmd_desk(sock, args):
    a = args.action
    req = {"op": "desk", "action": a}
    if a == "list":
        req["filter"] = args.filter
    elif a == "move":
        req.update(name=args.name, folder=args.folder)
    elif a == "foldericon":
        req.update(folder=args.folder, icon=args.icon)
    elif a == "group":
        mf = Path(args.map) if args.map else GROUPS_FILE
        if mf is None:
            raise Abort(EXIT_USAGE, "desk group: nicht konfiguriert, --map DATEI oder XPCTL_GROUPS setzen")
        req["map"] = mf.read_text(encoding="utf-8")
    r = rpc(sock, req)
    if r is None:
        return 1
    if a == "list":
        for l in r["links"]:
            bad = "" if l["icon_ok"] else "  [Icon-Datei fehlt]"
            print(f"{l['folder']} | {l['name']} | {l['icon']}{bad}")
        print(f"Summe: {len(r['links'])}")
    else:
        for m in r["messages"]:
            print(m)
    return 0


def cmd_deskpos(sock, args):
    a = args.action
    req = {"op": "deskpos", "action": a}
    if a == "move":
        req.update(name=args.name, x=args.x, y=args.y)
    elif a == "grid":
        req.update(name=args.name, col=args.col, row=args.row)
    elif a == "row":
        req.update(row=args.row, rest=args.rest, names=args.names)
        if not args.rest and not args.names:
            raise Abort(EXIT_USAGE, "row braucht Namen oder --rest")
    r = rpc(sock, req)
    if r is None:
        return 1
    if r.get("warning"):
        print("WARNUNG:", r["warning"])
    for i in r["icons"]:
        print(f"{one(i['name'], 40):<40} x={i['x']:>4} y={i['y']:>4}  Spalte {i['col']} Zeile {i['row']}")
    print(f"Raster {r['grid'][0]}x{r['grid'][1]}, Desktop {r['work'][0]}x{r['work'][1]}")
    return 0


def cmd_mount(sock, args):
    r = rpc(sock, {"op": "mount", "image": args.image, "drive": args.drive, "force": args.force})
    if r is None:
        return 1
    print(f"{r['drive']} vorher: {r['before'] or '(leer)'}, jetzt: {r['label'] or '(leer)'}")
    return 0


def cmd_unmount(sock, args):
    r = rpc(sock, {"op": "mount", "image": None, "drive": args.drive, "force": args.force})
    if r is None:
        return 1
    print(f"{r['drive']} ausgehängt (vorher: {r['before'] or '(leer)'})")
    return 0


def cmd_eject(sock, args):
    return 0 if rpc(sock, {"op": "eject", "force": args.force, "drive": args.drive}) else 1


def cmd_vol(sock, args):
    r = rpc(sock, {"op": "vol", "force": args.force, "drives": args.drives or None})
    if r is None:
        return 1
    for d, l in sorted(r["drives"].items()):
        print(f"{d} {l if l is not None else '(kein Medium)'}")
    return 0


def cmd_ripiso(sock, args):
    r = rpc(sock, {"op": "ripiso", "force": args.force, "drive": args.drive, "target": args.target})
    if r is None:
        return 1
    print(f"{r['target']}: Label {r['label']}, {r['sectors']} Sektoren, md5 {r['md5']}, {r['seconds']} s")
    if r["padded"]:
        print(f"Auslauf unlesbar, mit Nullen gefüllt: Sektor {r['padded'][0]} bis {r['padded'][1]} ({r['padded'][2]})")
    return 0


def cmd_pesec(sock, args):
    r = rpc(sock, {"op": "pesec", "paths": args.paths})
    if r is None:
        return 1
    for p, s in r["sections"].items():
        print(f"{p}: {s}")
    return 0


def cmd_driver(sock, args):
    if args.action == "list":
        r = rpc(sock, {"op": "driver", "action": "list", "filter": args.target})
        if r is None:
            return 1
        for d in r["devices"]:
            state = "läuft" if d["started"] else f"Problem {d['problem']}"
            print(f"{d['desc'] or '?'} | {state} | Dienst {d['service'] or '-'} | {d['ids'][0] if d['ids'] else '-'}")
        print(f"{len(r['devices'])} Geräte")
        return 0
    if not args.target:
        raise Abort(EXIT_USAGE, "driver install braucht den INF-Pfad auf dem XP")
    r = rpc(sock, {"op": "driver", "action": "install", "inf": args.target, "hwid": args.hwid})
    if r is None:
        return 1
    for d in r["devices"]:
        print(f"{d['hwid']}: {'ok' if d['ok'] else 'Fehler %#x' % d['error']}{' (Neustart nötig)' if d['reboot'] else ''}")
    if r.get("oeminf"):
        print(f"kein Gerät angeschlossen, INF im Treiberspeicher: {r['oeminf']['path']}")
    return 0


def _norm(s):
    import unicodedata
    s = unicodedata.normalize("NFKD", s).encode("ascii", "ignore").decode().lower()
    return re.sub(r"[^a-z0-9]", "", s.replace("&", "and"))


def gog_index(games):
    """GOG-Spiele: Version aus dem Setup-Dateinamen auf einem SSH-Host
    (<Ordner>/<slug>/setup_<slug>_<ver>_(<build>).exe)."""
    import shlex
    import subprocess
    host = os.environ.get("XPCTL_GOG_SSH")
    base = os.environ.get("XPCTL_GOG_DIR", "").rstrip("/")
    if not host or not base:
        raise Abort(EXIT_USAGE, "games --gog-ssh braucht XPCTL_GOG_SSH (SSH-Host) und XPCTL_GOG_DIR (Ordner mit <slug>/setup_*.exe)")
    out = subprocess.run(["ssh", host, "bash -c " + shlex.quote("ls -1 " + shlex.quote(base) + "/*/setup_*.exe")],
                         capture_output=True, text=True).stdout
    setups = {}
    for line in out.splitlines():
        m = re.match(re.escape(base) + r"/([^/]+)/setup_(.+?)_(\d[^_]*|v\d[^_]*)_\((?:[^)]*)\)\.exe$", line)
        if m:
            setups.setdefault(m.group(1), m.group(3))
    by_norm = {_norm(k.replace("_", "")): (k, v) for k, v in setups.items()}
    for g in games:
        info = next((v for k, v in (g.get("markers") or {}).items() if isinstance(v, dict) and v.get("gameId")), None)
        if not info:
            continue
        for cand in (info.get("name") or "", g["name"]):
            hit = by_norm.get(_norm(cand))
            if hit:
                g["gog_slug"], g["gog_setup"] = hit
                break
        g["gog_id"] = info.get("gameId")


def game_version(g):
    """Beste Versionsangabe aus den Rohdaten: GOG-Info, Uninstall, Exe-Strings, feste Exe-Version."""
    if g.get("gog_setup"):
        return f"GOG {g['gog_setup']}", "GOG-Setup"
    for rel, val in (g.get("markers") or {}).items():
        if rel.lower().endswith("gameinfo") and isinstance(val, str):
            lines = [l.strip() for l in val.splitlines() if l.strip()]
            if len(lines) > 1:
                return f"GOG {lines[1]}", "gameinfo"
    for u in g.get("uninstall") or []:
        v = u.get("version") or ""
        if v and not re.fullmatch(r"2\.[01]\.0\.\d+", v):   # 2.0.0.x/2.1.0.x = alte GOG-Installer-Version
            return v, "uninstall"
    ei = g.get("exe_info") or {}
    st = ei.get("strings") or {}
    for k in ("ProductVersion", "FileVersion"):
        if st.get(k):
            return st[k], f"exe {k}"
    if ei.get("file_version") and ei["file_version"] != "0.0.0.0":
        return ei["file_version"], "exe fest"
    return "", ""


def load_db(path):
    p = Path(path) if path else Path(__file__).resolve().with_name("game-versions.json")
    if not p.exists():
        if path:
            raise Abort(EXIT_USAGE, f"Datenbank nicht gefunden: {p}")
        return []
    data = json.loads(p.read_text(encoding="utf-8"))
    return data["games"] if isinstance(data, dict) else data


def db_lookup(db, g):
    """Eintrag zur Exe: erst md5, sonst Exe-Name + Größe. Teilen sich mehrere Spiele dieselbe Exe
    (z. B. DOSBox), entscheidet der Spielname; bleibt es mehrdeutig, gibt es keinen Treffer."""
    ei = g.get("exe_info") or {}
    if not ei or ei.get("missing"):
        return None
    exe = g["exe"].rsplit("\\", 1)[-1].lower()
    hits = [e for e in db if ei.get("md5") and e.get("md5") == ei["md5"]]
    if not hits:
        hits = [e for e in db if e.get("exe", "").lower() == exe and e.get("size") == ei.get("size")]
    if len(hits) > 1:
        want = _norm(g["name"])
        named = [e for e in hits if _norm(e.get("game", "")) == want]
        hits = named or [e for e in hits if want and (want in _norm(e.get("game", "")) or _norm(e.get("game", "")) in want)]
    return hits[0] if len(hits) == 1 else None


def db_text(e):
    cur = e.get("version", "")
    latest = e.get("latest", "")
    if e.get("status"):
        same = e["status"] != "patch"
        return f"bekannt: {cur}" + (f" ({e['status']})" if same else f", neuester: {latest}"), not same
    same = latest.lower().startswith("gleich") or _core_version(cur) == _core_version(latest)
    return f"bekannt: {cur}" + (" (aktuell)" if same else f", neuester: {latest}"), not same


def _core_version(v):
    return re.sub(r"\s*\(.*?\)", "", v or "").strip().lower()


def cmd_games(sock, args):
    r = rpc(sock, {"op": "games", "filter": args.filter})
    if r is None:
        return 1
    games = r["games"]
    if args.gog_ssh:
        gog_index(games)
    db = load_db(args.db)
    for g in games:
        g["version_guess"], g["version_source"] = game_version(g) if not g.get("skip") else ("", "")
        hit = db_lookup(db, g) if db and not g.get("skip") else None
        if hit:
            g["db"] = {k: hit.get(k) for k in ("game", "version", "latest", "confidence", "status")}
    if args.json:
        Path(args.json).write_text(json.dumps(games, ensure_ascii=False, indent=1), encoding="utf-8")
        print(f"{len(games)} Verknüpfungen nach {args.json}")
        return 0
    for g in games:
        if g.get("error"):
            print(f"{g['name']}: Fehler {g['error']}")
            continue
        if g.get("skip"):
            continue
        ei = g.get("exe_info") or {}
        exe = g["exe"].rsplit("\\", 1)[-1]
        miss = " [Exe fehlt]" if ei.get("missing") else ""
        print(f"{g['name']} | {g['version_guess'] or '?'} ({g['version_source'] or '-'}) | {exe} "
              f"{ei.get('size', '?')} B {ei.get('date', '')}{miss}")
        if g.get("db"):
            print(f"    {db_text(g['db'])[0]}")
    return 0


def _size(n):
    for unit in ("B", "KB", "MB", "GB"):
        if n < 1024 or unit == "GB":
            return f"{n:.0f} {unit}" if unit == "B" else f"{n:.1f} {unit}"
        n /= 1024


def cmd_ls(sock, args):
    depth = 0 if args.recurse is None else args.recurse
    r = rpc(sock, {"op": "ls", "force": args.force, "path": args.path, "patterns": args.pattern, "recurse": depth,
                   "files_only": args.files, "limit": args.limit})
    if r is None:
        return 1
    files = 0
    for e in r["entries"]:
        if e.get("dir"):
            print(f"{'<DIR>':>10}  {'':16}  {e['path']}")
        elif e.get("error"):
            print(f"{'FEHLER':>10}  {'':16}  {e['path']}: {e['error']}")
        else:
            files += 1
            print(f"{_size(e['size']):>10}  {e['mtime']}  {e['path']}")
    print(f"{files} Dateien, {_size(r['total'])}" + (" (abgeschnitten, --limit)" if r["truncated"] else ""))
    return 0


def cmd_cat(sock, args):
    r = rpc(sock, {"op": "cat", "path": args.path, "grep": args.grep, "head": args.head, "tail": args.tail})
    if r is None:
        return 1
    if r["cut"]:
        print(f"(Datei {_size(r['size'])}, nur die letzten 4 MB gelesen)", file=sys.stderr)
    print("\n".join(r["lines"]))
    return 0


def cmd_ps(sock, args):
    r = rpc(sock, {"op": "ps", "filter": args.filter, "cmdline": args.cmdline})
    if r is None:
        return 1
    for p in r["procs"]:
        extra = f"  {p['cmdline']}" if p.get("cmdline") else ""
        print(f"{p['pid']:>6}  {p['mem_kb']:>8} KB  {p['name']}{extra}")
    if not r["procs"]:
        print("kein Prozess" + (f" mit '{args.filter}'" if args.filter else ""))
    return 0


def cmd_kill(sock, args):
    r = rpc(sock, {"op": "kill", "targets": args.targets, "tree": args.tree, "force": args.force})
    if r is None:
        return 1
    for k in r["killed"]:
        state = "läuft noch" if k["still_running"] else "beendet"
        print(f"{k['name']} {k['pid']}: {state}")
    return 0


def cmd_hash(sock, args):
    r = rpc(sock, {"op": "hash", "paths": args.paths, "algo": "sha1" if args.sha1 else "md5"})
    if r is None:
        return 1
    for p, h in r["hashes"].items():
        print(f"{h}  {p}")
    return 0


def cmd_copy(sock, args):
    req = {"op": "copy", "src": args.src, "dst": args.dst, "verify": args.verify}
    if args.force:
        req["force"] = True
    send_json(sock, req)
    r = recv_json(sock)
    for f in r.get("failed") or []:
        print(f"NICHT kopiert: {f['src']}: {f['error']}", file=sys.stderr)
    if "copied" in r:
        print(f"{len(r['copied'])} Dateien, {_size(r['bytes'])} in {r['seconds']} s nach {r['dst']}"
              + (", md5 geprüft" if args.verify else ""))
        if args.verify and len(r["copied"]) == 1:
            print(f"md5 {r['copied'][0]['md5']}")
    elif r.get("error"):
        print("Fehler:", r["error"], file=sys.stderr)
    return 0 if r.get("ok") else 1


def cmd_rm(sock, args):
    r = rpc(sock, {"op": "rm", "paths": args.paths, "recurse": args.recurse, "force": args.force})
    if r is None:
        return 1
    for p in r["removed"]:
        print(f"gelöscht: {p}")
    return 0


def cmd_disc(sock, args):
    r = rpc(sock, {"op": "disc", "force": args.force, "drive": args.drive})
    if r is None:
        return 1
    print(f"{r['drive']} Label {r['label']}")
    print("Wurzel: " + ", ".join(r["root"]))
    if r["protection"]:
        for k, v in r["protection"].items():
            print(f"Schutz {k}: {', '.join(v[:8])}" + (f" (+{len(v) - 8})" if len(v) > 8 else ""))
    else:
        print("Schutz: keine bekannten Dateien/Sektionen (dann ripiso, bei Lesefehlern Alcohol)")
    for e, sl in r["sections"].items():
        print(f"  {e}: {sl}")
    known = disc_lookup(r["label"], args.db)
    for d in known:
        flag = "" if d.get("verified", True) else " (nicht verifiziert)"
        print(f"Bekannt: {d['game']} {'/'.join(d['disc'])}: {d['protection']}{flag}, Image {d['image']}"
              + (f", Alcohol-Datentyp {d['alcohol_datatype']}" if d.get("alcohol_datatype") else ""))
        print(f"  Merkmal: {d['evidence']}" + (f"\n  Hinweis: {d['notes']}" if d.get("notes") else ""))
    if not known:
        print("Label nicht in disc-protection.json: nach dem Prüfen dort ergänzen")
    return 0


def disc_lookup(label, db=None):
    path = db or os.path.join(os.path.dirname(os.path.abspath(__file__)), "disc-protection.json")
    try:
        with open(path, encoding="utf-8") as f:
            discs = json.load(f)["discs"]
    except OSError:
        return []
    want = (label or "").strip().lower()
    return [d for d in discs if d.get("label") and d["label"].lower() == want]


def cmd_setupapi(sock, args):
    r = rpc(sock, {"op": "setupapi", "grep": args.grep, "last": args.last})
    if r is None:
        return 1
    print("\n\n".join(b.strip() for b in r["blocks"]))
    return 0


def _find_window(sock, pattern):
    import re
    top = rpc(sock, {"op": "ui"})
    pat = re.compile(pattern, re.I)
    for w in (top or {}).get("windows", []):
        if pat.search(w["text"]) or pat.search(w["exe"]):
            return w
    return None


def _press_label(sock, window, labels):
    w = _find_window(sock, window)
    if not w:
        return None
    r = rpc(sock, {"op": "ui", "hwnd": w["hwnd"]})
    for c in (r or {}).get("controls", []):
        if c["class"].lower() in BUTTON_CLASSES and c["enabled"] and _label_norm(c["text"]) in labels:
            rpc(sock, {"op": "press", "hwnd": c["hwnd"]})
            return c["text"]
    return None


def _install_eula(sock, args, res):
    """GOG-Inno mit EULA-Checkbox: interaktiv starten, Checkbox anklicken, Installieren, am Ende Verlassen."""
    cmd = f'"{args.setup}" /SP- /LANG={args.lang} "/DIR={args.dir}" "/LOG={res["log"]}"'
    rpc(sock, {"op": "run", "cmd": cmd, "detach": True})
    w = None
    for _ in range(60):
        time.sleep(2)
        w = _find_window(sock, r"\.tmp$")
        if w and w["rect"][2] - w["rect"][0] > 300:
            break
    if not w:
        print("Setup-Fenster nicht gefunden", file=sys.stderr)
        return 1
    l, t, rgt, b = w["rect"]
    rpc(sock, {"op": "click", "x": (l + rgt) // 2 - 88, "y": b - 28, "button": "left"})
    time.sleep(1)
    if not _press_label(sock, r"\.tmp$", {"installieren", "install"}):
        print("Button Installieren nicht gefunden (Checkbox nicht getroffen?), per shot prüfen", file=sys.stderr)
        return 1
    print("EULA angehakt, installiere ...")
    deadline = time.time() + args.timeout
    while time.time() < deadline:
        time.sleep(5)
        r = rpc(sock, {"op": "cat", "path": res["log"], "tail": 5})
        text = "\n".join((r or {}).get("lines", []))
        if "Current Page: Finished" in text or "Log closed" in text:
            break
    _press_label(sock, r"\.tmp$", {"verlassen", "exit", "fertigstellen", "finish"})
    r = rpc(sock, {"op": "cat", "path": res["log"], "grep": "Installation process succeeded"})
    ok = bool(r and r.get("lines"))
    print("fertig: Installation process succeeded" if ok else f"nicht bestätigt, Log prüfen: {res['log']}")
    return 0 if ok else 1


def cmd_install(sock, args):
    req = {"op": "install", "setup": args.setup, "dir": args.dir, "kind": args.kind, "lang": args.lang,
           "args": args.args, "force": args.force, "timeout": args.timeout, "detect_only": args.detect}
    r = rpc(sock, req)
    if r is None:
        return 1
    if args.detect:
        print(f"Typ: {r['kind']}")
        return 0
    if r["status"] == "unbekannt":
        print(f"Typ {r['kind']}: {r['hint']}")
        return 1
    if "exit" not in r:
        # Zeitüberschreitung: Server schickt nur status, kind, cmd, detail
        print(f"FEHLER: {r.get('detail', r['status'])}\n  {r.get('cmd', '')}")
        return 1
    print(f"Typ {r['kind']}, {r['seconds']} s, Exit {r['exit']}, {r['files']} Dateien in {args.dir}, Log {r['log']}")
    if r["status"] == "eula":
        print("Silent an der EULA-Seite abgebrochen (GOG), interaktiv mit Checkbox")
        return _install_eula(sock, args, r)
    if r["status"] == "fehler" and r["kind"] == "inno" and r.get("exit") == 0 and r.get("files") and not r.get("tail"):
        # altes Inno Setup (4.x) kennt /LOG nicht: kein Log, dann zählen Exit-Code und Dateien
        print("ok (kein Inno-Log, altes Setup? Exit 0 und Dateien vorhanden)")
        return 0
    if r["status"] != "ok":
        print("FEHLER, Log-Ende:")
        for l in r["tail"]:
            print("  " + l)
        return 1
    print("ok")
    return 0


def cmd_uninstall(sock, args):
    r = rpc(sock, {"op": "uninstall", "name": args.name, "run": args.run})
    if r is None:
        return 1
    for e in r["entries"]:
        print(f"{e['name']} {e['version']} [{e['key']}]\n  {e['uninstall']}")
    if r.get("started"):
        print(f"gestartet: {r['started']} (Dialoge mit ui/press bedienen)")
    elif not r["entries"]:
        print("kein Eintrag")
    return 0



GAMECHECK_LABEL = {"patch": "Patch da", "unklar": "unklar", "aktuell": "aktuell", "fehlt": "Exe fehlt", "unbekannt": "unbekannt"}


def cmd_gamecheck(sock, args):
    """Bekannte Spiele mit installierter und neuester Version (Server v17, op gamescan)."""
    if args.push_db:
        r = rpc(sock, {"op": "ping"})
        if r is None:
            return 1
        db = Path(__file__).resolve().with_name("game-versions.json")
        target = r["script"].rsplit("\\", 1)[0] + "\\game-versions.json"
        _put_bytes(sock, db.read_bytes(), target)
        print(f"Datenbank hochgeladen: {Path(db).name} (Stand {json.loads(db.read_text(encoding='utf-8'))['stand']}). "
              "Sie gilt nur, wenn ihr Stand neuer ist als der in xpserver.exe eingebaute.")
    r = rpc(sock, {"op": "gamescan", "hash": not args.fast})
    if r is None:
        return 1
    rows = r["games"]
    if args.json:
        print(json.dumps(r, ensure_ascii=False, indent=1))
        return 0
    shown = rows if args.alle else [g for g in rows if g["status"] not in ("aktuell", "unbekannt")]
    for g in shown:
        lab = GAMECHECK_LABEL.get(g["status"], g["status"])
        ver = g.get("version") or g.get("problem") or g["exe"].rsplit("\\", 1)[-1]
        if g.get("confidence") == "niedrig":
            ver = "? " + ver
        line = f"{lab:10} {g['name'][:34]:34} {ver[:44]:44}"
        if g.get("latest") and g["status"] != "aktuell":
            line += f" -> {g['latest']}"
        print(line.rstrip())
    count = {}
    for g in rows:
        count[g["status"]] = count.get(g["status"], 0) + 1
    print(("\n" if shown else "") + ", ".join(f"{count[s]} {GAMECHECK_LABEL[s]}" for s in GAMECHECK_LABEL if s in count)
          + f"  (Datenbank Stand {r['stand']}, {r['db_source']}; laden {r['db_ms']} ms, suchen {r['find_ms']} ms, "
          f"md5 {r['hashed']} neu in {r['hash_ms']} ms, {r['cached']} aus dem Cache)")
    if not args.alle:
        print("Alle zeigen: --alle")
    return 0


def cmd_ver(sock, args):
    r = rpc(sock, {"op": "ver", "paths": args.paths})
    if r is None:
        return 1
    for p, v in r["files"].items():
        if v.get("error"):
            print(f"{p}: Fehler {v['error']}")
            continue
        st = v.get("strings") or {}
        print(f"{p}\n  Datei {v.get('file_version') or '-'}  Produkt {v.get('product_version') or '-'}  "
              f"{v.get('size')} B  {v.get('date')}  md5 {v.get('md5') or '-'}")
        for k in ("ProductName", "FileDescription", "CompanyName", "FileVersion", "ProductVersion"):
            if st.get(k):
                print(f"  {k}: {st[k]}")
    return 0


def cmd_ini(sock, args):
    rc = 0
    for path in args.files:
        r = rpc(sock, {"op": "ini", "path": path, "section": args.section, "key": args.key, "value": args.value})
        if r is None:
            rc = 1
            continue
        if args.value is None:
            print(f"{path}: {args.key}={r['old']}")
        elif r["changed"]:
            print(f"{path}: {args.key} {r['old']} -> {args.value} (Sicherung {r['backup']})")
        else:
            print(f"{path}: {args.key} schon {args.value}")
    return rc


def cmd_nv(sock, args):
    req = {"op": "nv"}
    if args.setting and args.value:
        req["set"] = [args.setting, args.value]
    elif args.setting:
        req["names"] = [args.setting]
    r = rpc(sock, req)
    if r is None:
        return 1
    for k, v in r["settings"].items():
        print(f"{k}: {v}")
    return 0


def cmd_toc(sock, args):
    r = rpc(sock, {"op": "toc", "force": args.force, "drive": args.drive})
    if r is None:
        return 1
    print(f"{args.drive} Label {r['label']}")
    for t in r["tracks"]:
        kind = "Daten" if t["data"] else "Audio"
        print(f"  Spur {t['track']:2d} {kind:5s} LBA {t['lba']:6d}  {t['sectors']:6d} Sektoren  {t['sectors'] / 75 / 60:5.1f} min")
    return 0


def cmd_ripcd(sock, args):
    r = rpc(sock, {"op": "ripcd", "force": args.force, "drive": args.drive, "folder": args.folder, "name": args.name})
    if r is None:
        return 1
    print(f"{r['cue']}: Label {r['label']}, {len(r['tracks'])} Spuren, {r['seconds']} s")
    for t in r["tracks"]:
        bad = f"  {t['bad']} unlesbar ({t['bad_range'][0]}-{t['bad_range'][1]}), Nullen" if t["bad"] else ""
        print(f"  {t['file']}: {t['sectors']} Sektoren md5 {t['md5']}{bad}")
    return 0


def _label_norm(s):
    return " ".join(s.replace("&", "").split()).lower()


def cmd_press(sock, args):
    if args.hwnd:
        r = rpc(sock, {"op": "press", "hwnd": int(args.hwnd, 0)})
        if r:
            print(f"ok ({r['how']})")
        return 0 if r else 1
    if not args.label:
        raise Abort(EXIT_USAGE, "press braucht HWND oder --label TEXT")
    import re
    top = rpc(sock, {"op": "ui"})
    if top is None:
        return 1
    want = _label_norm(args.label)
    pat = re.compile(args.window, re.I) if args.window else None
    for w in top["windows"]:
        if pat and not (pat.search(w["text"]) or pat.search(w["exe"])):
            continue
        if not w["enabled"] or w["class"].lower() in HIDE_TOP:
            continue
        r = rpc(sock, {"op": "ui", "hwnd": w["hwnd"]})
        if r is None:
            continue
        hit = next((c for c in r["controls"] if c["class"].lower() in BUTTON_CLASSES and c["enabled"]
                    and _label_norm(c["text"]) == want), None)
        if hit:
            p = rpc(sock, {"op": "press", "hwnd": hit["hwnd"]})
            if p is None:
                return 1
            print(f"gedrückt: \"{hit['text']}\" in {w['hwnd']:#x} \"{one(w['text'], 50)}\"")
            time.sleep(args.wait)
            return cmd_ui(sock, argparse.Namespace(hwnd=None, all=False, json=False))
    raise Abort(EXIT_FAILED, f"kein aktiver Button \"{args.label}\" gefunden" + (f" (Fenster ~ {args.window})" if args.window else ""),
                "not_found")


LOCK_DIR = r"C:\xpctl\lock"  # for servers without the ops hold and release: whoever creates the folder holds usagi


def _sh(sock, cmd, timeout=30):
    send_json(sock, {"op": "run", "cmd": cmd, "timeout": timeout})
    r = recv_json(sock)
    if not r.get("ok"):
        raise Abort(EXIT_FAILED, str(r.get("error")))
    return r["exit"], r["stdout"]


def _holder(sock):
    """(owner, since epoch, minutes) of the usagi lock, None without owner file."""
    code, out = _sh(sock, f"type {LOCK_DIR}\\owner.txt")
    parts = out.split()
    if code or len(parts) < 3:
        return None
    return parts[0], float(parts[1]), float(parts[2])


def _lock_line(h):
    until = time.strftime("%H:%M", time.localtime(h[1] + h[2] * 60))
    return f"belegt von {h[0]} seit {time.strftime('%H:%M', time.localtime(h[1]))}, bis {until}"


def _hold(sock, req):
    """Answer of the op hold or release, None from a server that does not have them (before v38)."""
    send_json(sock, req)
    r = recv_json(sock)
    if not r.get("ok") and (r.get("code") == "unknown_op" or str(r.get("error", "")).startswith("unbekannte op")):
        return None
    if not r.get("ok") and not r.get("held"):
        raise Abort(EXIT_FAILED, str(r.get("error")), r.get("code"))
    return r


def _held_line(h):
    """Who has the machine, from the answer of the server."""
    since, until = h["since"][11:16], h["until"][11:16]
    if h["local"]:
        return f"am XP zurückgenommen seit {since}, bis {until} (endet dort im Tray-Menü oder von selbst)"
    who = f"belegt von {h['owner']}" if h["owner"] else "belegt, ohne Besitzer (unlock --force)"
    return f"{who} seit {since}, bis {until}" + (f" ({h['reason']})" if h["reason"] else "")


def cmd_lock(sock, args):
    """Take usagi for one user (Claude session or Michael) before starting a game. Exit 5 while someone else
    holds it; an expired lock (older than its minutes) may be taken over."""
    if not args.status and not re.fullmatch(r"[\w.-]+", args.owner or ""):
        raise Abort(EXIT_USAGE, "lock braucht einen Namen ohne Leerzeichen, z. B. den Agent-Namen")
    r = _hold(sock, {"op": "hold"} if args.status else
              {"op": "hold", "owner": args.owner, "minutes": args.minutes, "reason": args.reason or ""})
    if r is None:
        return _folder_lock(sock, args)
    if args.status:
        print(_held_line(r["held"]) if r["held"] else "frei")
        return 0
    if not r["ok"]:
        print(_held_line(r["held"]), file=sys.stderr)
        return EXIT_LOCKED
    print(f"usagi gehört {args.owner} für {args.minutes:g} min")
    return 0


def _folder_lock(sock, args):
    if args.status:
        exists = _sh(sock, f"if exist {LOCK_DIR}\\nul (exit 0) else (exit 1)")[0] == 0
        h = _holder(sock) if exists else None
        print(_lock_line(h) if h else ("belegt, ohne Besitzer (unlock --force)" if exists else "frei"))
        return 0
    if _sh(sock, f"mkdir {LOCK_DIR}")[0] != 0:
        h = _holder(sock)
        # ponytail: takeover of an expired lock is not atomic, two sessions in the same second could both win
        if h is None:
            print("belegt, ohne Besitzer (gerade angelegt oder abgestürzt: unlock --force)", file=sys.stderr)
            return EXIT_LOCKED
        if h[0] != args.owner and time.time() < h[1] + h[2] * 60:
            print(_lock_line(h), file=sys.stderr)
            return EXIT_LOCKED
    _sh(sock, f"echo {args.owner} {time.time():.0f} {args.minutes:g} > {LOCK_DIR}\\owner.txt")
    print(f"usagi gehört {args.owner} für {args.minutes:g} min")
    return 0


def cmd_unlock(sock, args):
    r = _hold(sock, {"op": "release", "owner": args.owner, "force": args.force})
    if r is None:
        return _folder_unlock(sock, args)
    if not r["ok"]:
        print(_held_line(r["held"]) + ("" if r["held"]["local"] else ", nicht deins (--force zum Freigeben)"), file=sys.stderr)
        return EXIT_LOCKED
    print("usagi frei")
    return 0


def _folder_unlock(sock, args):
    h = _holder(sock)
    if h and h[0] != args.owner and not args.force:
        print(_lock_line(h) + ", nicht deins (--force zum Freigeben)", file=sys.stderr)
        return EXIT_LOCKED
    _sh(sock, f"if exist {LOCK_DIR}\\nul rmdir /s /q {LOCK_DIR}")
    print("usagi frei")
    return 0


def _seconds(text):
    v = float(text)
    if not 0 < v < 1e6:
        raise ValueError(text)
    return v


FAILURES = (Abort, OSError, EOFError, ValueError, KeyError, RuntimeError, re.error, struct.error, zlib.error)


def explain(e):
    """What a failure of a command means: (exit code, text, code for --json). XPCTL_DEBUG=1 shows the traceback."""
    if os.environ.get("XPCTL_DEBUG"):
        import traceback
        traceback.print_exception(type(e), e, e.__traceback__)
    if isinstance(e, Abort):
        rc, text, kind = e.code, str(e), e.kind
    elif isinstance(e, KeyError):
        rc, text, kind = EXIT_FAILED, f"in der Antwort des Servers fehlt {e} (xpserver zu alt? xpctl.py update)", "failed"
    else:
        rc, text, kind = EXIT_FAILED, str(e) or type(e).__name__, "not_found" if isinstance(e, FileNotFoundError) else "failed"
    return rc, " ".join(text.split()), kind


def _dump(obj):
    print(json.dumps(obj, ensure_ascii=False), flush=True)


def json_answer(cmd, answers, rc, out, err, failure):
    """The line of --json. One op: its answer. Several: "answers" and what the command would have printed ("text", or
    "result" where that is JSON). "exit" is the exit code of xpctl.py, an "exit" of the op itself becomes "op_exit"."""
    for a in answers:
        if a["op"] == "productkey":
            a.pop("key", None)              # only ever goes to the file
    if len(answers) == 1:
        r = {k: v for k, v in answers[0].items() if k != "op"}
        if "exit" in r:
            r["op_exit"] = r.pop("exit")
        refused = r if r.get("ok") is False else None
    else:
        r = {"ok": rc == 0}
        if cmd in ("saves", "trial", "compare", "bench") and out[:1] in ("{", "["):
            r["result"] = json.loads(out)
        else:
            r.update(text=out, answers=answers)
        if err and rc == 0:
            r["warnings"] = err
        refused = next((a for a in reversed(answers) if a.get("ok") is False), None)
    if failure:
        r.update(ok=False, error=failure[1], code=failure[2])
    elif refused:
        if rc:
            r.update(ok=False, error=refused.get("error"), code=refused.get("code") or "failed")
    elif rc and cmd not in ("run", "wait"):     # there the exit code is the result: of the program, or the time limit
        text = (err or out).strip()
        r.update(ok=False, error=text[8:] if text.startswith("Fehler: ") else text, code=ERROR_CODES.get(rc, "failed"))
    r["exit"] = rc
    return r


def run_command(sock, args, extra=None):
    """Run one command: (exit code, whether the connection can go on). Failures are printed, with --json as part of its line."""
    failure = None
    if not args.raw:
        try:
            return args.fn(sock, args), True
        except BrokenPipeError:
            raise
        except FAILURES as e:
            failure = explain(e)
            print("Fehler: " + failure[1], file=sys.stderr)
            return failure[0], False
    if args.cmd in ("saves", "trial", "compare", "bench"):
        args.json = True                        # the client decodes the files, their raw bytes say nothing
    if args.cmd == "fps":
        args.once = True
    out, err, rc = io.StringIO(), io.StringIO(), EXIT_FAILED
    _recorded.answers = []
    try:
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
            rc = args.fn(sock, args)
    except FAILURES as e:
        failure = explain(e)
        rc = failure[0]
    finally:
        answers, _recorded.answers = _recorded.answers, None
    _dump({**(extra or {}), **json_answer(args.cmd, answers, rc, out.getvalue(), err.getvalue(), failure)})
    return rc, failure is None


def split_step(text):
    """Words of a do step. Quotes work as in a shell, a backslash is an ordinary character (Windows paths)."""
    lex = shlex.shlex(text, posix=True, punctuation_chars=False)
    lex.whitespace_split, lex.escape, lex.commenters = True, "", ""
    return list(lex)


def cmd_do(sock, args):
    """Several commands over one connection. After a failure inside a command, or an update, the next step connects anew:
    nobody knows what the old connection still has to say. Exit code: that of the first step that failed."""
    first, own = 0, None
    try:
        for n, (text, step) in enumerate(args.steps, 1):
            if sock is None or sock.fileno() < 0:
                sock = own = open_connection(args.host, args.port, load_key())
            if not step.raw:
                print(f"== {n}/{len(args.steps)} {text}", flush=True)
            rc, usable = run_command(sock, step, {"step": n, "command": text})
            sys.stdout.flush()
            if not usable:
                sock.close()
                sock = None
            first = first or rc
            if rc and not args.keep_going:
                left = [t for t, _ in args.steps[n:]]
                if left:
                    print(f"Schritt {n} fehlgeschlagen (Exit {rc}), nicht ausgeführt: " + " | ".join(left), file=sys.stderr)
                break
        return first
    finally:
        if own is not None:
            own.close()


class Parser(clihelp.Parser):
    """With --json a wrong call is a JSON line too."""

    def error(self, message):
        if "--json" in sys.argv:
            raise Abort(EXIT_USAGE, f"{self.prog}: {message}")
        super().error(message)


def main() -> int:
    """Run one command. Whatever goes wrong on the way becomes one line and an exit code."""
    global READ_TIMEOUT
    args = argparse.Namespace(raw="--json" in sys.argv)     # until the arguments are parsed
    try:
        parse_args(args)
        READ_TIMEOUT = args.read_timeout
        if "offline" not in args:
            return _main(args)
        out = io.StringIO()
        with contextlib.redirect_stdout(out) if args.raw else contextlib.nullcontext():
            rc = args.offline(args) or 0
        if args.raw:
            _dump({"ok": rc == 0, "text": out.getvalue(), "exit": rc})
        return rc
    except BrokenPipeError:                         # the reader of stdout is gone (xpctl.py ls ... | head)
        os.dup2(os.open(os.devnull, os.O_WRONLY), sys.stdout.fileno())
        return EXIT_FAILED
    except FAILURES as e:
        rc, text, kind = explain(e)
    if args.raw:
        _dump({"ok": False, "error": text, "code": kind, "exit": rc})
    else:
        print("Fehler: " + text, file=sys.stderr)
    return rc


def _accept_json(p):
    """--json for every command that has no --json of its own, also behind its sub commands."""
    if "--json" not in p._option_string_actions:
        p.add_argument("--json", dest="raw", action="store_true", default=argparse.SUPPRESS, help="Antwort des Servers als eine Zeile JSON")
    for a in p._actions:
        if isinstance(a, argparse._SubParsersAction):
            for q in a.choices.values():
                _accept_json(q)


def build_parser():
    ap = Parser(prog=clihelp.PROG, usage=f"{clihelp.PROG} [-m NAME | --host IP] [--port N] [--read-timeout SEK] [--json] BEFEHL ...")
    ap.add_argument("-m", "--machine", metavar="NAME", help="gespeicherter Rechner, siehe init und machines (oder XPCTL_MACHINE)")
    ap.add_argument("--host", help="IP/Name des XP-Rechners (oder XPCTL_HOST)")
    ap.add_argument("--port", type=int, help="Port des Servers (Standard 5050, oder XPCTL_PORT)")
    ap.add_argument("--read-timeout", type=_seconds, default=os.environ.get("XPCTL_READ_TIMEOUT") or None, metavar="SEKUNDEN",
                    help="so lange darf der Server schweigen, dann Exit 124 (Standard 30, lange Ops mehr; oder XPCTL_READ_TIMEOUT)")
    ap.add_argument("--json", dest="raw", action="store_true",
                    help="Antwort des Servers als eine Zeile JSON plus exit, für jeden Befehl (docs/protocol.md)")
    sub = ap.add_subparsers(dest="cmd", required=True, prog=ap.prog, metavar="BEFEHL")

    p = sub.add_parser("help", help="diese Übersicht, eine Gruppe (help files), ein Befehl (help lnk make) oder "
                       "die Seite für Agenten (help agents)")
    p.add_argument("topic", nargs="*", metavar="THEMA", help="agents, eine Gruppe oder ein Befehl")
    p.set_defaults(offline=lambda args: print(clihelp.help_text(ap, args.topic), end=""))

    p = sub.add_parser("do", help="mehrere Befehle über eine Verbindung, hält beim ersten Fehler an")
    p.add_argument("steps", nargs="+", metavar="'BEFEHL ...'", help="je Schritt ein Argument, z. B. 'press --label \"Weiter >\"'; \\ ist ein normales Zeichen")
    p.add_argument("--keep-going", action="store_true", help="nach einem Fehler weitermachen (Exit-Code: der erste Fehler)")
    p.set_defaults(fn=cmd_do)

    p = sub.add_parser("completion", help="Skript für die Tab-Vervollständigung ausgeben, "
                       "zsh: source <(xpctl.py completion zsh), bash: eval \"$(xpctl.py completion bash)\"")
    p.add_argument("shell", choices=list(clihelp.SHELLS))
    p.set_defaults(offline=lambda args: print(clihelp.completion(ap, args.shell), end=""))

    p = sub.add_parser("init", help="Rechner unter einem Namen speichern und prüfen. Das Passwort wird abgefragt (oder kommt als erste "
                       "Zeile von stdin) und landet nur in NAME.key. Noch einmal aufrufen ändert die Adresse")
    p.add_argument("name", metavar="NAME")
    p.add_argument("address", metavar="ADRESSE")
    p.add_argument("--shots", metavar="ORDNER", help="Ordner für Screenshots dieses Rechners (Standard: XPCTL_SHOTS)")
    p.set_defaults(offline=cmd_init)

    p = sub.add_parser("machines", help="gespeicherte Rechner und wann sie zuletzt erreichbar waren, ohne Netzzugriff")
    p.add_argument("--json", action="store_true")
    p.set_defaults(offline=cmd_machines)

    sub.add_parser("ping", help="Verbindung und Anmeldung prüfen, zeigt Version und System des Servers").set_defaults(fn=cmd_ping)

    p = sub.add_parser("bench", help="Dauer von Anmeldung, ping, ui, shot und Tempo von put und get messen. Vorher lock nehmen: "
                       "eine Datei von 100 MB liegt kurz im Ordner des Servers, danach ist sie wieder weg")
    p.add_argument("--mb", type=int, nargs="+", default=[1, 10, 100], metavar="N", help="Dateigrößen in MB (Standard 1 10 100)")
    p.add_argument("--json", action="store_true")
    p.set_defaults(fn=cmd_bench)

    p = sub.add_parser("run", help="Befehl in der XP-Shell (cmd) ausführen, Ausgabe und Exit-Code kommen zurück")
    p.add_argument("--timeout", type=float, default=60)
    p.add_argument("--cwd")
    p.add_argument("--detach", action="store_true", help="starten und nicht warten (GUI/Installer)")
    p.add_argument("command", nargs=argparse.REMAINDER)
    p.set_defaults(fn=cmd_run)

    p = sub.add_parser("start", help="Programm direkt starten, Job-Nummer und echte pid, Exit-Code und Ausgabe bleiben (Server v32)")
    p.add_argument("--cwd", help="Arbeitsordner (Standard: Ordner der Exe)")
    p.add_argument("--limit", type=_seconds, metavar="SEK", help="der Server beendet es nach so vielen Sekunden, auch wenn der Client weg ist (Server v37)")
    p.add_argument("--json", action="store_true")
    p.add_argument("exe")
    p.add_argument("args", nargs=argparse.REMAINDER)
    p.set_defaults(fn=cmd_start)

    p = sub.add_parser("job", help="gestartetes Programm: Zustand, Exit-Code, Laufzeit, Ausgabe; --kill beendet es mit allen Kindern")
    p.add_argument("id", nargs="?", help="Job-Nummer aus start, z. B. j3")
    p.add_argument("--list", action="store_true", help="alle Jobs")
    p.add_argument("--kill", action="store_true")
    p.add_argument("--tail", type=int, default=20, help="letzte N Zeilen der Ausgabe (Standard 20)")
    p.add_argument("--json", action="store_true")
    p.set_defaults(fn=cmd_job)

    p = sub.add_parser("put", help="eine Datei auf den XP kopieren, mit Prüfsumme (ganze Ordner: sync)")
    p.add_argument("local")
    p.add_argument("remote")
    p.add_argument("--mkdir", action="store_true", help="Zielordner anlegen")
    p.set_defaults(fn=cmd_put)

    p = sub.add_parser("get", help="eine Datei vom XP holen, mit Prüfsumme (ganze Ordner: fetch)")
    p.add_argument("remote")
    p.add_argument("local")
    p.set_defaults(fn=cmd_get)

    for name, fn, local_first in (("sync", cmd_sync, True), ("fetch", cmd_fetch, False)):
        p = sub.add_parser(name, help="Ordner auf den XP bringen, nur was sich geändert hat (Server v34)" if local_first else
                           "Ordner vom XP holen, nur was sich geändert hat (Server v34)")
        for a in ("local", "remote") if local_first else ("remote", "local"):
            p.add_argument(a, help="Ordner hier" if a == "local" else r"Ordner auf dem XP, z. B. C:\Games\Spiel")
        p.add_argument("--dry-run", action="store_true", help="nur zeigen, was sich ändern würde")
        p.add_argument("--exclude", action="append", default=[], metavar="MUSTER",
                       help="weglassen (mehrfach), z. B. *.pdb, .git, data/cache; --delete lässt es auf dem XP liegen")
        if local_first:
            p.add_argument("--delete", action="store_true", help="auf dem XP löschen, was hier nicht liegt")
        else:
            p.add_argument("--force", action="store_true", help="auch wenn ein Alcohol-Assistent offen ist")
        p.set_defaults(fn=fn)

    p = sub.add_parser("ui", help="Fenster und Controls als Text (billig, zuerst benutzen)")
    p.add_argument("--hwnd", help="Controls dieses Fensters statt des Vordergrundfensters")
    p.add_argument("--all", action="store_true", help="auch unsichtbare/leere Einträge")
    p.add_argument("--json", action="store_true")
    p.set_defaults(fn=cmd_ui)

    p = sub.add_parser("shot", help="Screenshot als PNG (Standard: halbe Größe)")
    p.add_argument("--hwnd", help="nur dieses Fenster")
    p.add_argument("--region", help="l,t,r,b in Bildschirmkoordinaten")
    p.add_argument("--scale", type=float, help="Standard 0.5, mit --game 1")
    p.add_argument("--full", action="store_true", help="volle Größe")
    p.add_argument("--jpeg", type=int, nargs="?", const=90, metavar="1-100", help="JPEG statt PNG (ohne Zahl: 90)")
    way = p.add_mutually_exclusive_group()
    way.add_argument("--game", action="store_true", help="Bild aus dem Spiel im Vordergrund, sonst Fehler")
    way.add_argument("--gdi", action="store_true", help="immer den Bildschirm, auch wenn ein Spiel vorn ist")
    p.add_argument("--out")
    p.set_defaults(fn=cmd_shot)

    p = sub.add_parser("wait", help="blockieren, bis Fenster, Prozess, Datei, Logzeile oder FPS da sind (Server v31); "
                       "mehrere Bedingungen: die erste, die zutrifft. Exit 0 erfüllt, 124 Timeout")
    p.add_argument("--window", metavar="REGEX", help="sichtbares Fenster, Titel oder Exe passt (gibt das Handle aus)")
    p.add_argument("--no-window", metavar="REGEX", help="kein solches Fenster (mehr)")
    p.add_argument("--process", metavar="NAME", help="Prozess läuft (ganzer Name, .exe darf fehlen)")
    p.add_argument("--exit", metavar="PID|NAME|JOB", help="Prozess oder Job (j3 aus start) ist beendet, gibt den Exit-Code aus")
    p.add_argument("--file", metavar="PFAD", help="Datei ist da")
    p.add_argument("--stable", type=float, metavar="SEK", help="zu --file: und seit so vielen Sekunden unverändert")
    p.add_argument("--log", metavar="DATEI", help="Textdatei enthält --grep (auch schon vorhandene Zeilen zählen)")
    p.add_argument("--grep", "-g", metavar="TEXT", help="zu --log: Teilstring (ohne Groß/klein) oder /regex/")
    p.add_argument("--fps-above", type=float, metavar="N", help="laufendes Spiel schafft mehr als N FPS")
    p.add_argument("--timeout", type=float, default=60, metavar="SEK")
    p.add_argument("--json", action="store_true")
    p.set_defaults(fn=cmd_wait)

    p = sub.add_parser("trial", help="Build auf den XP, starten, warten, Bilder, FPS, Logs, Absturzbericht, aufräumen (Server v37). "
                       "Exit 0 nur bei passed", description="Einstellungen aus trial.json, Schalter gehen vor. Schlüssel und Beispiel: client/README.md")
    p.add_argument("file", nargs="?", metavar="trial.json")
    for name, text in (("name", "Name im Ergebnis"), ("build", "lokaler Ordner mit dem Build"), ("remote", "eigener Ordner auf dem XP"),
                       ("exe", "Programm im Build"), ("cwd", "Arbeitsordner auf dem XP"), ("owner", "Name in der Sperre"),
                       ("out", "lokaler Ordner für die Ergebnisse (Standard: trials)")):
        p.add_argument("--" + name, help=text)
    for name, text in (("exclude", "nicht mitschicken"), ("fetch", "weitere Datei auf dem XP holen, voller Pfad")):
        p.add_argument("--" + name, action="append", help=text + " (mehrfach)")
    p.add_argument("--arg", action="append", dest="args", help="Argument des Programms, mit =: --arg=-window (mehrfach)")
    p.add_argument("--shot", action="append", dest="shots", type=float, metavar="SEK", help="Bild so viele Sekunden nach dem Warten (mehrfach)")
    for name, text in (("timeout", "längstes Warten"), ("seconds", "Laufzeit nach dem Warten"),
                       ("close-timeout", "Zeit zum Beenden"), ("minutes", "Minuten der Sperre zusätzlich zum Lauf")):
        p.add_argument("--" + name, type=float, help=text)
    p.add_argument("--end", choices=("close", "exit", "kill"), help="close: Fenster schließen, exit: endet selbst, kill: sofort")
    p.add_argument("--keep", action="store_true", help="Ordner auf dem XP liegen lassen")
    for name, kind in (("window", str), ("no-window", str), ("process", str), ("file", str), ("stable", float), ("log", str),
                       ("grep", str), ("fps-above", float)):
        p.add_argument("--wait-" + name, type=kind, help="wie wait --" + name)
    p.add_argument("--json", action="store_true", help="result.json auch ausgeben")
    p.set_defaults(fn=cmd_trial)

    p = sub.add_parser("compare", help="Original und Rebuild nacheinander, gleiche Bilder nebeneinander (Server v37). Exit 0 nur bei complete",
                       description="trial.json mit \"original\" und \"saves\", siehe client/README.md. Das Original läuft aus einer Kopie.")
    p.add_argument("file", metavar="trial.json")
    for name, text in (("owner", "Name in der Sperre"), ("out", "lokaler Ordner für die Ergebnisse (Standard: trials)")):
        p.add_argument("--" + name, help=text)
    p.add_argument("--minutes", type=float, help="Minuten der Sperre zusätzlich zum Lauf")
    p.add_argument("--keep", action="store_true", help="beide Ordner auf dem XP liegen lassen")
    p.add_argument("--json", action="store_true", help="result.json auch ausgeben")
    p.set_defaults(fn=cmd_trial)

    p = sub.add_parser("click", help="Mausklick auf Bildschirmkoordinaten")
    p.add_argument("x", type=int)
    p.add_argument("y", type=int)
    p.add_argument("--right", action="store_true")
    p.add_argument("--double", action="store_true")
    p.add_argument("--move", action="store_true", help="nur bewegen")
    p.set_defaults(fn=cmd_click)

    p = sub.add_parser("press", help="Button auslösen: per hwnd oder --label (zeigt danach den nächsten Dialog)")
    p.add_argument("hwnd", nargs="?")
    p.add_argument("--label", help='Beschriftung, z.B. "Weiter >" (& und Groß/klein egal)')
    p.add_argument("--window", help="Regex auf Fenstertitel oder Exe")
    p.add_argument("--wait", type=float, default=3, help="Sekunden bis zur Anzeige des nächsten Dialogs")
    p.set_defaults(fn=cmd_press)

    # Spiele-Werkzeuge (Server v6)
    p = sub.add_parser("lnk", help="Verknüpfungen: show | make | launcher | icon | style")
    ls = p.add_subparsers(dest="action", required=True)
    q = ls.add_parser("show", help="Ziel, Argumente, Ordner, Icon, Fensterart")
    q.add_argument("names", nargs="+", help="Name (eindeutiger Anfang) oder voller .lnk-Pfad")
    q = ls.add_parser("make", help="Verknüpfung ohne CD anlegen/ändern, danach einsortieren")
    q.add_argument("name")
    q.add_argument("target")
    q.add_argument("--args", default="")
    q.add_argument("--dir", help="Arbeitsordner (Standard: Ordner des Ziels)")
    q.add_argument("--icon", help="Datei,Index")
    q.add_argument("--folder", help="Gruppenordner direkt (sonst nach der Gruppendatei, XPCTL_GROUPS)")
    q.add_argument("--no-group", action="store_true")
    q = ls.add_parser("launcher", help="Starter: mountet IMAGE auf G: und startet EXE (launch.vbs)")
    q.add_argument("name")
    q.add_argument("image", help="Pfad des Images aus Sicht des XP-Rechners (lokal oder UNC)")
    q.add_argument("dir", help="Spielordner")
    q.add_argument("exe", help="Exe relativ zum Spielordner")
    q.add_argument("--icon", help="Datei,Index (Standard: Spiel-Exe)")
    q.add_argument("--folder")
    q.add_argument("--no-group", action="store_true")
    q = ls.add_parser("icon", help="Icon setzen")
    q.add_argument("name")
    q.add_argument("icon", help="Datei,Index")
    q = ls.add_parser("style", help="Fensterart")
    q.add_argument("name")
    q.add_argument("show", choices=["normal", "max", "min"])
    p.set_defaults(fn=cmd_lnk)

    p = sub.add_parser("desk", help="Desktop-Gruppen: list | move | foldericon | group | ungroup")
    ds = p.add_subparsers(dest="action", required=True)
    q = ds.add_parser("list", help="Gruppenordner und ihre Verknüpfungen")
    q.add_argument("filter", nargs="?")
    q = ds.add_parser("move", help='in Gruppenordner, "-" = zurück auf den Desktop')
    q.add_argument("name")
    q.add_argument("folder")
    q = ds.add_parser("foldericon", help='Datei,Index oder "@<Verknüpfung>"')
    q.add_argument("folder")
    q.add_argument("icon")
    q = ds.add_parser("group", help="nach Gruppendatei einsortieren (--map oder XPCTL_GROUPS), Ordner-Icons setzen")
    q.add_argument("--map", help="lokale Zuordnungsdatei (Standard: XPCTL_GROUPS)")
    ds.add_parser("ungroup", help="alles aus den Gruppenordnern zurück auf den Desktop")
    p.set_defaults(fn=cmd_desk)

    p = sub.add_parser("deskpos", help="Desktop-Icons verschieben: list | move | grid | row")
    ps = p.add_subparsers(dest="action", required=True)
    ps.add_parser("list", help="Icons mit ihrer Position")
    q = ps.add_parser("move", help="Pixel")
    q.add_argument("name")
    q.add_argument("x", type=int)
    q.add_argument("y", type=int)
    q = ps.add_parser("grid", help="Raster, negativ = von rechts/unten")
    q.add_argument("name")
    q.add_argument("col", type=int)
    q.add_argument("row", type=int)
    q = ps.add_parser("row", help="Namen der Reihe nach in eine Zeile, --rest = alle außer System-Icons")
    q.add_argument("row", type=int)
    q.add_argument("names", nargs="*")
    q.add_argument("--rest", action="store_true")
    p.set_defaults(fn=cmd_deskpos)

    p = sub.add_parser("mount", help="Image per Alcohol einhängen (verweigert, wenn ein Spiel vorne läuft)")
    p.add_argument("image")
    p.add_argument("--drive", help="virtuelles Laufwerk (Standard: image_drive des Servers)")
    p.add_argument("--force", action="store_true")
    p.set_defaults(fn=cmd_mount)

    p = sub.add_parser("unmount", help="Alcohol-Laufwerk leeren")
    p.add_argument("--drive", help="virtuelles Laufwerk (Standard: image_drive des Servers)")
    p.add_argument("--force", action="store_true")
    p.set_defaults(fn=cmd_unmount)

    p = sub.add_parser("eject", help="physisches Laufwerk auswerfen")
    p.add_argument("--drive", help="Laufwerk (Standard: cd_drive des Servers oder erstes CD-Laufwerk)")
    p.add_argument("--force", action="store_true", help="auch wenn ein Alcohol-Assistent offen ist")
    p.set_defaults(fn=cmd_eject)

    p = sub.add_parser("ripiso", help="ungeschützte CD 1:1 als ISO lesen (geschützte: Alcohol MDF/MDS)")
    p.add_argument("target", help="Zieldatei auf dem XP-Rechner, z. B. Ordner\\Spiel.iso")
    p.add_argument("--drive", help="CD-Laufwerk (Standard wie bei eject)")
    p.add_argument("--force", action="store_true", help="auch wenn ein Alcohol-Assistent offen ist")
    p.set_defaults(fn=cmd_ripiso)

    p = sub.add_parser("ini", help="Wert in INI/CONF lesen oder setzen (Sicherung .xpctl-bak), mehrere Dateien möglich")
    p.add_argument("key")
    p.add_argument("files", nargs="+")
    p.add_argument("--section", "-s")
    p.add_argument("--value", "-v", help="ohne: nur lesen")
    p.set_defaults(fn=cmd_ini)

    p = sub.add_parser("nv", help="globale NVIDIA-3D-Einstellung lesen/setzen (vsync app|on|off, triplebuffer on|off, prerender N, "
                       "aa app|override|enhance, aamethod none|2x|2xq|4x|8x|16x, af app|user, aflevel 1-16; aa/af ab Server v20)")
    p.add_argument("setting", nargs="?", choices=["vsync", "triplebuffer", "prerender", "aa", "aamethod", "af", "aflevel"])
    p.add_argument("value", nargs="?")
    p.set_defaults(fn=cmd_nv)

    p = sub.add_parser("toc", help="Spuren der CD (Daten/Audio, Länge)")
    p.add_argument("--drive", default="E:")
    p.add_argument("--force", action="store_true", help="auch wenn ein Alcohol-Assistent offen ist")
    p.set_defaults(fn=cmd_toc)

    p = sub.add_parser("ripcd", help="CD mit Audiospuren als CUE + ISO/BIN je Spur (Mixed-Mode, DOSBox)")
    p.add_argument("folder", help=r"Zielordner, z.B. C:\Rips\Bleifuss")
    p.add_argument("name", help="Dateiname ohne Endung")
    p.add_argument("--drive", default="E:")
    p.add_argument("--force", action="store_true", help="auch wenn ein Alcohol-Assistent offen ist")
    p.set_defaults(fn=cmd_ripcd)

    p = sub.add_parser("pesec", help="PE-Sektionen einer Exe (stxt774/stxt371 = SafeDisc 2+, .securom)")
    p.add_argument("paths", nargs="+")
    p.set_defaults(fn=cmd_pesec)

    p = sub.add_parser("driver", help="Geräte auflisten, INF-Treiber installieren (Logo-Dialog per press)")
    p.add_argument("action", choices=["list", "install"])
    p.add_argument("target", nargs="?", help="list: Filter (Teilstring von ID/Name), install: INF-Pfad auf dem XP")
    p.add_argument("--hwid", help="nur diese Hardware-ID (Standard: alle angeschlossenen, die in der INF stehen)")
    p.set_defaults(fn=cmd_driver)

    p = sub.add_parser("games", help="Spiele-Icons mit Exe-Version, GOG-Info, Uninstall-Eintrag")
    p.add_argument("filter", nargs="?", help="Teil des Icon-Namens")
    p.add_argument("--json", help="Rohdaten als JSON in diese Datei (md5/Größe für neue Datenbank-Einträge)")
    p.add_argument("--db", help="Versionsdatenbank (Standard: game-versions.json neben xpctl.py)")
    p.add_argument("--gog-ssh", action="store_true",
                   help="GOG-Version aus den Setup-Dateinamen auf einem SSH-Host ergänzen (XPCTL_GOG_SSH, XPCTL_GOG_DIR)")
    p.set_defaults(fn=cmd_games)

    p = sub.add_parser("gamecheck", help="bekannte Spiele: installierte und neueste Version (Server v17)")
    p.add_argument("--alle", action="store_true", help="auch aktuelle und unbekannte zeigen")
    p.add_argument("--fast", action="store_true", help="ohne md5, nur Exe-Name und Größe")
    p.add_argument("--push-db", action="store_true", help="vorher client/game-versions.json neben xpserver.exe legen")
    p.add_argument("--json", action="store_true")
    p.set_defaults(fn=cmd_gamecheck)

    p = sub.add_parser("crash", help="warum ein Programm gestorben ist: Ereignisse, Dr. Watson, Dump, Exit-Code, fehlende DLLs (Server v35)")
    p.add_argument("--since", default="1d", metavar="ZEIT", help="30s, 10m, 2h, 1d oder 'YYYY-MM-DD hh:mm' (Uhr des XP, Standard 1d)")
    p.add_argument("--exe", metavar="NAME", help="nur dieses Programm, Name oder Pfad (mit Pfad auch ohne Absturz die Importe prüfen)")
    p.add_argument("--json", action="store_true")
    g = p.add_mutually_exclusive_group()
    g.add_argument("--get", metavar="ORDNER", help="Dump in diesen Ordner holen")
    g.add_argument("--setup", action="store_true", help="Dr. Watson als Debugger, Dumps nach C:\\xpctl\\dumps")
    g.add_argument("--undo", action="store_true", help="die Registry-Werte von vor --setup zurückschreiben")
    p.set_defaults(fn=cmd_crash)

    p = sub.add_parser("ls", help="Dateien mit Größe/Datum (statt run dir)")
    p.add_argument("path")
    p.add_argument("-r", "--recurse", type=int, nargs="?", const=-1, help="Tiefe, ohne Zahl = alles")
    p.add_argument("-p", "--pattern", nargs="+", help="Dateimuster, z.B. *.exe *.iso")
    p.add_argument("--files", action="store_true", help="nur Dateien")
    p.add_argument("--limit", type=int, default=2000)
    p.add_argument("--force", action="store_true", help="auch wenn ein Alcohol-Assistent offen ist")
    p.set_defaults(fn=cmd_ls)

    p = sub.add_parser("cat", help="Textdatei lesen/filtern (statt run type/findstr)")
    p.add_argument("path")
    p.add_argument("-g", "--grep", help="Teilstring (ohne Groß/klein) oder /regex/")
    p.add_argument("--head", type=int)
    p.add_argument("--tail", type=int)
    p.set_defaults(fn=cmd_cat)

    p = sub.add_parser("ps", help="Prozesse (statt run tasklist|findstr)")
    p.add_argument("filter", nargs="?")
    p.add_argument("--cmdline", action="store_true", help="Befehlszeilen (wmic)")
    p.set_defaults(fn=cmd_ps)

    p = sub.add_parser("kill", help="Prozesse beenden (statt run taskkill), prüft danach")
    p.add_argument("targets", nargs="+", help="PID oder exakter Name (xcopy.exe)")
    p.add_argument("--tree", action="store_true")
    p.add_argument("--force", action="store_true", help="auch Explorer/Python/Systemprozesse")
    p.set_defaults(fn=cmd_kill)

    p = sub.add_parser("hash", help="md5/sha1 von Dateien auf dem XP")
    p.add_argument("paths", nargs="+")
    p.add_argument("--sha1", action="store_true")
    p.set_defaults(fn=cmd_hash)

    p = sub.add_parser("copy", help="Datei/Ordner kopieren, unlesbare Dateien melden (statt run copy/xcopy)")
    p.add_argument("src")
    p.add_argument("dst", help=r"Ziel, mit \ am Ende = in den Ordner")
    p.add_argument("--verify", action="store_true", help="md5 Quelle/Ziel vergleichen")
    p.add_argument("--force", action="store_true", help="schreibgeschützte Zieldateien überschreiben (CD-Installationen)")
    p.set_defaults(fn=cmd_copy)

    p = sub.add_parser("rm", help="löschen (ohne --force nur in rm_roots der Server-Konfiguration und auf den Desktops)")
    p.add_argument("paths", nargs="+")
    p.add_argument("-r", "--recurse", action="store_true")
    p.add_argument("--force", action="store_true")
    p.set_defaults(fn=cmd_rm)

    p = sub.add_parser("disc", help="CD prüfen: Label, Kopierschutz-Dateien, PE-Sektionen")
    p.add_argument("drive", nargs="?", help="CD-Laufwerk (Standard wie bei eject)")
    p.add_argument("--db", help="Kopierschutz-Datenbank (Standard: disc-protection.json neben xpctl.py)")
    p.add_argument("--force", action="store_true", help="auch wenn ein Alcohol-Assistent offen ist")
    p.set_defaults(fn=cmd_disc)

    p = sub.add_parser("ver", help="Version/Größe/Datum/md5 von Exe- und DLL-Dateien")
    p.add_argument("paths", nargs="+")
    p.set_defaults(fn=cmd_ver)

    p = sub.add_parser("install", help="Installer still ausführen (Inno/NSIS/MSI erkannt), GOG-EULA automatisch, Log prüfen")
    p.add_argument("setup", help=r"z.B. \\server\share\setup_x.exe")
    p.add_argument("dir", help=r"Ziel, z.B. C:\Games\Spiel (muss leer sein, sonst --force)")
    p.add_argument("--kind", default="auto", choices=["auto", "inno", "nsis", "msi"])
    p.add_argument("--lang", default="german")
    p.add_argument("--args", default="", help="zusätzliche Installer-Argumente")
    p.add_argument("--force", action="store_true", help="auch in nicht leeren Zielordner")
    p.add_argument("--timeout", type=float, default=1800)
    p.add_argument("--detect", action="store_true", help="nur Installer-Typ anzeigen")
    p.set_defaults(fn=cmd_install)

    p = sub.add_parser("uninstall", help="Programm deinstallieren (Uninstall-Eintrag), Dialoge danach per press")
    p.add_argument("name", help="Teil von Anzeigename oder Schlüssel")
    p.add_argument("--run", action="store_true", help="Deinstaller starten (sonst nur anzeigen)")
    p.set_defaults(fn=cmd_uninstall)

    p = sub.add_parser("setupapi", help="letzte Treiberinstallationen aus setupapi.log")
    p.add_argument("-g", "--grep")
    p.add_argument("--last", type=int, default=5)
    p.set_defaults(fn=cmd_setupapi)

    p = sub.add_parser("vol", help="Datenträgerbezeichnung der Laufwerke")
    p.add_argument("drives", nargs="*")
    p.add_argument("--force", action="store_true", help="auch wenn ein Alcohol-Assistent offen ist")
    p.set_defaults(fn=cmd_vol)

    p = sub.add_parser("settext", help="Text direkt in ein Edit-Control schreiben")
    p.add_argument("hwnd")
    p.add_argument("text")
    p.set_defaults(fn=cmd_settext)

    p = sub.add_parser("type", help="Text tippen (an das Fenster mit Fokus)")
    p.add_argument("text")
    p.set_defaults(fn=cmd_type)

    p = sub.add_parser("key", help="Tasten, z.B. ENTER TAB ALT+F4 CTRL+A")
    p.add_argument("keys", nargs="+")
    p.set_defaults(fn=cmd_key)

    p = sub.add_parser("focus", help="Fenster nach vorne")
    p.add_argument("hwnd")
    p.set_defaults(fn=cmd_focus)

    p = sub.add_parser("close", help="WM_CLOSE an ein Fenster")
    p.add_argument("hwnd")
    p.set_defaults(fn=cmd_close)

    p = sub.add_parser("win", help="Fenster verschieben (move) oder als Gitter anordnen (tile)")
    ws = p.add_subparsers(dest="action", required=True)
    q = ws.add_parser("move", help="HWND X Y BREITE HÖHE (Bildschirmpixel)")
    q.add_argument("hwnd")
    for k in ("x", "y", "w", "h"):
        q.add_argument(k, type=int)
    q = ws.add_parser("tile", help="alle Fenster, deren Titel auf REGEX passt, nach Titel sortiert im Gitter")
    q.add_argument("title", help="Regex auf den Fenstertitel")
    q.add_argument("--exe", help="nur Fenster dieses Prozesses, z.B. Explorer.EXE")
    q.add_argument("--cols", type=int, default=0, help="Spalten (Standard: Wurzel der Anzahl)")
    q.add_argument("--gap", type=int, default=0, help="Abstand in Pixeln")
    q.add_argument("--taskbar", type=int, default=30, help="unten freilassen (Taskleiste)")
    p.set_defaults(fn=cmd_win)

    p = sub.add_parser("updates", help="installierte Hotfixes/Updates, SP-Stand, POSReady")
    p.add_argument("--grep", help="Filter (Teilstring, ohne Groß/Klein)")
    p.add_argument("--json", action="store_true")
    p.set_defaults(fn=cmd_updates)

    p = sub.add_parser("programs", help="installierte Programme (ohne Updates)")
    p.add_argument("--all", action="store_true", help="auch Updates und Systemkomponenten")
    p.add_argument("--grep", help="Filter (Name, Hersteller, Version)")
    p.add_argument("--json", action="store_true")
    p.set_defaults(fn=cmd_programs)

    p = sub.add_parser("sysinfo", help="Windows, CPU, RAM, Laufwerke, IE, DirectX, .NET")
    p.add_argument("--json", action="store_true")
    p.set_defaults(fn=cmd_sysinfo)

    p = sub.add_parser("temps", help="Temperaturen: ACPI, SMART, NVIDIA, HWiNFO, SpeedFan (xpserver.exe)")
    p.add_argument("--source", action="append", metavar="QUELLE",
                   help="nur diese Quelle(n), kommagetrennt oder mehrfach: " + ", ".join(TEMP_SOURCES))
    p.add_argument("--json", action="store_true")
    p.set_defaults(fn=cmd_temps)

    p = sub.add_parser("fps", help="FPS des laufenden Spiels live anzeigen (FPS-Anzeige von xpserver, ab v25)")
    p.add_argument("--once", action="store_true", help="nur einmal abfragen")
    p.add_argument("--json", action="store_true")
    p.set_defaults(fn=cmd_fps)

    p = sub.add_parser("uxtheme", help="uxtheme.dll: Signaturprüfung für Visual Styles abschalten (XP SP3, Server v26)")
    p.add_argument("action", nargs="?", default="status", choices=["status", "patch", "restore"],
                   help="status (nur lesen, Standard), patch (Original sichern, patchen, wirksam nach Neustart), restore (Original zurück)")
    p.add_argument("--json", action="store_true")
    p.set_defaults(fn=cmd_uxtheme)

    p = sub.add_parser("visualstyle", help="Visual Style (.msstyles) anwenden, ohne Abmelden (Server v27)")
    p.add_argument("action", nargs="?", default="status", choices=["status", "apply", "restore-previous", "classic"],
                   help="status (nur lesen, Standard), apply PFAD, restore-previous (Stand vor dem letzten Anwenden), classic (Visual Styles aus)")
    p.add_argument("path", nargs="?", help="apply: Pfad der .msstyles auf dem XP-Rechner")
    p.add_argument("--color", default="NormalColor", help="Farbschema (Standard NormalColor)")
    p.add_argument("--size", default="NormalSize", help="Größe (Standard NormalSize)")
    p.add_argument("--json", action="store_true")
    p.set_defaults(fn=cmd_visualstyle)

    p = sub.add_parser("saves", help="Spielstände und Profile lesen und ändern (pro Spiel und Exe-Version)")
    p.add_argument("game", nargs="?", help="Spiel-Id (z. B. nfsu), 'formats', 'backup', 'restore' oder 'target'; ohne: Übersicht")
    p.add_argument("action", nargs="?", help="show, set, repair, backup (oder direkt ein Profilname)")
    p.add_argument("profile", nargs="?")
    p.add_argument("assign", nargs="*", metavar="FELD=WERT")
    p.add_argument("--json", action="store_true")
    p.add_argument("--dry-run", action="store_true", help="nur zeigen, was sich ändern würde")
    p.add_argument("--force", action="store_true",
                   help="auch schreiben, wenn das Spiel läuft (Hauptmenü, Profil nicht geladen); "
                        "Spiele, die ihre Dateien selbst neu schreiben (NFSU), lehnen das ab")
    p.add_argument("--to", metavar="ORDNER",
                   help="backup/restore: anderer Zielordner auf dem XP-Rechner nur für diesen Lauf (muss es geben)")
    p.add_argument("--list", action="store_true", help="backup: nur zeigen, welche Spiele und Ordner gesichert würden")
    p.add_argument("--no-dialog", action="store_true", help="backup: kein Fortschrittsfenster auf dem XP-Rechner")
    p.set_defaults(fn=cmd_saves)

    p = sub.add_parser("reg", help="Registry-Schlüssel lesen (nur lesen)")
    p.add_argument("key", help=r"z.B. HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion")
    p.add_argument("--values", action="store_true", help="Werte auch bei Unterschlüsseln (mit --recurse)")
    p.add_argument("--recurse", type=int, default=0, help="Tiefe der Unterschlüssel (max 8)")
    p.add_argument("--json", action="store_true")
    p.set_defaults(fn=cmd_reg)

    p = sub.add_parser("settings", help="kuratierte Einstellungen (Explorer, Design, Region, Konten, Ruhe, Netz, Tuning)")
    p.add_argument("--only", help="Abschnitte: explorer,design,region,users,quiet,network,gaming,hardware")
    p.add_argument("--paths", action="store_true", help="Registry-Pfad je Eintrag")
    p.add_argument("--json", action="store_true")
    p.set_defaults(fn=cmd_settings)

    p = sub.add_parser("productkey", help="XP-Produktschlüssel in eine Datei schreiben (nicht ins Terminal)")
    p.add_argument("--out", required=True, help="Zieldatei (chmod 600)")
    p.set_defaults(fn=cmd_productkey)

    p = sub.add_parser("update", help="Server auf dem XP durch die neue Version ersetzen und neu starten")
    p.add_argument("--file", help="andere Server-Datei (Standard: server/dist/xpserver.exe bzw. server/bin/Release/net35)")
    p.add_argument("--force", action="store_true", help="auch senden, wenn die Prüfsumme gleich ist")
    p.set_defaults(fn=cmd_update)

    p = sub.add_parser("migrate", help="alten Python-Server auf dem XP durch xpserver.exe (.NET) ersetzen")
    p.add_argument("--file", help="xpserver.exe (Standard: server/dist bzw. server/bin/Release/net35)")
    p.add_argument("--allow", help="erlaubtes Netz für xpserver.json, falls keine existiert (Standard: eigenes /24)")
    p.add_argument("--no-autostart", action="store_true", help="Autostart nicht anfassen")
    p.set_defaults(fn=cmd_migrate)

    p = sub.add_parser("lock", help="usagi für dich belegen, bevor du ein Spiel startest (Exit 5: belegt)")
    p.add_argument("owner", nargs="?", help="dein Name, z. B. der Agent-Name private-xp-gamefixes")
    p.add_argument("--minutes", type=float, default=60, help="läuft danach ab und darf übernommen werden")
    p.add_argument("--reason", help="wofür, steht im Tray-Menü des XP (Server v38)")
    p.add_argument("--status", action="store_true", help="nur zeigen, wer usagi hat")
    p.set_defaults(fn=cmd_lock)

    p = sub.add_parser("unlock", help="usagi wieder freigeben")
    p.add_argument("owner")
    p.add_argument("--force", action="store_true", help="auch fremde oder kaputte Sperre entfernen")
    p.set_defaults(fn=cmd_unlock)

    for p in sub.choices.values():
        _accept_json(p)
    return clihelp.finish(ap)


def check_args(ap, args):
    """What argparse cannot check by itself."""
    bad_usage = clihelp.subparsers(ap)[args.cmd][0].error
    if args.cmd == "run" and not args.command:
        bad_usage("run braucht einen Befehl")
    if args.cmd == "wait":
        if all(getattr(args, k) is None for k in WAIT_CONDITIONS):
            bad_usage("wait braucht eine Bedingung, z. B. --window REGEX")
        if (args.log is None) != (args.grep is None):
            bad_usage("--log und --grep gehören zusammen")
        if args.stable is not None and args.file is None:
            bad_usage("--stable gehört zu --file")
    if args.cmd == "job" and bool(args.id) == args.list:
        bad_usage("job braucht eine Job-Nummer oder --list")


def parse_step(ap, args, n, text):
    """One step of do, checked before the first one runs."""
    try:
        words = split_step(text)
    except ValueError:
        ap.error(f"Schritt {n}: Anführungszeichen nicht geschlossen: {text}")
    if not words or words[0].startswith("-") or words[0] == "do":
        ap.error(f"Schritt {n}: Befehl erwartet: {text!r}")
    try:
        step = ap.parse_args(words)
        if "offline" in step:
            ap.error(f"{step.cmd} geht nicht als Schritt")
        check_args(ap, step)
    except SystemExit:
        print(f"do: Schritt {n}, nichts ausgeführt: {text}", file=sys.stderr)
        raise
    step.host, step.port, step.raw = args.host, args.port, step.raw or args.raw
    if step.cmd == "fps":
        step.once = True
    return text, step


def parse_args(args):
    ap = build_parser()
    args.raw = False
    try:
        ap.parse_args(namespace=args)
    except Abort:
        args.raw = True
        raise
    if "offline" in args:       # help, completion, machines: no XP machine needed, init: connects by itself
        return
    choose_machine(args)
    if not args.host:
        ap.error("kein Host: -m NAME (siehe init, machines), --host oder XPCTL_HOST setzen." + last_host())
    check_args(ap, args)
    if args.cmd == "do":
        args.steps = [parse_step(ap, args, n, text) for n, text in enumerate(args.steps, 1)]


def _main(args) -> int:
    with open_connection(args.host, args.port, load_key()) as sock:
        rc = args.fn(sock, args) if args.cmd == "do" or not args.raw else run_command(sock, args)[0]
        try:
            send_json(sock, {"op": "bye"})
        except Abort:
            pass
        return rc


if __name__ == "__main__":
    sys.exit(main())
