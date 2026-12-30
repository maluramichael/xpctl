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

import lang
from lang import N_, T

PROG = "xpctl.py"
WIDTH, SHORT = 100, 33     # columns of the overview, room for one short line

# group: {command: (short line, example, example)}
GROUPS = {
    "basics": {
        "init": (N_("save a machine under a name"), "init usagi 192.168.1.50", "init usagi 192.168.1.50 --shots ~/shots"),
        "machines": (N_("saved machines"), "machines", "machines --json"),
        "ping": (N_("check connection and server"), "-m usagi ping", "--host 192.168.1.50 ping"),
        "run": (N_("shell command, output, exit code"), r"run 'dir D:\'", r"run --timeout 300 'D:\tools\pack.bat'"),
        "start": (N_("start a program, gives a job no."), r"start 'D:\Game\game.exe' -window",
                  r"start --cwd 'D:\Data' 'D:\Game\game.exe'"),
        "job": (N_("state and output of a job"), "job j3 --tail 50", "job j3 --kill"),
        "wait": (N_("wait for window, file, log line"), "wait --window Setup --timeout 120",
                 r"wait --log 'D:\Game\game.log' --grep 'level loaded'"),
        "do": (N_("several commands, one connection"), "do ui \"press --label 'Next >'\" 'wait --window Finish' shot",
               "do --keep-going ps 'kill game.exe' ui"),
        "trial": (N_("test a build, fetch the evidence"), "trial trial.json", r"trial --build bin --remote 'C:\Games\X-trial' --exe x.exe --shot 5"),
        "compare": (N_("original next to the rebuild"), "compare trial.json", "compare trial.json --out ~/trials --json"),
        "crash": (N_("why a program died"), "crash --exe game.exe", "crash --since 2h --get dumps"),
        "lock": (N_("take the machine for yourself"), "lock my-name --minutes 30", "lock --status"),
        "unlock": (N_("release the machine again"), "unlock my-name", "unlock my-name --force"),
        "help": (N_("help on command, group, agents"), "help agents", "help lnk make"),
        "completion": (N_("tab completion for zsh, bash"), "completion zsh", "completion bash"),
    },
    "files": {
        "ls": (N_("files with size and date"), r"ls 'D:\Games'", r"ls 'D:\Games' -r 2 -p '*.exe' '*.iso'"),
        "cat": (N_("read and filter a text file"), r"cat 'C:\boot.ini'", r"cat 'D:\Game\game.log' -g error --tail 20"),
        "put": (N_("one file to the XP machine"), r"put setup.exe 'D:\Temp\'", r"put setup.exe 'D:\New\' --mkdir"),
        "get": (N_("one file from the XP machine"), r"get 'D:\Temp\install.log' .", r"get 'C:\boot.ini' boot.ini"),
        "sync": (N_("folder to XP, only what is new"), r"sync build 'D:\Games\X' --dry-run",
                 r"sync build 'D:\Games\X' --delete --exclude '*.pdb'"),
        "fetch": (N_("folder from XP, only what is new"), r"fetch 'D:\Games\X\logs' logs", r"fetch 'D:\Games\X' x --exclude '*.exe'"),
        "copy": (N_("copy on the XP machine"), r"copy 'D:\a.iso' 'E:\Images\' --verify", r"copy 'E:\' 'D:\Games\X' --force"),
        "rm": (N_("delete on the XP machine"), r"rm 'D:\Temp\setup.exe'", r"rm 'D:\Temp\old' -r"),
        "hash": (N_("md5 or sha1"), r"hash 'D:\Game\game.exe'", r"hash 'D:\a.iso' 'D:\b.iso' --sha1"),
        "ps": (N_("processes"), "ps", "ps game --cmdline"),
        "kill": (N_("end processes"), "kill game.exe", "kill 1234 --tree"),
        "ini": (N_("value in INI or CONF"), r"ini output 'D:\X\dosbox.conf' -s sdl",
                r"ini output 'D:\X\dosbox.conf' -s sdl -v opengl"),
    },
    "windows": {
        "ui": (N_("windows as text, use it first"), "ui", "ui --hwnd 0x1a2b"),
        "shot": (N_("picture, if text is not enough"), "shot --out picture.png", "shot --game --jpeg 90"),
        "press": (N_("trigger a button"), "press --label 'Next >' --window Setup", "press 0x1a2b"),
        "click": (N_("mouse click"), "click 540 572", "click 540 572 --double"),
        "type": (N_("text into the focused window"), "type 'Hello world'", "type 1234"),
        "key": (N_("keys"), "key ENTER", "key ALT+F4 ENTER"),
        "settext": (N_("text into an input field"), r"settext 0x1a2c 'D:\Games\X'", "settext 0x1a2c ''"),
        "focus": (N_("bring a window to the front"), "focus 0x1a2b", "focus 6699"),
        "close": (N_("close a window"), "close 0x1a2b", "close 6699"),
        "win": (N_("move and arrange windows"), "win move 0x1a2b 0 0 800 600", "win tile Explorer --cols 2"),
    },
    "discs": {
        "disc": (N_("label and copy protection of a CD"), "disc", "disc E:"),
        "mount": (N_("mount an image"), r"mount 'D:\Images\Game.mds'", r"mount 'D:\Images\Game.iso' --drive G:"),
        "unmount": (N_("empty the Alcohol drive"), "unmount", "unmount --drive G:"),
        "eject": (N_("eject a CD"), "eject", "eject --drive E:"),
        "vol": (N_("labels of the drives"), "vol", "vol E: G:"),
        "toc": (N_("tracks of the CD"), "toc", "toc --drive E:"),
        "ripiso": (N_("read a CD as ISO"), r"ripiso 'D:\Images\Game.iso'", r"ripiso 'D:\Images\Game.iso' --drive E:"),
        "ripcd": (N_("read a CD with audio tracks"), r"ripcd 'D:\Rips\Game' Game", r"ripcd 'D:\Rips\Game' Game --drive F:"),
        "pesec": (N_("PE sections, SafeDisc, SecuROM"), r"pesec 'D:\Game\game.exe'", r"pesec 'E:\setup.exe' 'E:\game.exe'"),
    },
    "games": {
        "games": (N_("game icons with exe version"), "games", "games Diablo --json diablo.json"),
        "gamecheck": (N_("which games are outdated"), "gamecheck", "gamecheck --all --json"),
        "install": (N_("run an installer silently"), r"install 'D:\setup.exe' 'D:\Games\X'", r"install --detect 'D:\setup.exe' x"),
        "uninstall": (N_("uninstall a program"), "uninstall Diablo", "uninstall Diablo --run"),
        "lnk": (N_("shortcuts"), "lnk show Diablo", r"lnk make Game 'D:\Games\X\game.exe' --args=-window"),
        "desk": (N_("desktop groups"), "desk list", "desk move Diablo RPG"),
        "deskpos": (N_("move desktop icons"), "deskpos list", "deskpos grid Diablo 0 -1"),
        "fps": (N_("FPS of the running game"), "fps", "fps --once --json"),
        "nv": (N_("NVIDIA 3D settings"), "nv", "nv vsync on"),
    },
    "saves": {
        "saves": (N_("change and back up save games"), "saves nfsu show Player", "saves backup nfsu d2"),
    },
    "system": {
        "sysinfo": (N_("Windows, CPU, RAM, drives"), "sysinfo", "sysinfo --json"),
        "programs": (N_("installed programs"), "programs", "programs --grep nvidia"),
        "updates": (N_("installed updates"), "updates", "updates --grep .NET"),
        "settings": (N_("important settings"), "settings", "settings --only region,users --paths"),
        "reg": (N_("read the registry"), r"reg 'HKCU\Control Panel\Mouse'", r"reg 'HKLM\SOFTWARE\GOG.com' --recurse 2 --values"),
        "ver": (N_("version of an exe or DLL"), r"ver 'D:\Game\game.exe'", r"ver 'C:\WINDOWS\system32\d3d9.dll'"),
        "temps": (N_("temperatures"), "temps", "temps --source hwinfo --json"),
        "driver": (N_("devices and drivers"), "driver list nvidia", r"driver install 'D:\Drivers\nv4.inf'"),
        "setupapi": (N_("last driver installations"), "setupapi", "setupapi -g nvidia --last 2"),
        "uxtheme": (N_("allow third-party visual styles"), "uxtheme status", "uxtheme patch"),
        "visualstyle": (N_("apply a visual style"), "visualstyle status", r"visualstyle apply 'C:\styles\My.msstyles'"),
        "productkey": (N_("XP product key into a file"), "productkey --out key.txt", "productkey --out ~/xp-key.txt"),
    },
    "server": {
        "bench": (N_("measure time and MB/s"), "bench", "bench --mb 1 10 --json"),
        "update": (N_("renew xpserver.exe"), "update", "update --file xpserver.exe --force"),
        "migrate": (N_("replace the old Python server"), "migrate", "migrate --allow 192.168.1.0/24"),
    },
}

# language: the page of `help agents`
AGENTS = {"en": r"""xpctl for agents

Text first, then pictures
  xpctl.py ui                           windows and controls, each line with its click point @x,y
  xpctl.py press --label 'Next >'       button by its caption, then shows the next dialog
  xpctl.py shot                         only if ui shows no controls or the picture itself matters
  Instead of run with dir, type, tasklist, taskkill, xcopy, del: ls, cat, ps, kill, copy, rm.

Several commands in one call, answer as JSON
  xpctl.py do ui 'press --label OK' shot   one connection, stops at the first error (--keep-going: does not)
  xpctl.py ps --json                       answer as one line, errors with a fixed "code". The same for all
                                           commands if --json comes before the command

Which machine
  -m NAME before the command or XPCTL_MACHINE=NAME, machines lists the names. Never copy address and password into scripts.

Wait instead of polling
  Never ui, ps or sleep in a loop. One call blocks until it is time (exit 0, 124 = time limit):
  xpctl.py start 'D:\Game\game.exe'                          prints the job number, e.g. j3
  xpctl.py wait --window Game --exit j3 --timeout 120        the first condition that is met
  xpctl.py wait --log 'D:\Game\game.log' --grep 'loaded'     delete old logs first, old lines count too
  xpctl.py job j3                                            state, exit code, output; --kill ends everything
  xpctl.py crash --exe game.exe                              after a crash: exception, module, missing DLLs
  start instead of run --detach: only start keeps exit code and output.

Lock, the machine is shared
  xpctl.py lock NAME --minutes 30       before every game start, long test, update. Exit 5: held, try later
  xpctl.py lock --status                who has it, until when
  xpctl.py unlock NAME                  at once when you are done
  Reading (ping, ui, shot, ls, reg) needs no lock. You may take over an expired one,
  never release a valid foreign one with --force. "taken back at the XP machine": somebody sits there, try later.

Files
  xpctl.py sync build 'D:\Games\X'      whole folder, only what changed (back: fetch)
  XP paths in single quotes, otherwise the shell eats the \.
  End the game before sync, a running exe cannot be overwritten.

Exit codes
  0 ok, 1 failed, 2 wrong call, 3 not reachable, 4 password, 5 held, 124 time limit
  run passes on the code of the command. After 3 and 124 the command may still have run.
""", "de": r"""xpctl für Agenten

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
"""}


def entry(name):
    return next((cmds[name] for cmds in GROUPS.values() if name in cmds), None)


def suggest(word, known):
    hit = difflib.get_close_matches(word.lower(), list(known), 3, 0.5)
    return T(" Did you mean {}?", T(" or ").join(hit)) if hit else ""


class Formatter(argparse.HelpFormatter):
    """Wraps texts as usual, but leaves the examples alone."""

    def _fill_text(self, text, width, indent):
        return text if text.startswith(T("Examples:")) else super()._fill_text(text, width, indent)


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
        rest = T(" All commands: {} --help", PROG) if self is Parser.root else T(" Possible: {}", ', '.join(known))
        raise argparse.ArgumentError(action, T("'{}' does not exist.{}{}", value, suggest(str(value), known), rest))

    def parse_known_args(self, args=None, namespace=None):
        ns, rest = super().parse_known_args(args, namespace)
        if rest and self is not Parser.root:    # report it here, where the usage and the options fit the command
            flag = rest[0].split("=")[0]
            hint = ""
            if flag in Parser.root._option_string_actions:
                hint = T(" {} belongs before the command: {} {} ...", flag, PROG, flag)
            elif flag.startswith("-"):
                hint = suggest(flag, [o for o in self._option_string_actions if o.startswith("--")])
            self.error(T("unknown: {}.{}", ' '.join(rest), hint))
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
            p.epilog = T("Examples:\n") + "\n".join(f"  {PROG} {x}" for x in e[1:])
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
    groups = {g: {n: T(e[0]) for n, e in c.items() if n in cmds} for g, c in GROUPS.items()}
    new = {n: textwrap.shorten(t, SHORT, placeholder="…") for n, (_, t) in cmds.items() if entry(n) is None}
    if new:
        groups["new"] = new
    out = [T("{} [-m NAME | --host IP] [--port N] [--read-timeout SEC] [--lang en|de] [--json] COMMAND ...", PROG)]
    for g, c in groups.items():
        if width < WIDTH:
            out += textwrap.wrap(" ".join(c), max(width, 40), initial_indent=f"{g:<8}", subsequent_indent=" " * 8)
            continue
        cells = [f"{n:<12}{t:<{SHORT}}" for n, t in c.items()]
        half = (len(cells) + 1) // 2
        for i in range(half):
            out.append(f"{g if i == 0 else '':<8}{' '.join(cells[i::half])}".rstrip())
    out.append(T("More: COMMAND --help (options, examples), help GROUP, help agents (one page for agents)"))
    return "\n".join(out) + "\n"


def topics(ap):
    return ["agents", *subparsers(ap), *(g for g in GROUPS if g not in subparsers(ap))]


def help_text(ap, words):
    """Text for `help [agents | GROUP | COMMAND [ACTION]]`, exits with a usage error for anything else."""
    if not words:
        return ap.format_help()
    cmds = subparsers(ap)
    if words == ["agents"]:
        return AGENTS[lang.current]
    if len(words) == 1 and words[0] in GROUPS and words[0] not in cmds:
        return "\n".join(f"{n:<12}{T(e[0])}" for n, e in GROUPS[words[0]].items()) + "\n"
    p, known = ap, topics(ap)
    for w in words:
        if w not in known:
            ap.error(T("no help on '{}'.{}", w, suggest(w, known)))
        p = subparsers(p)[w][0] if w in subparsers(p) else ap.error(T("no help on '{}'.", ' '.join(words)))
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
                    text = T("help")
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
        add(words, f"{path}:0", [(n, t if path else T((entry(n) or [t])[0])) for n, (_, t) in subs.items()])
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
