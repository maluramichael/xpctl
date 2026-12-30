# Protocol between xpctl and xpserver

TCP, default port 5050. Every message is a frame: 4 bytes length (big endian, at most 16 MB), followed by the payload. Control messages are UTF-8 JSON objects, file contents travel as raw frames. Send length and payload in one write and switch Nagle off (`TCP_NODELAY`): a frame in two small writes can wait for a delayed ACK (server v39).

## Login

1. Server: `{"hello": "xpserver", "version": 17, "nonce": "<32 hex chars>"}`
2. Client: `{"auth": HMAC(key, "client|" + nonce), "cnonce": "<32 hex chars>"}`
3. Server: `{"ok": true, "auth": HMAC(key, "server|" + cnonce)}` or, after one second, `{"ok": false, "error": "auth"}`

HMAC is HMAC-SHA256 as a hex string, `key` is the bytes of the password. The client checks the server's answer, so both sides prove who they are without sending the password. The server closes connections from addresses outside `allow` right away.

## Requests

After that the client sends any number of requests `{"op": "<name>", ...}` and gets one answer each, `{"ok": true, ...}` or `{"ok": false, "error": "<text>", "code": "<code>"}`. `{"op": "bye"}` ends the connection. The server answers unknown ops with `unbekannte op: <name>` (unknown op).

The fields of each op are defined in the client (`client/xpctl.py`, functions `cmd_<op>`) and in the server (`server/Ops/*.cs`, attribute `[Op("<op>")]`).

## Error codes (v36)

The text of an error may change, its `code` does not. `xpctl.py --json` always prints one, for an older server without codes `failed`.

| Code | Meaning |
|---|---|
| `not_found` | file, folder, window, process, job, game, drive or medium does not exist |
| `busy` | somebody else is using it: a backup is running, the game is running, an Alcohol wizard is open, file in use; from the client: server locked, or `lock` held by another; the machine was taken back at its tray menu (v38) |
| `timeout` | a program or window did not answer in time; from the client: the server did not |
| `refused` | not allowed: no access, protected process, folder outside `rm_roots`, target folder not empty, wrong password |
| `not_configured` | a setting is missing, for example `image_drive` or the target folder of the backup |
| `bad_request` | wrong or missing arguments, a name that fits several things |
| `unknown_op` | the server does not know the op (too old) |
| `unreachable` | only from the client: no connection, or it broke |
| `failed` | everything else |

## Data streams

Ops that carry file contents run in three steps:

- **put**: client `{"op": "put", "path", "size", "name", "mkdir"}`, server `{"ok": true, "ready": true, "target"}`, client sends `size` bytes in frames (256 KB), server `{"ok": true, "size", "sha256", "target"}`. The data goes to `<target>.part` first and is renamed at the end. After `ready` the server takes all `size` bytes before it reports an error (since v34).
- **get**: client `{"op": "get", "path"}`, server `{"ok": true, "ready": true, "size"}`, then the frames, then `{"ok": true, "size", "sha256"}`. Exactly `size` bytes are sent, also if the file grows meanwhile; if it gets shorter the rest is zeros and the last answer is an error (since v34).
- **shot** (`source`, `jpeg`, `note` since v33): like get, the payload is zlib-compressed BGR rows (24 bit, `stride` from the first answer, top row first). The client turns it into a PNG. `source` in the request picks the way: `auto` (default), `hook` (the frame of the game in front, copied by the FPS counter, an error if there is none) or `gdi` (the screen). With `hwnd` or `region` it is always `gdi`. `jpeg` (1 to 100) asks for a JPEG with that quality as payload, the answer then has `"format": "jpeg"`. The first answer names the way taken as `source` (`hook` or `gdi`), and as `note` why a game in front gave no frame.
- **update**: client `{"op": "update", "size", "sha256"}`, server `{"ok": true, "ready": true}`, client sends the new `xpserver.exe`, server `{"ok": true, "restarting": true}` and hands over to the new version.

## ping

`{"op": "ping"}` returns `version`, `sha256` (of the running exe), `kind` (`"net"` for the .NET server, missing on the old Python server), `runtime`, `host`, `os`, `script`, `cwd`, `time`, `supervised`.

## start, job (v32)

`{"op": "start", "exe": "D:\\Game\\game.exe", "args": ["-window"], "cwd": null}` starts the exe directly (no `cmd.exe`) in its own Windows job object. `args` is a list, the server does the quoting. Without `cwd` the exe's folder is used; an exe without a path is searched the way Windows does. Answer: `id` (`j1`, `j2`, ...), `pid` (of the program itself), `exe`, `dir` (folder with `stdout.txt`, `stderr.txt` and `job.json`).

`{"op": "job", "id": "j1", "tail": 20, "kill": false}` returns `state`, `exit`, `pid`, `exe`, `args`, `cwd`, `started`, `seconds` (run time), `procs` (`pid` and `name` of every process still alive in the job, children included), `dir`, and `stdout` and `stderr` with `path`, `size` and the last `lines`. `state` describes the program itself, not its children: `running`, `exited` (`exit` is signed like in `run`, an access violation is `0xC0000005` = -1073741819), `killed` (by `kill`) or `lost` (it ended while no server was running, `exit` is `null`). `kill: true` ends all processes of the job first and only answers once none is left. Without `id` the answer is `jobs`, a list of all jobs without the output fields.

The newest 50 jobs are kept, running ones are never deleted.

`limit` in `start` (v37): seconds after which the server ends the job with all its children, 0 or missing means never. It also holds after a restart of the server and when the client is gone. The rows of `job` carry `limit` and `expired` (`true` if that is how it ended, `state` is `killed` then).

## hold, release (v38)

`{"op": "hold", "owner": "re-nfsu", "minutes": 30, "reason": "crash test"}` takes the machine for one user, or renews the own hold. `owner` is one word of at most 64 characters (letters, digits, `_`, `.`, `-`), `minutes` counts on the clock of the server (default 60, at most a week), `reason` is optional. Of several clients asking at once exactly one wins. Without `owner` the op only tells who has it.

`{"op": "release", "owner": "re-nfsu", "force": false}` ends the hold, `force` also that of somebody else. Releasing a free machine is no error.

Both answer `held`: `null` or `owner` (`null`: an older client is just taking it), `reason`, `minutes`, `since` and `until` (`YYYY-MM-DD hh:mm:ss`, local time), `left` (seconds) and `local`. If somebody else has the machine, the answer is an error with the code `busy` and `held`.

`local` is `true` when the person at the machine took it back in the tray menu (owner `am-XP`, reserved). Until then `hold` and `release` answer `busy`, also with `force`, and so do `click`, `press`, `settext`, `key`, `type`, `focus`, `close`, `winmove`, `mount`, `eject`, `start`, `run` with `detach`, `install` (except `detect_only`) and `uninstall` with `run`.

The state is in memory and in `C:\xpctl\lock\owner.txt` (`name start minutes reason`), so it survives a restart and older clients, which make that folder with `run`, take part. The server removes it when its time is up (since v37): age of `owner.txt` on the server's clock against the minutes in it, ten minutes for a folder without `owner.txt`. Jobs over their limit are ended first.

## manifest (v34)

`{"op": "manifest", "path": "C:\\Games\\X", "only": ["game.exe", "Data\\a.dat"]}` lists everything below a folder, the client compares it for `sync` and `fetch`. `only` (optional) limits the md5 to these names, the other files get `null`; without it every file is hashed. Known md5 come from the cache of the server (path, size and time must match).

Answer: `exists` (`false` and empty lists if the folder is missing), `files` with `name` (relative, with `\`), `size`, `mtime` (`YYYY-MM-DD hh:mm:ss`, local time) and `md5`, or `name` and `error` for a file that cannot be read, `dirs` and `links` (relative names; links are junctions and are not entered) and `errors` (`name`, `error`: folders that cannot be read). More than 50000 files are an error.

## crash (v35)

`{"op": "crash", "since": 3600, "exe": "game.exe"}` returns what Windows knows about programs that died. `since` is a number (seconds back from now) or a local time `YYYY-MM-DD[ hh:mm[:ss]]`, default 24 hours. `exe` is a file name or a path, without it everything counts. Answer:

- `crashes` from `drwtsn32.log`, oldest first: `exe`, `pid`, `time`, `code` (`"0xC0000005"`), `name` (NTSTATUS name or `null`), `address`, `module`, `module_path`, `offset` (relative to the module), `function` (nearest symbol), `fault` (instruction), `stack` (at most 20 lines of the thread that crashed). `module` and `offset` are `null` if the address is in no module.
- `events`: `time`, `log`, `source`, `id`, `text`, and where the event has them `exe`, `module`, `offset`, `code`, `name`, `address`, `function`, `dll` (missing DLL of an Application Popup).
- `jobs`: rows as in the list of `job`, plus `code` and `name`. Without `exe` only jobs with an exit code other than 0 or a lost one.
- `dump`: `path`, `size`, `time`, `exe`, `pid`, or `null`. `exe` and `pid` are `null` if the dump fits no crash in the log. With `exe` in the request only a dump of that program is returned. Fetch it with `get`.
- `imports`: `exe`, `modules` (files read), `dlls` (`dll`, `by`), `functions` (`dll`, `function`, by ordinal `"#12"`, `by`), `broken` (`path`, `why`), or `null` if no exe is known.
- `since`, `log` (path of `drwtsn32.log`), `setup` (is `setup` active) and `notes` (what could not be read).

`{"op": "crash", "action": "setup"}` returns `dumps`, `backup` and `first` (`false` if it was active already, the first backup is kept). `{"op": "crash", "action": "undo"}` returns `restored` (number of registry values) and `dumps`.

## savebackup (v21)

`{"op": "savebackup", "games": ["d2"], "dest": "Z:\\saves", "list": false, "dialog": true}` backs up the save folders of the games in `client/save-locations.json` on the XP machine. All fields are optional: without `games` every known game, without `dest` the configured target folder (`savetarget`), `list` only shows what would be backed up, `dialog: false` shows no progress window.

Errors that stop everything come back as `{"ok": false, "error": ...}`: unknown game, no target folder configured, target folder does not exist, a backup is already running. Otherwise `{"ok": true, "dest": ..., "list": ..., "games": [...]}` with one entry per game: `game`, `title`, `status` (`neu` = new zip, `unverändert` = unchanged, `leer` = empty, `nicht installiert` = not installed, `fehler` = error, with `list`: `installiert`), plus where known `save_dir`, `install_dir`, `version`, `zip` (new or newest zip), `files`, `size`, `zip_size`, `running` (game processes running during the backup), `pruned` (old zips deleted because a game has more than 50, oldest first; v22) and `error`.

## saverestore (v22)

`{"op": "saverestore", "game": "d2"}` lists the backups of one game in the target folder, newest first: `stands` with `name`, `path`, `when` (`YYYY-MM-DD hh:mm:ss`), `size`, `files` (`-1` if the zip is unreadable), plus `dest` and `save_dir`.

`{"op": "saverestore", "game": "d2", "zip": "2026-11-27_21-34", "dry_run": false}` restores one backup. `zip` is the file name or the start of its time stamp and has to match exactly one zip. `dest` works as with `savebackup`. Order: the game must not be running, the zip is read and checked completely (CRC of every entry, safe names, `info.json` belongs to this game), then the current save folder is backed up like `savebackup` (if that fails, nothing changes), then the folder is set to the zip's content and compared byte by byte. Files that exist now but are not in the zip are deleted (they are in the backup taken just before). `dry_run: true` only reports what would change and backs up nothing.

Answer: `game`, `title`, `zip`, `save_dir`, `dry_run`, `written` and `removed` (relative names), `same` (count of files already equal), `backup` (`status` and `zip` of the backup taken first), `verified`, and `zip_save_dir` if the zip was taken from a different folder. Errors as `{"ok": false, "error": ...}`; errors before writing end with "Nichts geändert.", errors after the backup name the backup zip.

## savetarget (v21)

`{"op": "savetarget"}` returns `dest` (target folder or `null`), `exists`, `games` (ids from `save-locations.json`) and `db_stand`. `{"op": "savetarget", "set": "Z:\\saves"}` sets the folder first (absolute path with drive letter or UNC, the folder does not have to exist yet; `""` removes it).

## wait (v31)

`{"op": "wait", "window": "Setup", "timeout": 120}` blocks and answers once. Conditions: `window` and `no_window` (regex on title or exe), `process` (name), `exit` (name, PID or, from v32, a job id from `start`; then `name` is the job id and `pid` is `null`), `file` (path, with `stable`: seconds without a change), `log` with `grep` (text or `/regex/`), `fps_above` (number). With several the first one that holds wins. `timeout` in seconds, default 60, 0 looks once.

Met: `{"ok": true, "met": true, "condition": "window", "seen": {...}, "waited": 3.25}`. `seen` depends on the condition: `hwnd`, `text`, `exe`, `pid` (`window`), empty (`no_window`), `name`, `pid` (`process`), `name`, `pid`, `was_running`, `exit` (`exit`; the exit code is `null` if unknown), `path`, `size` (`file`), `line`, `line_no` (`log`; 0 if only the last 4 MB were read), `fps`, `game`, `api`, `pid` (`fps_above`).

Timed out: `{"ok": true, "met": false, "last": {"window": "offen: ..."}, "waited": 120.0}`, `last` says per condition what was there instead. If the client closes the connection, the server stops waiting.
