# xpctl (client)

`xpctl.py` controls a Windows XP machine running `xpserver.exe`. A Python script with no dependencies (Python 3.9 or newer; keep the files of this folder together), run it with `uv` or directly with `python3`.

## Language

Help, output and error messages are in English. German comes with `--lang de` before the command or, for good, with `export XPCTL_LANG=de`. `--lang` wins over the variable, any other value of the variable means English.

    XPCTL_LANG=de ./xpctl.py --help
    ./xpctl.py --lang de sysinfo

- **Scripts** read exit codes and `--json`, never words: both are the same in either language, a sentence may change with any version.
- **Names of settings and error texts from the server** are sent by `xpserver.exe` and stay German for old clients. `--json` has the stable `code` next to such an error.
- `install --lang` is something else, the language of the installer.

In the code a text stands in English in `T("... {}", value)`, texts in tables get `N_("...")`. The German one goes into `lang_de.py`, `tests/test_lang.py` fails if one is missing on either side.

## Setup

    ./xpctl.py init usagi 192.168.1.50     # asks for the password, saves the machine, pings it
    ./xpctl.py -m usagi ping               # or once: export XPCTL_MACHINE=usagi
    ./xpctl.py machines [--json]           # all saved machines and when each one was last reached, without network

The password is the one you chose when you first started `xpserver.exe` on the XP machine. `init` reads it without echo, or from the first line of stdin if that is a file or a pipe (`init usagi 192.168.1.50 < file`). There is no option for it, so it never shows up in the process list or the shell history.

- **New address:** run `init` again, an empty password keeps the saved one. `--shots DIR` sets the folder for screenshots.
- **Refused password:** nothing is saved (exit 4). A machine that is switched off is saved anyway (exit 3).

`~/.config/xpctl/hosts.ini` can also be edited by hand:

```ini
[usagi]
address = 192.168.1.50
port = 5050
key_file = usagi.key
shots = ~/xpctl-shots/usagi
```

Only `address` is required. Relative paths count from the folder of `hosts.ini`. The password is in `usagi.key` (mode 600), never in `hosts.ini`. Without `key_file` the password comes from `XPCTL_KEY` or `XPCTL_KEY_FILE` as before.

What wins: `--host` and `--port`, then `-m NAME`, then the variables. The settings of a named machine replace `XPCTL_HOST`, `XPCTL_PORT`, `XPCTL_KEY`, `XPCTL_KEY_FILE` and `XPCTL_SHOTS`. `--host` without `-m` ignores `XPCTL_MACHINE`. If `XPCTL_MACHINE` and `XPCTL_HOST` name different addresses, the command stops with exit 2 instead of guessing.

| Variable / option | Meaning |
|---|---|
| `XPCTL_MACHINE`, `-m`, `--machine` | name of a saved machine |
| `XPCTL_HOST`, `--host` | address of the XP machine, if no name is given |
| `XPCTL_PORT`, `--port` | port, default 5050 |
| `XPCTL_KEY` | password |
| `XPCTL_KEY_FILE` | password file, default `~/.config/xpctl/key` |
| `XPCTL_READ_TIMEOUT`, `--read-timeout` | seconds the server may stay silent before the client gives up (see [Exit codes and time limits](#exit-codes-and-time-limits)) |
| `XPCTL_LANG`, `--lang` | `en` (default) or `de`, see [Language](#language) |
| `XPCTL_DEBUG` | `1` shows the Python traceback behind an error line |
| `XPCTL_SHOTS` | folder for screenshots, default `~/xpctl-shots` (`shot --out` overrides it) |
| `XPCTL_GROUPS` | mapping file for desktop groups (example: `desktop-gruppen.example.txt`), or `desk group --map FILE` |
| `XPCTL_GOG_SSH`, `XPCTL_GOG_DIR` | SSH host and folder containing `<slug>/setup_<slug>_<version>_(<build>).exe` for `games --gog-ssh` |

## Help and tab completion

    ./xpctl.py --help            # all commands in groups, one line each
    ./xpctl.py lnk make --help   # options, a command also shows two examples (same as: help lnk make)
    ./xpctl.py help files        # one group: basics files windows discs games system server
    ./xpctl.py help agents       # one page for AI agents: text first, wait instead of polling, lock rules

A mistyped command, action or option is answered with "Did you mean ...?".

    source <(xpctl.py completion zsh)       # in ~/.zshrc, after compinit
    eval "$(xpctl.py completion bash)"      # in ~/.bashrc

Completes commands, actions, options and fixed values for `xpctl.py` and `xpctl`, everything else as local file names. The script is generated from the parser and starts no Python on Tab, so generate it again after an update. In zsh it can also be saved as `_xpctl` in a folder of `$fpath`.

A new command needs an entry in `GROUPS` in `clihelp.py` (group, short line, two examples), `tests/test_help.py` checks that.

## Exit codes and time limits

| Code | Meaning |
|---|---|
| 0 | ok |
| 1 | the op failed, the reason is on stderr |
| 2 | wrong usage: arguments, missing password or host, local file not found |
| 3 | not reachable, or the connection broke during the command (it may have run anyway) |
| 4 | login refused: wrong password, or the server could not prove it knows the password |
| 5 | locked or held: the server refuses connections (tray menu, `allow` list), or `lock`/`unlock` found another holder |
| 124 | time limit reached without an answer |

`run` passes the exit code of the remote command through, so there 1 to 5 can also come from that command. An error of xpctl itself is one line on stderr starting with `Error:` (German `Fehler:`).

Code 3 says whether the machine answers at all (port closed, only ping, only an ARP entry because its firewall drops the rest, nothing) and names the address that worked last, kept in `~/.config/xpctl/last-host` (per saved machine in `last/NAME`).

The client waits 30 s for an answer. Ops that take longer have their own limit (`OP_SECONDS` in `xpctl.py`, for example 7200 s for `copy` and `ripiso`, 1800 s for `saves backup` and `saves restore`) plus 10 s, `run`, `wait` and `install` their `--timeout` plus 10 s. `run --timeout 0` has no limit, only TCP keep-alive notices there after about a minute that the machine is gone. After 124 the op may still be running on the XP machine. `--read-timeout 5` (before the command) replaces all of these limits.

## Several commands in one run

    ./xpctl.py do 'ui' 'press --label "Next >"' 'wait --window Finished' 'shot'
    ./xpctl.py do --keep-going 'kill game.exe' 'rm C:\Temp\game.log' 'start D:\Game\game.exe'

`do` runs every step over one connection, instead of a new Python, connection and login for each. It prints a header per step (`== 2/4 press ...`), stops at the first step with an exit code other than 0 and names the steps left out. `--keep-going` runs them all. The exit code is that of the first step that failed. All steps are checked before the first one runs, a wrong one ends with 2 and nothing happened. Quotes work as in a shell, a backslash is an ordinary character. If a step breaks the connection or restarts the server (`update`), the next one connects again. `fps` measures once.

## JSON

`./xpctl.py --json COMMAND ...` prints one line: the answer of the server ([`../docs/protocol.md`](../docs/protocol.md)) plus `exit`, the exit code of `xpctl.py`. It works for every command, and `--json` may also stand behind the command (`run --json CMD`, before the remote command).

- An `exit` of the op itself (`run`, `job`, `install`) is called `op_exit`.
- `get`, `shot` and `productkey` add `file`, the local file they wrote. The product key itself is never printed.
- A command that needs several ops (`press --label`, `win tile`, `sync`, `lock`) prints `ok`, `text` (its normal output) and `answers`, one entry per op. `saves` prints the decoded data as `result`.
- Errors, also those of the client, are `{"ok": false, "error": "...", "code": "not_found", "exit": 1}`. The codes are listed in [`../docs/protocol.md`](../docs/protocol.md#error-codes-v36).
- `do` prints one line per step, with `step` and `command` in front.

Commands that had a `--json` before (`ui --json`, `programs --json`, ...) keep their own format when it stands behind them, with filters applied and errors on stderr. `games --json FILE` still writes a file.

## Commands

    ./xpctl.py run tasklist
    ./xpctl.py run --timeout 300 dir D:\
    ./xpctl.py run --detach D:\setup.exe       # start a GUI/installer, don't wait
    ./xpctl.py start D:\Game\game.exe -window  # start directly, prints job id (j3) and the real pid
    ./xpctl.py job j3 [--tail 20] [--json]     # state, exit code, run time, processes, end of the output
    ./xpctl.py job j3 --kill                   # end the program and every process it started
    ./xpctl.py job --list
    ./xpctl.py crash --exe game.exe            # why it died: exception, module, offset, missing DLLs
    ./xpctl.py crash --exe game.exe --get DIR  # and fetch the dump
    ./xpctl.py put setup.exe D:\Temp\          # trailing \ means folder, --mkdir creates it
    ./xpctl.py get D:\Temp\install.log .
    ./xpctl.py sync build D:\Games\X           # a whole folder, only what changed, see below
    ./xpctl.py fetch D:\Games\X\logs logs      # the other way
    ./xpctl.py update                          # replace xpserver.exe on the XP machine, server restarts

`run`: stdin is empty. Installers waiting for input run into the timeout (default 60 s), then the process tree is killed. The exit code is passed through, a timeout returns 124. Output is decoded with the XP machine's OEM code page.

`start` (server v32): stdout and stderr go to files in `jobs\<id>\` next to `xpserver.exe`, the working directory is the exe's folder unless `--cwd` says otherwise. `--limit SECONDS` (server v37) lets the server end the program with all its children after that time, also if the client is gone or the server restarted. Options of `start` go before the exe, everything after it belongs to the program. A program that crashes can lose output its C runtime had not written yet. The jobs survive a server restart or update; `exit code lost` only happens if the program ends while no server is running. `run --detach` still exists for shell command lines, but keeps neither exit code nor output.

`crash [--since 1h] [--exe NAME|PATH]` (server v35) collects what Windows knows about a program that died:

- **Dr. Watson** (`drwtsn32.log`): exception code, module and offset, the faulting instruction and the back trace of that thread.
- **Event log**: Application Error, Application Hang, .NET Runtime, DrWatson, and the message boxes Windows showed (Application Popup, for example "failed to start because X.dll was not found").
- **Jobs** (`start`) with an exit code other than 0, with the NTSTATUS name.
- **Imports**: DLLs and functions the exe or one of its DLLs needs and this machine does not have. With a path in `--exe` this works before the first start. Delay-loaded DLLs and `LoadLibrary` calls are not covered.

`--since` takes `30s`, `10m`, `2h`, `1d` (default) or a time on the XP machine's clock. `--get DIR` fetches the dump as `<exe>-<pid>.dmp`. There is one dump file on the XP machine and every crash overwrites it, so fetch it before the next one.

`crash --setup` makes Dr. Watson the debugger without any window, with dump and log in `C:\xpctl\dumps`. The old registry values go to `C:\xpctl\state\crash-previous.json`, `crash --undo` writes them back byte by byte and checks them (`NumberOfCrashes`, the counter Dr. Watson keeps itself, goes on counting). Without `--setup` the command reads whatever Dr. Watson is set to; its default of 10 crashes per machine for the event log is usually used up.

While Windows shows the message box about a missing DLL, the program still counts as running (`ui` shows the box). `crash --exe` names the DLL anyway.

### Folders: sync and fetch

    ./xpctl.py sync LOCAL REMOTE [--delete] [--dry-run] [--exclude GLOB]...
    ./xpctl.py fetch REMOTE LOCAL [--dry-run] [--exclude GLOB]...

Both compare size and md5, transfer new and changed files over one connection, look at the XP machine again afterwards and print one line per file and a summary (server v34). If nothing changed, no file data is sent. The server remembers the md5 of files that stay the same, so only the first run over a big folder is slow.

- **REMOTE** is a full path (`C:\Games\X`, `\\server\share\x`) without `..` and is created if missing. Nothing outside of it is written: names that Windows cannot store or would read as a path, and folders that are a junction on the XP machine, stop the command before the first file.
- **`--delete`** (sync) removes files on the XP machine that are not in LOCAL, regardless of `rm_roots`. Without it they stay and are only counted. Refused for a whole drive and for an empty LOCAL.
- **`--dry-run`** lists `new`, `changed` and `deleted` files and changes nothing.
- **`--exclude`** ignores case and counts for the path from the root and for every folder or file name: `*.pdb`, `.git`, `data/cache`. Excluded files on the XP machine are not deleted either.
- **Changed meanwhile**: a file that somebody changed or deleted on the XP machine during the copy is reported on stderr with exit code 1, the rest is still transferred. The same goes for single files that cannot be written, for example a running exe. A log that keeps growing during `fetch` is reported too, the state before is saved.
- Empty folders are neither created nor deleted, `fetch` deletes nothing, links to folders are skipped with a note.

### Trial: from the build to the evidence in one command

    ./xpctl.py trial trial.json                # exit 0 only for the verdict "passed"
    ./xpctl.py trial --build bin --remote 'C:\Games\X-trial' --exe x.exe --arg=-window --shot 5 --seconds 10

Takes the [lock](#sharing-the-machine-lock), syncs the build into a folder of its own, starts the program, waits, takes pictures and FPS, closes it, fetches the logs, asks `crash` if something went wrong, deletes what it brought and releases the lock (server v37). Exit code 5 if somebody else holds the machine or a game is in front (measured by the FPS counter, or a window over the whole screen).

```json
{
  "name": "gruntz",
  "build": "bin",
  "exclude": ["*.pdb"],
  "remote": "C:\\Games\\Gruntz-trial",
  "exe": "gruntz.exe",
  "args": ["-data", "C:\\Games\\Gruntz", "-level", "13"],
  "wait": {"log": "{dir}\\gruntz.log", "grep": "level loaded"},
  "timeout": 60,
  "shots": [2, {"at": 8, "name": "later"}],
  "seconds": 10
}
```

`build`, `remote` and `exe` are required, every key is also a flag (`--shot` and `--fetch` several times, `--arg=...` per argument, `--wait-window`, `--wait-log`, ...) and the flag wins. `build` and `out` in the file are relative to the file. `{dir}` stands for the folder on the XP machine.

- **`remote`** belongs to the trial alone: everything else in it is deleted before the run, and the whole folder afterwards. A folder that already has files but no `.xpctl-trial` marker is refused, so the original game is safe. `keep: true` leaves the folder there, then the next sync only sends changes. `cwd` is the working directory if the program has to run in the folder of the original.
- **`wait`** takes the conditions of [`wait`](#waiting-server-v31) (`window`, `no_window`, `process`, `file` with `stable`, `log` with `grep`, `fps_above`), at most `timeout` seconds. `shots` (seconds) and `seconds` count from the moment it is met, without `wait` from the start.
- **`end`**: `close` asks the windows to close and kills after `close_timeout` seconds (verdict `hung`), `exit` expects the program to end by itself, `kill` ends it at once.
- **Files**: stdout, stderr and everything the program wrote into the trial folder (up to 64 MB each) come by themselves. `fetch` names files elsewhere by full path. They count as missing if this run did not write them, and are deleted on the XP machine only if they were not there before.
- **Pictures** come from the game if the FPS counter is on and measures it, otherwise from the screen. The result names the source.
- **`minutes`** (default 10) is the lock time on top of the run, `owner` the name in the lock. If you hold the lock under that name already, it stays yours afterwards.

The result is a new folder `trials/<name>-<time>/` (`out`): `result.json`, the pictures, the logs, the crash dump and `index.html` with all of it on one page. Verdicts: `passed` (exit code 0, everything asked for is there), `failed`, `crashed`, `hung`, `error` (the trial itself broke off); `reasons` says why. The program gets a time limit on the server: if the client is killed, xpserver ends the program at its limit and removes the lock when its time is up. Only the trial folder stays then, the next trial empties it.

### Compare: original and rebuild side by side

    ./xpctl.py compare trial.json              # exit 0 only for the verdict "complete"

Runs the same trial twice, first the original, then the rebuild, with the same wait and the same shot moments, and writes one page: per moment both pictures, a slider over the two, a picture of the differences and the share of pixels that differ, below that FPS, exit codes and the differences of the logs. It takes the `trial.json` from above with two more keys (`trial` ignores them):

```json
  "original": {"dir": "C:\\Games\\Gruntz", "exe": "GRUNTZ.EXE", "args": [], "wait": {"window": "Gruntz"}, "image": "D:\\Images\\Gruntz.iso"},
  "saves": ["C:\\Documents and Settings\\All Users\\Application Data\\NFS Underground", "nfsu"]
```

- **`original`** needs `dir` and `exe`. `args`, `cwd`, `wait`, `timeout`, `close_timeout`, `end` and `fetch` are those of the trial unless they are named here, `{dir}` is the folder the original runs in. `image` is a disc image that is mounted for both runs and unmounted afterwards.
- **The original's folder is never used to run anything.** It is copied on the XP machine to `<remote>-original`, the original starts there, and the copy is deleted at the end (`--keep` leaves it, then the next run only copies what changed). A program can still write into the real folder, over a path in the registry for example: after each run its [manifest](../docs/protocol.md#manifest-v34) has to be the one from before, and what changed is copied back with its old time and named on the page. Only a file that was changed in both places cannot be put back, then the verdict is `failed` or `error` and `left_behind` names it.
- **`saves`** are folders, or ids from `saves backup --list`. They are backed up before (also to `saves/` in the result folder) and set back after each run, so both start from the same saves. Without the key the game is looked up by its folder, a note says if no save folder is known. Registry values are not backed up.
- **Pixels** count as different if a colour channel is off by more than 16 of 255; `exact` in `result.json` counts every difference. A game in a window is cut out of the screen (server v40), so it can be compared with a full screen one of the same resolution. Pictures of different sizes get no share.
- **Verdict**: `complete` if every picture exists on both sides and shows the program, the rebuild passed its trial and the machine is as before. A crash of the original is only a note. How alike the pictures are does not count, that is for you to judge.

The result is `trials/<name>-<time>/` with `compare/index.html`, `compare/result.json` and the complete trials in `original/` and `rebuild/`.

### Files, processes, discs

    ./xpctl.py ls PATH [-r [DEPTH]] [-p *.exe *.iso] [--files]
    ./xpctl.py cat FILE [-g TEXT|/regex/] [--head N] [--tail N]
    ./xpctl.py ps [FILTER] [--cmdline]
    ./xpctl.py kill NAME|PID... [--tree] [--force]
    ./xpctl.py hash FILE... [--sha1]
    ./xpctl.py copy SOURCE TARGET [--verify]   # reports unreadable files, md5 comparison
    ./xpctl.py rm PATH... [-r] [--force]
    ./xpctl.py disc [E:]                       # label, copy protection files, PE sections
    ./xpctl.py ripiso TARGET.iso [--drive E:]  # unprotected CD 1:1 as ISO (md5)
    ./xpctl.py pesec EXE...                    # PE sections (stxt774/stxt371 = SafeDisc 2+, .securom)
    ./xpctl.py mount IMAGE | unmount | eject | vol

`mount` and `unmount` refuse when a program other than Explorer, Alcohol, cmd, Python or xpserver is in the foreground (then someone is probably playing and the drive belongs to the game). `--force` overrides this.

### Inventory and settings (read-only)

    ./xpctl.py updates [--grep .NET] [--json]  # hotfixes: KB, date, category, SP level, POSReady hack
    ./xpctl.py programs [--all] [--grep TEXT]
    ./xpctl.py sysinfo                         # Windows, CPU, RAM, drives, IE, DirectX, .NET
    ./xpctl.py temps                           # temperatures: mainboard (ACPI), drives (SMART), NVIDIA GPU, HWiNFO, SpeedFan
    ./xpctl.py temps --source hwinfo --json    # a single source, as JSON
    ./xpctl.py fps [--once] [--json]           # FPS of the running game, once per second until Ctrl+C (server v25+)
    ./xpctl.py reg 'HKCU\Control Panel\Mouse' [--recurse 2] [--values] [--json]
    ./xpctl.py settings [--only region,users] [--paths]
    ./xpctl.py setupapi [-g TEXT] [--last N]   # recent driver installations
    ./xpctl.py uninstall NAME [--run]          # show the uninstall entry, --run starts the uninstaller
    ./xpctl.py ver FILE...                     # VERSIONINFO, size, date, md5 of an exe/DLL
    ./xpctl.py productkey --out FILE           # only to a file, the terminal just shows "Format ok (5x5)"

`settings` shows the current value of each entry and, where known, what it means. Sections: `explorer design region users quiet network gaming hardware`. Passwords are never printed, only "hinterlegt: ja/nein" (stored: yes/no). HKCU is the user the server runs as. Values that are not set show as `(nicht gesetzt)` (not set, so Windows uses its default), not as "off".

### Seeing and operating windows

Text first, a screenshot only when nothing else works:

    ./xpctl.py ui                      # windows + controls of the foreground window, each line with its click center @x,y
    ./xpctl.py ui --hwnd 0x1a2b
    ./xpctl.py press 0x1a2b            # button by handle
    ./xpctl.py press --label "Next >" --window Setup   # button by caption, then shows the next dialog
    ./xpctl.py settext 0x1a2c 'D:\Games\Foo'
    ./xpctl.py click 540 572 [--right] [--double] [--move]
    ./xpctl.py type 'text'
    ./xpctl.py key ALT+F4 ENTER
    ./xpctl.py focus 0x1a2b | close 0x1a2b
    ./xpctl.py shot [--hwnd H] [--region l,t,r,b] [--scale 0.5 | --full] [--jpeg [90]] [--game | --gdi] [--out FILE]

`ui` marks hung windows (`HÄNGT`), disabled controls (`aus`) and checkboxes (`an`/`leer`, checked/empty). If `ui` shows no controls, the window draws itself: take a `shot` and `click` on image coordinates.

Fullscreen DirectX often comes out black when the screen is copied. If the program in front is one the FPS counter measures, `shot` therefore takes the frame inside the game (Direct3D 8 and 9, DirectDraw, OpenGL) and falls back to the screen when none comes. The output ends with `source: hook` or `source: gdi`. The frame is the game's picture alone, without the counter and without windows lying on top; `--gdi` takes the whole screen anyway, `--hwnd` and `--region` always do. `--game` accepts only the frame (in full size) and fails without one. `--jpeg` stores a JPEG instead of a PNG, much smaller at full size.

### Waiting (server v31)

One call instead of `ui`, `ps` or `sleep` in a loop. The server looks four times a second and answers once:

    ./xpctl.py run --detach D:\setup.exe
    ./xpctl.py wait --window Setup --timeout 120        # 0x1a2b "My Setup" setup.exe pid=1234  (3.25 s)
    ./xpctl.py wait --no-window Setup                   # no such window (any more)
    ./xpctl.py wait --process game.exe                  # is running (whole name, .exe may be left out)
    ./xpctl.py wait --exit game.exe                     # or a PID or a job id (j3): has ended, prints the exit code
    ./xpctl.py wait --file 'D:\out\shot.bmp' --stable 2  # exists and has not changed for 2 s
    ./xpctl.py wait --log 'D:\game\game.log' --grep 'level loaded'   # text or /regex/, prints the line
    ./xpctl.py wait --fps-above 30                      # the running game, measured by the FPS counter
    ./xpctl.py wait --file shot.bmp --exit game.exe     # several conditions: the first one that holds

Exit code 0: met, 124: timed out (default 60 s, prints what was there instead), others as [above](#exit-codes-and-time-limits). `--window` and `--no-window` are regular expressions on title or exe without case, like `press --window`. `--exit` also counts as met if the process was not running to begin with, and says so: after `run --detach` wait for `--process` first. With a job id from `start` there is no such gap, and the exit code is always the program's own. `--log` also finds lines that were already there, so delete an old log before the start.

### Shortcuts and desktop

    ./xpctl.py lnk show NAME
    ./xpctl.py lnk make NAME TARGET [--args ...] [--icon File,0] [--folder GROUP | --no-group]
    ./xpctl.py lnk launcher NAME IMAGE GAMEFOLDER EXE      # needs launcher_script
    ./xpctl.py lnk icon NAME File,0 | lnk style NAME normal|max|min
    ./xpctl.py desk list [part] | move NAME GROUP | foldericon GROUP File,0 | group [--map FILE] | ungroup
    ./xpctl.py deskpos list | move NAME x y | grid NAME column row | row ROW NAMES... | row ROW --rest

`NAME` is the file name without `.lnk` (a unique prefix is enough) or a full path. Shortcuts are written via IShellLink. `desk group` sorts the shortcuts on the All Users desktop into folders based on a mapping file (format see `desktop-gruppen.example.txt`: `[Folder]`, optionally `icon=File,Index` or `icon=@Shortcut`, then one name prefix per line, the longest match wins).

### Unsigned visual styles (uxtheme patch)

    ./xpctl.py uxtheme status                  # read-only: state of the three uxtheme.dll copies, backup, pending swap
    ./xpctl.py uxtheme patch                   # back up the original, patch, takes effect after the next reboot
    ./xpctl.py uxtheme restore                 # put the original back (also after a reboot)

Disables the signature check for visual styles in `uxtheme.dll` 6.0.2900.5512 (XP SP3) so unsigned `.msstyles` load. The op only touches that exact file (md5 `7a2cc371...`) or its already patched version and refuses anything else. The original is saved to `C:\xpctl\backup\`. The copies in `system32\dllcache` and `ServicePackFiles\i386` are replaced right away, the loaded one in `system32` is swapped by the session manager at the next boot (so Windows File Protection does not restore it). It never reboots the machine. Details: [`../server/README.md`](../server/README.md#uxtheme-patch).

### Apply a visual style

    ./xpctl.py visualstyle status                              # read-only: active style (ThemeManager registry), file md5, uxtheme state, saved previous style
    ./xpctl.py visualstyle apply 'C:\styles\My.msstyles'       # apply in the running session (--color NormalColor --size NormalSize are the defaults)
    ./xpctl.py visualstyle restore-previous                    # apply the style that was active before the last apply/classic
    ./xpctl.py visualstyle classic                             # visual styles off (Windows Classic), the emergency exit

Calls the undocumented `SetSystemVisualStyle` export (ordinal 65) of `uxtheme.dll` 6.0.2900.5512, so no logoff, no reboot and no Display Properties dialog. The current state is saved to `C:\xpctl\state\` first; if the style cannot be loaded (for example an unsigned style while `uxtheme` is not patched) the op reports the HRESULT and keeps the old state. It never reboots and never touches a system file. Details: [`../server/README.md`](../server/README.md#visualstyle).

### Drivers

    ./xpctl.py driver list [filter]            # connected devices: name, running/problem code, service, hardware ID
    ./xpctl.py driver install FILE.inf [--hwid ID]

`driver install` uses SetupAPI. The service does not install unsigned drivers by itself, XP then opens the hardware wizard when the device is plugged in (click through it with `press --label`). Error `0xe000020b` means the device is not connected right now.

### Game versions

    ./xpctl.py gamecheck                   # games with a newer patch or unclear version, then the counters
    ./xpctl.py gamecheck --all             # everything found, including up-to-date and unknown games
    ./xpctl.py gamecheck --push-db         # put game-versions.json next to xpserver.exe first
    ./xpctl.py games [filter] [--db FILE] [--json FILE] [--gog-ssh]

`gamecheck` (server v17) only looks for games that `game-versions.json` knows. It searches in this order: the GOG registry (`HKLM\SOFTWARE\GOG.com\Games`, one key for all GOG games, via `gog_id`), registry hints from the database (`reg`, for example Blizzard's `InstallPath`), desktop shortcuts. The first match uses exe name and size without reading the file; the md5 then confirms it in the background. The server caches md5 values in `xpserver-md5.tsv` next to the exe (keyed by path, size and modification time), so a second run reads no exe at all. Unknown exes are not hashed. Measured on an XP machine with 156 exes found: first run 2.0 s, then 0.3 s; loading the database takes 20 to 30 ms.

The status comes from the database field `status`: `aktuell` (shown as `current`), `patch` (`patch out`: an official newer patch exists, community patches don't count) or `unklar` (`unclear`). A `?` in front of the version means a low-confidence match. The database is built into `xpserver.exe`. A `game-versions.json` next to the exe only wins if its `stand` (date) is newer, so an old file left over after an update does not shadow a newer database. The live window shows the same list in the "Games" tab (see `server/README.md`).

For each desktop shortcut, `games` shows the target exe, its VERSIONINFO, size, date and md5, and from the game folder `goggame-*.info`, `gameinfo`, version and patch files plus the matching uninstall entry.

Each exe is also matched against `game-versions.json` (by md5, otherwise by exe name and size; when several games share the same exe, like DOSBox, the game name decides). Matches show up as `known: <version>, latest: <latest>` or `(current)`. Use `--db` to point at a different file.

Adding entries: `games --json raw.json` writes md5, size and exe name for each game. Put the values into an entry like

    {"game": "Name", "year": "1999", "exe": "game.exe", "size": 123456, "md5": "...",
     "file_version": "1.0.0.0", "product_version": "1, 0, 0, 0",
     "version": "detected version", "latest": "latest known version", "status": "aktuell",
     "confidence": "hoch", "gog_id": "1207658...", "reg": ["HKLM\\SOFTWARE\\Company\\Game|InstallPath"],
     "probe": "Game.exe"}

under `games` in `game-versions.json` and set `stand` in the header to today's date. `confidence` is `hoch`, `mittel` or `niedrig` (high, medium, low). `gog_id`, `reg` and `probe` are optional; `probe` means the version lives in another file in the same folder (Diablo II: `Diablo II.exe` is only the launcher, `Game.exe` carries the version). `client/tests/test_gamedb.py` checks the fields and that exe name plus size stay unique. The database was researched by hand and may contain mistakes, additions and corrections are welcome.

`--gog-ssh` adds the GOG version from the setup file names on an SSH host (`XPCTL_GOG_SSH`, `XPCTL_GOG_DIR`).

### Installing and configuring

    ./xpctl.py install '\\server\share\setup_game.exe' 'C:\Games\Game'   # Inno/NSIS/MSI silent, log checked
    ./xpctl.py install --detect setup.exe x              # installer type only
    ./xpctl.py ini output 'C:\Games\X\dosbox.conf' -s sdl -v opengl   # set an INI/CONF value, backup as .xpctl-bak
    ./xpctl.py nv                                         # global NVIDIA 3D settings (NVAPI)
    ./xpctl.py nv vsync on                                # vsync app|on|off, triplebuffer on|off, prerender N
    ./xpctl.py nv aa override; ./xpctl.py nv aamethod 4x  # forced antialiasing (aa app|override|enhance, aamethod none|2x|2xq|4x|8x|16x)
    ./xpctl.py nv af user; ./xpctl.py nv aflevel 16       # forced anisotropic filtering (af app|user, aflevel 1-16)
    ./xpctl.py toc                                        # CD tracks (data/audio)
    ./xpctl.py ripcd 'C:\Rips\Game' 'Game'               # CD with audio tracks as CUE + ISO + one BIN per track

`install` refuses a target folder that is not empty (unless `--force`), because an uninstaller may delete the whole folder. Newer GOG installers silently abort at the EULA checkbox: `install` then runs them interactively, ticks the checkbox and clicks through to the end. `desk group` reloads the desktop afterwards so changed folder icons show up right away.

### Save games

    ./xpctl.py saves                                  # which known games are installed, version, profiles
    ./xpctl.py saves formats                          # all game and version classes
    ./xpctl.py saves nfsu                             # profiles with files and checksum status
    ./xpctl.py saves nfsu show Player [--json]        # all fields of a profile
    ./xpctl.py saves nfsu set Player MOTIONBLUR=0 RES=4 [--dry-run]
    ./xpctl.py saves nfsu repair Player               # recompute wrong checksums
    ./xpctl.py saves backup [nfsu d2]                 # back up the save folders as zip files (on the XP machine)
    ./xpctl.py saves d2 show Hero                     # Diablo II: class, level, stats, gold, difficulty
    ./xpctl.py saves d2 set Hero strength=50 goldbank=100000 [--force]   # --force: game sits in the main menu

Supported:

- Diablo II / Lord of Destruction 1.14d (`d2`): character (`.d2s`) with class, level, status, difficulty, attributes, life/mana, experience and gold. Attributes, unspent points and gold are writable, but only values that already exist in the file (a value of 0 is missing there and would have to be inserted). Level and experience stay read-only. The checksum is recomputed on write. Tested in game: a character changed with `set strength=...` loads and shows the new value.
- Need for Speed: Underground (`nfsu`): read and write graphics and sound (`.cfg`), check and repair the checksums (Adler-32) of options (`.opt`) and career (`.ugd`), profile list (`Profiles.usr`). The online profile (`.pro`, contains login data) is never shown. Field names can be short (`RES`) as long as they are unique, otherwise prefix the file (`opt.checksum`).

Writing is guarded:

- only when the md5 of the game exe matches a tested version class. An unknown exe means read-only.
- not while the game is running (it overwrites its files on exit).
- the old files go to `C:\xpctl\backup\saves\<game>\<YYYY-MM-DD_HH-MM-SS>` on the XP machine first. An existing backup is never overwritten.
- afterwards every file is read back and compared byte by byte.

Tested in game: NFSU loads a `.cfg` changed by `set` (light streaks on). `Speed.exe` must not be running for this: the game rewrites its files itself when switching profiles, so `saves` refuses `--force` for NFSU. Each game class decides whether `--force` is allowed (`force_ok`, reason in `force_refusal`). Whether NFSU loads an `.opt` or `.ugd` fixed by `repair` has not been tested yet.

**Backups as zip files.** The XP machine backs up itself (xpserver v21): one plain zip per installed game in a target folder on the XP machine, for example a mapped network drive. The same backup runs from the "Sicherung" tab in the xpserver window (see `server/README.md`).

    ./xpctl.py saves target 'Z:\usagi\saves'        # set the target folder (stored on the XP machine)
    ./xpctl.py saves target                           # show it and whether it exists right now
    ./xpctl.py saves backup [--list]                  # all known games; --list only shows folders and newest zip
    ./xpctl.py saves backup d2 [--to 'D:\other']      # one game, other target for this run only
    ./xpctl.py saves backup --no-dialog               # no progress window on the XP machine
    ./xpctl.py saves restore d2                       # list the backups of one game (xpserver v22)
    ./xpctl.py saves restore d2 2026-11-27_21-34 --dry-run   # what would change
    ./xpctl.py saves restore d2 2026-11-27_21-34      # restore that backup

- the target folder has to exist, otherwise the backup stops with an error and writes nothing. Only the subfolder per game is created.
- file name `<game>\<game>_YYYY-MM-DD_HH-MM-SS.zip` in the XP machine's local time: sorting by name is sorting by time, no colons.
- inside: the whole save folder with subfolders and `info.json` (game, exe version, original folders, time with UTC offset, size, change time and md5 per file). Any zip tool opens it, the XP Explorer too.
- a new zip is only written when a file differs from the newest zip of that game (CRC and size), otherwise `unchanged`. An existing zip is never overwritten.
- at most 50 zips per game (xpserver v22): after writing a new zip, older ones beyond 50 are deleted, oldest first. Only zips with the exact name pattern count, `.part` and other files are never touched. The zip being restored right now is never deleted. There is no schedule: a backup runs when someone presses the button or calls `saves backup`.
- the backup also works for unknown exe versions. If the game is running, the zip is still written with a warning.
- restore (`saves restore`, or "Zurückholen ..." in the "Sicherung" tab): refused while the game runs. The current state is backed up first, then the save folder gets exactly the files of the zip: changed files are replaced, files added later (a new Diablo II character, for example) are deleted, and the folder is compared byte by byte with the zip afterwards. The time stamp may be shortened as long as it matches one zip.
- where the games keep their saves: `client/save-locations.json` (embedded in xpserver when building; a newer file next to `xpserver.exe` wins). `tests/test_save_locations.py` checks that it finds the same folders as the classes in `savegames/`. Diablo II and NFSU are kept by hand, the other entries (`source: ludusavi-manifest <commit>`) come from the [Ludusavi manifest](https://github.com/mtkennerly/ludusavi-manifest) (save paths from PCGamingWiki), matched against the games installed on the XP machine:

      ./xpctl.py games --json games.json
      uv run --no-project --with pyyaml python ludusavi_import.py manifest.yaml games.json --commit <manifest commit> --probe --write

  The import only takes whole folders the backup can zip safely, checked on the XP machine (`--probe`): never the install folder or anything above it, never a folder holding `.exe`/`.dll` or game archives, a glob such as `<base>/Saves/GAME*.BIN` only if the folder holds nothing else. A game with several save folders (Medal of Honor: main, mainta, maintt) gets one entry per folder. Games that save single files next to the game (Caesar III, Quake, Hitman: Codename 47) are left out and listed in the report. `checked` marks entries whose folder had files on the XP machine. Local fixes (German folder names and the like) go into `OVERRIDES` and `ALIASES` in the script; `tests/test_ludusavi_import.py` covers the rules.

Not there yet: removing old zips by keep daily/weekly/monthly, registry values as `.reg`, automatic runs, saves that are single files next to the game.

**New game or new version.** The code lives in `client/savegames/`:

- `core.py`: the interfaces. `Remote` (file access on the XP machine), `SaveFile` (one file: `parse`, `serialize`, `fields`, `set`, `problems`, `repair`), `Profile`, `Game`.
- `nfsu.py`: example of a game.

A game is a base class derived from `Game` with `id`, `title`, `exe`, `locate` (install folder, usually from the registry), `save_dir`, `profiles` and `load`. Without a matching version class it may only read. Every tested exe gets a subclass whose name carries the version, with `version` and `exe_md5`:

```python
class NfsUnderground_20040115(NfsUnderground):
    version = "Speed.exe 15.01.2004"
    exe_md5 = frozenset({"95a0cba2466306469a33171e34995d05"})
```

If the format differs between versions, the version class only overrides what it has to (for example `FILES` or a file class). Import the new module in `savegames/__init__.py`, then it shows up in `saves` and `saves formats`.

`serialize(parse(x))` must give back `x` byte for byte: bytes with unknown meaning are passed through unchanged. Tests use generated files (no real save games in the repo):

    uv run --no-project python -m unittest discover -s client/tests
    XPCTL_SAVES_DIR=/tmp/copies uv run --no-project python -m unittest discover -s client/tests   # plus real copies

`uvx pytest client/tests` runs the same tests. None of them needs the XP machine: `tests/fakeserver.py` speaks the [protocol](../docs/protocol.md) on 127.0.0.1 and replays the answers recorded in `server/tests/cases/*.jsonl` (field `_answer`). Its `faults` make it go silent, drop the connection or damage the data. To cover another op, add its `_answer` to the case and call `srv.cli(...)` as in `tests/test_wire.py`. GitHub Actions runs these tests, the server build (`xpserver.exe` is an artifact of every run), the `dotnet run` tests and gitleaks.

## Sharing the machine (lock)

When several people or agents use the same XP machine, take it before starting a game or a long test and release it afterwards:

    ./xpctl.py lock my-name --minutes 30   # exit 5 while someone else holds it, prints owner and expiry
    ./xpctl.py lock --status               # "frei" or who holds it until when
    ./xpctl.py unlock my-name              # --force removes a foreign or broken lock

`--reason TEXT` says what for, the person at the machine sees it in the tray menu. The server removes an expired lock (since v37), your own one is renewed by another `lock`.

From server v38 on the server decides (ops `hold` and `release`), two clients asking at the same instant cannot both win. Against an older server the client uses the folder `C:\xpctl\lock` (mkdir) as before. The new server keeps its state in the same folder, so old and new clients see each other.

Whoever sits at the XP machine can end any lock with "Rechner zurücknehmen für" in the tray menu. Until that time is over, `lock` answers exit 5 and everything that acts on the screen or starts a program (`click`, `press`, `settext`, `key`, `type`, `focus`, `close`, `win`, `mount`, `eject`, `start`, `run --detach`, `install`, `uninstall --run`) fails with the code `busy`, also with `unlock --force`. Do not work around it, come back later. Read-only commands (`ping`, `ui`, `shot`, `reg`) do not need it.

## Updating the server

    ./xpctl.py update            # sends server/dist/xpserver.exe (build first: cd ../server && ./build.sh)
    ./xpctl.py migrate           # once: replace the old Python server (xpserver.py + .bat) with xpserver.exe

`update` sends the new `xpserver.exe`. The server checks the checksum and format, keeps the old version as `xpserver.exe.bak` and hands over to the new one. If the new one does not come up within 30 seconds, the old one keeps running and the files are swapped back.

`migrate` is for machines still running the old Python server. It uploads `xpserver.exe` into the same folder, creates `xpserver.json` (allowed network: the client's /24, `--allow` changes that) and `xpctl.key` if they are missing, sets up the firewall rule, moves an autostart entry for `xpserver.bat` out of the Startup folder into the server folder (`autostart-alt-<name>.txt`), adds `xpserver.exe` to `HKCU\...\Run` and then switches over: stop the Python server, start `xpserver.exe`, wait until it answers. The old files stay where they are.

## Measuring (bench)

    ./xpctl.py bench                           # login, ping, ui, shot, put and get of 1, 10 and 100 MB
    ./xpctl.py bench --mb 1 10 --json          # other sizes, one line of JSON

Times are medians in ms, transfers also in MB/s (1 MB = 10^6 bytes, random data, checksums and the disk included). Take the lock first and leave the machine alone meanwhile. The test file lies next to `xpserver.exe` and is deleted at the end. Over Wi-Fi the numbers vary a lot, so compare runs that directly follow each other.

## Extras

- `clihelp.py`: texts of the help, completion scripts.
- `desktop-gruppen.example.txt`: example for `desk group`.
- `game-versions.json`: version database for `games` and `gamecheck`.
- `save-locations.json`: where games keep their save games, for `saves backup`.
- `disc-protection.json`: copy protection database for `disc`.
- `savegames/`: save game formats for `saves`.

## Copy protection database

`disc-protection.json` collects checked original discs: volume label, protection (SafeDisc, SecuROM, StarForce, label check or none), the marker it was detected by, and how the disc could be imaged so it still starts (ISO or MDF/MDS with an Alcohol data type). `xpctl.py disc` shows the entry matching the inserted label. `verified: false` means assumed, not tested. Additions via pull request are welcome.
