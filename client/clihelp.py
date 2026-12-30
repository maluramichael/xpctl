"""Help texts, "did you mean" and shell completion for xpctl.py.

The options live in xpctl.build_parser(). Here is only what argparse cannot know: the group, the short line for the
overview and two examples per command. client/tests/test_help.py fails if a new command has no entry in GROUPS.
"""
from __future__ import annotations

import argparse
import difflib
import shlex
import shutil
import sys
import textwrap

PROG = "xpctl.py"
WIDTH, SHORT = 100, 33     # columns of the overview, room for one short line

# group: {command: (short line, example, example)}
GROUPS = {
    "basics": {
        "init": ("Rechner mit Namen speichern", "init usagi 192.168.1.50", "init usagi 192.168.1.50 --shots ~/shots"),
        "machines": ("gespeicherte Rechner", "machines", "machines --json"),
        "ping": ("Verbindung und Server prüfen", "-m usagi ping", "--host 192.168.1.50 ping"),
        "run": ("Shell-Befehl, Ausgabe, Exit-Code", r"run 'dir D:\'", r"run --timeout 300 'D:\tools\pack.bat'"),
        "start": ("Programm starten, gibt Job-Nummer", r"start 'D:\Game\game.exe' -window",
                  r"start --cwd 'D:\Data' 'D:\Game\game.exe'"),
        "job": ("Zustand und Ausgabe eines Jobs", "job j3 --tail 50", "job j3 --kill"),
        "wait": ("auf Fenster, Datei, Log warten", "wait --window Setup --timeout 120",
                 r"wait --log 'D:\Game\game.log' --grep 'level loaded'"),
        "do": ("mehrere Befehle, eine Verbindung", "do ui \"press --label 'Weiter >'\" 'wait --window Fertig' shot",
               "do --keep-going ps 'kill game.exe' ui"),
        "trial": ("Build testen, Belege holen", "trial trial.json", r"trial --build bin --remote 'C:\Games\X-trial' --exe x.exe --shot 5"),
        "compare": ("Original neben Rebuild", "compare trial.json", "compare trial.json --out ~/trials --json"),
        "crash": ("warum ein Programm starb", "crash --exe game.exe", "crash --since 2h --get dumps"),
        "lock": ("Rechner für dich belegen", "lock mein-name --minutes 30", "lock --status"),
        "unlock": ("Rechner wieder freigeben", "unlock mein-name", "unlock mein-name --force"),
        "help": ("Hilfe zu Befehl, Gruppe, agents", "help agents", "help lnk make"),
        "completion": ("Tab-Vervollständigung zsh, bash", "completion zsh", "completion bash"),
    },
    "files": {
        "ls": ("Dateien mit Größe und Datum", r"ls 'D:\Games'", r"ls 'D:\Games' -r 2 -p '*.exe' '*.iso'"),
        "cat": ("Textdatei lesen und filtern", r"cat 'C:\boot.ini'", r"cat 'D:\Game\game.log' -g error --tail 20"),
        "put": ("eine Datei auf den XP", r"put setup.exe 'D:\Temp\'", r"put setup.exe 'D:\Neu\' --mkdir"),
        "get": ("eine Datei vom XP", r"get 'D:\Temp\install.log' .", r"get 'C:\boot.ini' boot.ini"),
        "sync": ("Ordner auf den XP, nur Neues", r"sync build 'D:\Games\X' --dry-run",
                 r"sync build 'D:\Games\X' --delete --exclude '*.pdb'"),
        "fetch": ("Ordner vom XP, nur Neues", r"fetch 'D:\Games\X\logs' logs", r"fetch 'D:\Games\X' x --exclude '*.exe'"),
        "copy": ("auf dem XP kopieren", r"copy 'D:\a.iso' 'E:\Images\' --verify", r"copy 'E:\' 'D:\Games\X' --force"),
        "rm": ("auf dem XP löschen", r"rm 'D:\Temp\setup.exe'", r"rm 'D:\Temp\alt' -r"),
        "hash": ("md5 oder sha1", r"hash 'D:\Game\game.exe'", r"hash 'D:\a.iso' 'D:\b.iso' --sha1"),
        "ps": ("Prozesse", "ps", "ps game --cmdline"),
        "kill": ("Prozesse beenden", "kill game.exe", "kill 1234 --tree"),
        "ini": ("Wert in INI oder CONF", r"ini output 'D:\X\dosbox.conf' -s sdl",
                r"ini output 'D:\X\dosbox.conf' -s sdl -v opengl"),
    },
    "windows": {
        "ui": ("Fenster als Text, zuerst nehmen", "ui", "ui --hwnd 0x1a2b"),
        "shot": ("Bild, wenn Text nicht reicht", "shot --out bild.png", "shot --game --jpeg 90"),
        "press": ("Button auslösen", "press --label 'Weiter >' --window Setup", "press 0x1a2b"),
        "click": ("Mausklick", "click 540 572", "click 540 572 --double"),
        "type": ("Text ins Fenster mit Fokus", "type 'Hallo Welt'", "type 1234"),
        "key": ("Tasten", "key ENTER", "key ALT+F4 ENTER"),
        "settext": ("Text in ein Eingabefeld", r"settext 0x1a2c 'D:\Games\X'", "settext 0x1a2c ''"),
        "focus": ("Fenster nach vorne", "focus 0x1a2b", "focus 6699"),
        "close": ("Fenster schließen", "close 0x1a2b", "close 6699"),
        "win": ("Fenster verschieben, anordnen", "win move 0x1a2b 0 0 800 600", "win tile Explorer --cols 2"),
    },
    "discs": {
        "disc": ("Label und Kopierschutz der CD", "disc", "disc E:"),
        "mount": ("Image einhängen", r"mount 'D:\Images\Spiel.mds'", r"mount 'D:\Images\Spiel.iso' --drive G:"),
        "unmount": ("Alcohol-Laufwerk leeren", "unmount", "unmount --drive G:"),
        "eject": ("CD auswerfen", "eject", "eject --drive E:"),
        "vol": ("Label der Laufwerke", "vol", "vol E: G:"),
        "toc": ("Spuren der CD", "toc", "toc --drive E:"),
        "ripiso": ("CD als ISO lesen", r"ripiso 'D:\Images\Spiel.iso'", r"ripiso 'D:\Images\Spiel.iso' --drive E:"),
        "ripcd": ("CD mit Audiospuren lesen", r"ripcd 'D:\Rips\Spiel' Spiel", r"ripcd 'D:\Rips\Spiel' Spiel --drive F:"),
        "pesec": ("PE-Sektionen, SafeDisc, SecuROM", r"pesec 'D:\Game\game.exe'", r"pesec 'E:\setup.exe' 'E:\game.exe'"),
    },
    "games": {
        "games": ("Spiele-Icons mit Exe-Version", "games", "games Diablo --json diablo.json"),
        "gamecheck": ("welche Spiele sind veraltet", "gamecheck", "gamecheck --alle --json"),
        "install": ("Installer still ausführen", r"install 'D:\setup.exe' 'D:\Games\X'", r"install --detect 'D:\setup.exe' x"),
        "uninstall": ("Programm deinstallieren", "uninstall Diablo", "uninstall Diablo --run"),
        "lnk": ("Verknüpfungen", "lnk show Diablo", r"lnk make Spiel 'D:\Games\X\game.exe' --args=-window"),
        "desk": ("Desktop-Gruppen", "desk list", "desk move Diablo Rollenspiele"),
        "deskpos": ("Desktop-Icons verschieben", "deskpos list", "deskpos grid Diablo 0 -1"),
        "fps": ("FPS des laufenden Spiels", "fps", "fps --once --json"),
        "nv": ("NVIDIA-3D-Einstellungen", "nv", "nv vsync on"),
    },
    "saves": {
        "saves": ("Spielstände ändern und sichern", "saves nfsu show Player", "saves backup nfsu d2"),
    },
    "system": {
        "sysinfo": ("Windows, CPU, RAM, Laufwerke", "sysinfo", "sysinfo --json"),
        "programs": ("installierte Programme", "programs", "programs --grep nvidia"),
        "updates": ("installierte Updates", "updates", "updates --grep .NET"),
        "settings": ("wichtige Einstellungen", "settings", "settings --only region,users --paths"),
        "reg": ("Registry lesen", r"reg 'HKCU\Control Panel\Mouse'", r"reg 'HKLM\SOFTWARE\GOG.com' --recurse 2 --values"),
        "ver": ("Version einer Exe oder DLL", r"ver 'D:\Game\game.exe'", r"ver 'C:\WINDOWS\system32\d3d9.dll'"),
        "temps": ("Temperaturen", "temps", "temps --source hwinfo --json"),
        "driver": ("Geräte und Treiber", "driver list nvidia", r"driver install 'D:\Treiber\nv4.inf'"),
        "setupapi": ("letzte Treiberinstallationen", "setupapi", "setupapi -g nvidia --last 2"),
        "uxtheme": ("fremde Visual Styles erlauben", "uxtheme status", "uxtheme patch"),
        "visualstyle": ("Visual Style anwenden", "visualstyle status", r"visualstyle apply 'C:\styles\My.msstyles'"),
        "productkey": ("XP-Schlüssel in eine Datei", "productkey --out key.txt", "productkey --out ~/xp-key.txt"),
    },
    "server": {
        "bench": ("Dauer und MB/s messen", "bench", "bench --mb 1 10 --json"),
        "update": ("xpserver.exe erneuern", "update", "update --file xpserver.exe --force"),
        "migrate": ("alten Python-Server ersetzen", "migrate", "migrate --allow 192.168.1.0/24"),
    },
}

AGENTS = r"""xpctl für Agenten

Zuerst Text, dann Bild
  xpctl.py ui                           Fenster und Controls, jede Zeile mit Klickpunkt @x,y
  xpctl.py press --label 'Weiter >'     Button per Beschriftung, zeigt danach den nächsten Dialog
  xpctl.py shot                         nur wenn ui keine Controls zeigt oder das Bild selbst zählt
  Statt run mit dir, type, tasklist, taskkill, xcopy, del: ls, cat, ps, kill, copy, rm.

Mehrere Befehle in einem Aufruf, Antwort als JSON
  xpctl.py do ui 'press --label OK' shot   eine Verbindung, hält beim ersten Fehler an (--keep-going: nicht)
  xpctl.py ps --json                       Antwort als eine Zeile, Fehler mit festem "code". Für alle Befehle
                                           gleich, wenn --json vor dem Befehl steht

Welcher Rechner
  -m NAME vor dem Befehl oder XPCTL_MACHINE=NAME, die Namen zeigt machines. Adresse und Passwort nie in Skripte kopieren.

Warten statt pollen
  Nie ui, ps oder sleep in einer Schleife. Ein Aufruf blockiert, bis es so weit ist (Exit 0, 124 = Zeitlimit):
  xpctl.py start 'D:\Game\game.exe'                          gibt die Job-Nummer aus, z. B. j3
  xpctl.py wait --window Game --exit j3 --timeout 120        die erste Bedingung, die zutrifft
  xpctl.py wait --log 'D:\Game\game.log' --grep 'loaded'     alte Logs vorher löschen, auch alte Zeilen zählen
  xpctl.py job j3                                            Zustand, Exit-Code, Ausgabe; --kill beendet alles
  xpctl.py crash --exe game.exe                              nach einem Absturz: Ausnahme, Modul, fehlende DLLs
  start statt run --detach: nur start behält Exit-Code und Ausgabe.

Sperre, der Rechner ist geteilt
  xpctl.py lock NAME --minutes 30       vor jedem Spielstart, langen Test, update. Exit 5: belegt, später wieder
  xpctl.py lock --status                wer hat ihn, bis wann
  xpctl.py unlock NAME                  sofort, wenn du fertig bist
  Nur lesen (ping, ui, shot, ls, reg) geht ohne Sperre. Eine abgelaufene darfst du übernehmen,
  eine fremde gültige nie mit --force lösen. "am XP zurückgenommen": dort sitzt jemand, später wieder.

Dateien
  xpctl.py sync build 'D:\Games\X'      ganzer Ordner, nur was sich geändert hat (zurück: fetch)
  XP-Pfade in einfache Anführungszeichen, sonst frisst die Shell die \.
  Spiel vor sync beenden, eine laufende Exe lässt sich nicht überschreiben.

Exit-Codes
  0 ok, 1 fehlgeschlagen, 2 Aufruf falsch, 3 nicht erreichbar, 4 Passwort, 5 belegt, 124 Zeitlimit
  run reicht den Code des Befehls durch. Nach 3 und 124 kann der Befehl trotzdem gelaufen sein.
"""


def entry(name):
    return next((cmds[name] for cmds in GROUPS.values() if name in cmds), None)


def suggest(word, known):
    hit = difflib.get_close_matches(word.lower(), list(known), 3, 0.5)
    return f" Meintest du {' oder '.join(hit)}?" if hit else ""


class Formatter(argparse.HelpFormatter):
    """Wraps texts as usual, but leaves the examples alone."""

    def _fill_text(self, text, width, indent):
        return text if text.startswith("Beispiele:") else super()._fill_text(text, width, indent)


class Parser(argparse.ArgumentParser):
    root = None     # the main parser, set by finish()

    def __init__(self, **kw):
        kw.setdefault("formatter_class", Formatter)
        super().__init__(**kw)

    def format_help(self):
        return overview(self) if self is Parser.root else super().format_help()

    def _check_value(self, action, value):
        if action.choices is None or value in action.choices:
            return
        known = [str(c) for c in action.choices]
        rest = f" Alle Befehle: {PROG} --help" if self is Parser.root else f" Möglich: {', '.join(known)}"
        raise argparse.ArgumentError(action, f"'{value}' gibt es nicht.{suggest(str(value), known)}{rest}")

    def parse_known_args(self, args=None, namespace=None):
        ns, rest = super().parse_known_args(args, namespace)
        if rest and self is not Parser.root:    # report it here, where the usage and the options fit the command
            flag = rest[0].split("=")[0]
            hint = ""
            if flag in Parser.root._option_string_actions:
                hint = f" {flag} gehört vor den Befehl: {PROG} {flag} ..."
            elif flag.startswith("-"):
                hint = suggest(flag, [o for o in self._option_string_actions if o.startswith("--")])
            self.error(f"unbekannt: {' '.join(rest)}.{hint}")
        return ns, rest


def subparsers(parser):
    """name -> (parser, description) of the sub commands."""
    for a in parser._actions:
        if isinstance(a, argparse._SubParsersAction):
            text = {c.dest: c.help or "" for c in a._choices_actions}
            return {n: (p, text.get(n, "")) for n, p in a.choices.items()}
    return {}


def finish(ap):
    """Fills in the descriptions and examples after all commands are defined."""
    Parser.root = ap
    for name, (p, text) in subparsers(ap).items():
        p.description = text
        e = entry(name)
        if e:
            p.epilog = "Beispiele:\n" + "\n".join(f"  {PROG} {x}" for x in e[1:])
        for q, about in subparsers(p).values():
            q.description = about
        if name == "help":
            next(a for a in p._actions if a.dest == "topic").topics = topics(ap)      # for the completion, help_text() checks them itself
    return ap


def overview(ap, width=None):
    """All commands with one line each, two columns. A narrow terminal gets only the names."""
    if width is None:
        width = shutil.get_terminal_size().columns if sys.stdout.isatty() else WIDTH
    cmds = subparsers(ap)
    groups = {g: {n: e[0] for n, e in c.items() if n in cmds} for g, c in GROUPS.items()}
    new = {n: textwrap.shorten(t, SHORT, placeholder="…") for n, (_, t) in cmds.items() if entry(n) is None}
    if new:
        groups["new"] = new
    out = [f"{PROG} [-m NAME | --host IP] [--port N] [--read-timeout SEK] [--json] BEFEHL ...  NAME: siehe init"]
    for g, c in groups.items():
        if width < WIDTH:
            out += textwrap.wrap(" ".join(c), max(width, 40), initial_indent=f"{g:<8}", subsequent_indent=" " * 8)
            continue
        cells = [f"{n:<12}{t:<{SHORT}}" for n, t in c.items()]
        half = (len(cells) + 1) // 2
        for i in range(half):
            out.append(f"{g if i == 0 else '':<8}{' '.join(cells[i::half])}".rstrip())
    out.append("Mehr: BEFEHL --help (Optionen, Beispiele), help GRUPPE, help agents (eine Seite für Agenten)")
    return "\n".join(out) + "\n"


def topics(ap):
    return ["agents", *subparsers(ap), *(g for g in GROUPS if g not in subparsers(ap))]


def help_text(ap, words):
    """Text for `help [agents | GROUP | COMMAND [ACTION]]`, exits with a usage error for anything else."""
    if not words:
        return ap.format_help()
    cmds = subparsers(ap)
    if words == ["agents"]:
        return AGENTS
    if len(words) == 1 and words[0] in GROUPS and words[0] not in cmds:
        return "\n".join(f"{n:<12}{e[0]}" for n, e in GROUPS[words[0]].items()) + "\n"
    p, known = ap, topics(ap)
    for w in words:
        if w not in known:
            ap.error(f"keine Hilfe zu '{w}'.{suggest(w, known)}")
        p = subparsers(p)[w][0] if w in subparsers(p) else ap.error(f"keine Hilfe zu '{' '.join(words)}'.")
        known = list(subparsers(p))
    return p.format_help()


# Completion: one shell function computes the candidates from the words before the cursor, zsh and bash only differ in
# how they show them. Its tables are written from the parser, so pressing Tab starts no Python.
CORE = r"""_xpctl_candidates() {  # current word, words before it -> lines "word<Tab>description", nothing = file names
  local cur="$1" p="" n=0 skip="" w
  shift
  for w in "$@"; do
    if [ -n "$skip" ]; then skip=""; continue; fi
    case "$p:$n" in @REST@) return;; esac
    case "$p $w" in @VALUE@) skip="$w"; continue;; esac
    case "$w" in -*) continue;; esac
    case "$p:$w" in
      @PATHS@) p="${p:+$p }$w"; n=0;;
      *) n=$((n+1));;
    esac
  done
  if [ -n "$skip" ]; then
    case "$p $skip" in
@OPTVALUES@
    esac
    return
  fi
  case "$p:$n" in @REST@) return;; esac
  case "$cur" in
    -*) case "$p" in
@FLAGS@
      esac;;
    *) case "$p:$n" in
@WORDS@
      esac;;
  esac
}
"""

SHELLS = {
    "zsh": r"""#compdef xpctl.py xpctl
# source <(xpctl.py completion zsh), or save it as _xpctl in a folder of $fpath
@CORE@
_xpctl() {
  local line
  local -a items
  for line in "${(@f)$(_xpctl_candidates "${words[CURRENT]}" "${(@)words[2,CURRENT-1]}")}"; do
    [[ -n "$line" ]] && items+=("${${line%%$'\t'*}//:/\\:}:${line#*$'\t'}")
  done
  if (( $#items )); then _describe -t xpctl xpctl items; else _files; fi
}
if [ "$funcstack[1]" = "_xpctl" ]; then _xpctl "$@"; else compdef _xpctl xpctl.py xpctl; fi
""",
    "bash": r"""# source this in ~/.bashrc: eval "$(xpctl.py completion bash)"
@CORE@
_xpctl() {
  local cur="${COMP_WORDS[COMP_CWORD]}" line word
  COMPREPLY=()
  while IFS= read -r line; do
    word="${line%%$'\t'*}"
    case "$word" in "") ;; "$cur"*) COMPREPLY+=("$word");; esac
  done <<< "$(_xpctl_candidates "$cur" "${COMP_WORDS[@]:1:COMP_CWORD-1}")"
}
complete -o default -F _xpctl xpctl.py xpctl
""",
}


def completion(ap, shell):
    paths, value, rest, optvalues, flags, words = [], [], [], [], [], []

    def lines(pairs):
        return "printf '%s\\n' " + " ".join(shlex.quote(f"{w}\t{' '.join(t.split())}") for w, t in pairs)

    def add(table, key, pairs):
        if pairs:
            table.append(f"      {shlex.quote(key)}) {lines(pairs)};;")

    def walk(p, path):
        subs, own, pos = subparsers(p), [], 0
        for a in p._actions:
            if a.option_strings:
                text = (a.help or "").replace("%%", "%") if a.help != argparse.SUPPRESS else ""
                if a.dest == "help":
                    text = "Hilfe"
                own += [(o, text) for o in a.option_strings if o.startswith("--") or len(a.option_strings) == 1]
                if a.nargs != 0 and a.nargs != "?":     # an optional value (--jpeg [90]) may be the next word or not
                    for o in a.option_strings:
                        value.append(shlex.quote(f"{path} {o}"))
                        add(optvalues, f"{path} {o}", [(str(c), "") for c in a.choices or []])
            elif not isinstance(a, argparse._SubParsersAction):
                if a.nargs == argparse.REMAINDER:       # the rest belongs to the remote program
                    rest.append(f"{shlex.quote(path)}:[1-9]*")
                add(words, f"{path}:{pos}", [(str(c), "") for c in getattr(a, "topics", None) or a.choices or []])
                pos += 1
        add(flags, path, own)
        add(words, f"{path}:0", [(n, t if path else (entry(n) or [t])[0]) for n, (_, t) in subs.items()])
        if not subs and not pos:
            add(words, f"{path}:0", own)
        for n, (q, _) in subs.items():
            paths.append(shlex.quote(f"{path}:{n}"))
            walk(q, f"{path} {n}".strip())

    walk(ap, "")
    core = CORE
    for mark, text in (("@REST@", "|".join(rest)), ("@VALUE@", "|".join(value)), ("@PATHS@", "|".join(paths)),
                       ("@OPTVALUES@", "\n".join(optvalues)), ("@FLAGS@", "\n".join(flags)), ("@WORDS@", "\n".join(words))):
        core = core.replace(mark, text)
    return SHELLS[shell].replace("@CORE@", core)
