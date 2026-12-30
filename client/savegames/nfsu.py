"""Need for Speed: Underground (PC, 2003).

Dateien in ``<Common AppData>\\NFS Underground`` (XP: ``C:\\Documents and Settings\\All Users\\
Application Data\\NFS Underground``):

- ``Profiles.usr``: Profilliste. 4 Byte Anzahl, dann je Profil 32 Byte, Name bis zum ersten NUL.
  Die Bytes nach dem Namen sind Speicherreste, sie werden unverändert durchgereicht.
- ``<Name>.cfg``: Grafik und Ton, Text ``SCHLÜSSEL: Wert`` mit CRLF, danach eine Zeile mit der
  Tastenbelegung des Eingabegeräts (wird nicht gedeutet).
- ``<Name>.opt``: Optionen, 749 Byte. Name ab Byte 8, Adler-32 über Byte 4 bis Ende-4, am Ende
  als uint32 little endian.
- ``<Name>0.ugd``, ``<Name>_autosave.ugd``: Karriere, 63123 Byte. Kopfname ab Byte 4, Adler-32 über
  Byte 47 bis Ende-4, am Ende als uint32 little endian.
- ``<Name>0.pro``: Online-Profil mit Zugangsdaten. Wird nie angezeigt.

Geprüft an zwei Profilen einer deutschen Retail-Installation mit ``Speed.exe`` vom 15.01.2004.
Die Prüfsummen stimmen für alle fünf Binärdateien. Eine von hier geschriebene ``.cfg`` lädt das
Spiel (geprüft mit LIGHTSTREAKS). Dass es eine reparierte ``.opt``/``.ugd`` annimmt, ist noch nicht
geprüft.
"""
from __future__ import annotations

import re
import struct

from lang import N_, T

from .core import Field, Game, OpaqueFile, Profile, Remote, SaveError, SaveFile, adler32, join

SHELL_FOLDERS = r"HKLM\Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders"


# --------------------------------------------------------------------------- Dateiformate

# Schlüssel der .cfg: Beschriftung, bekannte Werte. Nur die Bedeutungen mit verified=True
# sind im Spiel gesehen, der Rest ist Rohwert.
CFG_KEYS = {
    "BPP": (N_("color depth (bits)"), {}),
    "RES": (N_("resolution (index)"), {4: "1280x1024"}),
    "PERFORMANCE": (N_("performance level"), {}),
    "ENVMAP": (N_("environment reflection, cars"), {}),
    "WORLDENVMAP": (N_("environment reflection, world"), {}),
    "SHADOW": (N_("shadows"), {}),
    "HEADLIGHTS": (N_("headlights"), {}),
    "CARLIGHTING": (N_("car lighting"), {}),
    "DAMAGE": (N_("damage visible"), {}),
    "CROWD": (N_("crowd"), {}),
    "ROADREFLECTION": (N_("road reflection"), {}),
    "FOG": (N_("fog"), {}),
    "MOTIONBLUR": (N_("motion blur"), {}),
    "LIGHTSTREAKS": (N_("light streaks"), {}),
    "LIGHTGLOW": (N_("light glow"), {}),
    "ANIMATEDTEXTURE": (N_("animated textures"), {}),
    "PARTICLESYSTEMS": (N_("particles"), {}),
    "DEPTHOFFIELD": (N_("depth of field"), {}),
    "WORLDLOD": (N_("level of detail, world"), {}),
    "CARLOD": (N_("level of detail, cars"), {}),
    "SOUNDPERF": (N_("sound quality"), {}),
    "SOUNDENABLE": (N_("sound on"), {}),
}
# Mit set geändert, Spiel geladen, Wirkung im Spiel gesehen (2026-11-23).
CFG_VERIFIED = {"LIGHTSTREAKS"}
_CFG_LINE = re.compile(rb"^([A-Za-z]+): (-?\d+)$")


class NfsuCfg(SaveFile):
    """``<Name>.cfg``: Zeilen ``SCHLÜSSEL: Zahl``. Andere Zeilen (Tastenbelegung, Leerzeilen) bleiben
    Byte für Byte erhalten, ebenso Reihenfolge, Schreibweise und Zeilenenden."""

    kind = "cfg"
    label = N_("graphics and sound")

    def parse(self, data: bytes) -> None:
        self.lines = data.split(b"\r\n")

    def serialize(self) -> bytes:
        return b"\r\n".join(self.lines)

    def _items(self):
        for i, ln in enumerate(self.lines):
            m = _CFG_LINE.match(ln)
            if m:
                yield i, m.group(1).decode("ascii"), int(m.group(2))

    def fields(self) -> list[Field]:
        out = []
        for _, k, v in self._items():
            label, choices = CFG_KEYS.get(k.upper(), (k, {}))
            out.append(Field(k, label, v, "int", writable=True, verified=k.upper() in CFG_VERIFIED, choices=choices))
        return out

    def set(self, key: str, value: str) -> None:
        try:
            v = int(value)
        except ValueError:
            raise SaveError(T("{}: expected a number, not {!r}", key, value))
        for i, k, _ in self._items():
            if k.lower() == key.lower():
                self.lines[i] = f"{k}: {v}".encode("ascii")
                return
        raise SaveError(T("{}: no key {}", self.name, key))


class _Adler(SaveFile):
    """Binärdatei mit Name im Kopf und Adler-32 am Ende über ``[start, Ende-4)``."""

    start = 0
    name_at = 0
    size = 0

    def parse(self, data: bytes) -> None:
        if len(data) < self.start + 4:
            raise SaveError(T("{}: too short ({} bytes)", self.path, len(data)))
        self.data = bytearray(data)

    def serialize(self) -> bytes:
        return bytes(self.data)

    @property
    def stored(self) -> int:
        return struct.unpack_from("<I", self.data, len(self.data) - 4)[0]

    @property
    def computed(self) -> int:
        return adler32(bytes(self.data[self.start:-4]))

    def head_name(self) -> str:
        raw = bytes(self.data[self.name_at:self.name_at + 16])
        return raw.split(b"\0", 1)[0].decode("latin-1")

    def fields(self) -> list[Field]:
        ok = self.stored == self.computed
        return [
            Field("name", N_("name in the header"), self.head_name(), "text"),
            Field("checksum", N_("checksum (Adler-32)"), self.stored, "checksum", verified=True,
                  note=T("correct") if ok else T("wrong, 0x{:08x} would be right", self.computed)),
        ]

    def problems(self) -> list[str]:
        out = []
        if self.size and len(self.data) != self.size:
            out.append(T("size {} instead of {} bytes", len(self.data), self.size))
        if self.stored != self.computed:
            out.append(T("checksum 0x{:08x}, 0x{:08x} would be right", self.stored, self.computed))
        return out

    def repair(self) -> bool:
        if self.stored == self.computed:
            return False
        struct.pack_into("<I", self.data, len(self.data) - 4, self.computed)
        return True


class NfsuOpt(_Adler):
    kind = "opt"
    label = N_("options")
    start, name_at, size = 4, 8, 749


class NfsuUgd(_Adler):
    kind = "ugd"
    label = N_("career")
    start, name_at, size = 47, 4, 63123


class NfsuAutosave(NfsuUgd):
    kind = "autosave"
    label = N_("career (autosave)")


class NfsuOnline(OpaqueFile):
    kind = "online"
    label = N_("online profile (login data, not shown)")
    sensitive = True


class NfsuProfiles(SaveFile):
    """``Profiles.usr``: uint32 Anzahl, dann je 32 Byte pro Profil."""

    kind = "usr"
    label = N_("list of profiles")
    REC = 32

    def parse(self, data: bytes) -> None:
        self.data = bytes(data)
        n = struct.unpack_from("<I", data, 0)[0] if len(data) >= 4 else 0
        self.names = []
        for i in range(n):
            rec = data[4 + i * self.REC: 4 + (i + 1) * self.REC]
            if len(rec) < self.REC:
                break
            self.names.append(rec.split(b"\0", 1)[0].decode("latin-1"))

    def serialize(self) -> bytes:
        return self.data

    def fields(self) -> list[Field]:
        return [Field("profiles", N_("profiles"), ", ".join(self.names), "text")]

    def problems(self) -> list[str]:
        n = struct.unpack_from("<I", self.data, 0)[0] if len(self.data) >= 4 else 0
        want = 4 + n * self.REC
        return [] if len(self.data) == want else [T("size {} instead of {} bytes for {} profiles", len(self.data), want, n)]


# --------------------------------------------------------------------------- Spiel

class NfsUnderground(Game):
    """Alle Versionen. Ohne bekannte Exe nur lesen."""

    id = "nfsu"
    title = "Need for Speed: Underground"
    exe = "Speed.exe"
    force_ok = False
    force_refusal = (N_("the game writes .cfg, .opt and Profiles.usr anew from memory when the profile changes and when it ends, and overwrites the change (seen 2026-11-23)."))
    notes = [
        N_("A crash while loading a profile once came from a graphics setting in the .cfg (suspects on a GeForce 7800 GTX: RES 3, ENVMAP 3 or MOTIONBLUR 1; LIGHTSTREAKS 1 is ruled out). Test: take over the values of a fresh profile."),
        N_("Writing only while the game is not running, --force is refused (the game overwrites the files itself)."),
    ]

    @classmethod
    def locate(cls, remote: Remote) -> str | None:
        for key in (r"HKLM\Software\EA GAMES\NFS Underground", r"HKLM\Software\Electronic Arts\EA GAMES\NFS Underground"):
            d = remote.reg(key, "Install Dir")
            if d:
                return d.rstrip("\\")
        return None

    def save_dir(self) -> str:
        base = self.remote.reg(SHELL_FOLDERS, "Common AppData")
        if not base:
            raise SaveError(T("Common AppData is not in the registry"))
        return join(base, "NFS Underground")

    def _listing(self) -> dict[str, str]:
        return {e.name.lower(): e.name for e in self.remote.files(self.save_dir())}

    def profiles(self) -> list[str]:
        files = self._listing()
        if "profiles.usr" in files:
            usr = NfsuProfiles(join(self.save_dir(), files["profiles.usr"]),
                               self.remote.read(join(self.save_dir(), files["profiles.usr"])))
            names = list(usr.names)
        else:
            names = []
        # Profile mit .cfg, die (noch) nicht in der Liste stehen, auch zeigen
        for low, real in files.items():
            if low.endswith(".cfg"):
                n = real[:-4]
                if n.lower() not in (x.lower() for x in names):
                    names.append(n)
        return names

    FILES = (
        ("{n}.cfg", NfsuCfg),
        ("{n}.opt", NfsuOpt),
        ("{n}0.ugd", NfsuUgd),
        ("{n}_autosave.ugd", NfsuAutosave),
        ("{n}0.pro", NfsuOnline),
    )

    def load(self, name: str) -> Profile:
        files = self._listing()
        out = []
        real_name = None
        for pattern, cls in self.FILES:
            want = pattern.format(n=name).lower()
            if want in files:
                p = join(self.save_dir(), files[want])
                out.append(cls(p, self.remote.read(p)))
                real_name = real_name or files[want][:len(name)]
        if not out:
            raise SaveError(T("no profile {}. Available: ", name) + ", ".join(self.profiles()))
        return Profile(real_name or name, out)


class NfsUnderground_20040115(NfsUnderground):
    """Speed.exe vom 15.01.2004, 4.057.802 Byte (deutsche Retail-Fassung, vermutlich Patch 1.4;
    die Patchnummer ist nicht belegt, deshalb trägt die Klasse das Exe-Datum)."""

    version = "Speed.exe 15.01.2004"
    exe_md5 = frozenset({"95a0cba2466306469a33171e34995d05"})
