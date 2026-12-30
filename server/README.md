# xpserver (server for Windows XP)

`xpserver.exe` runs on the XP machine as a tray icon and takes commands from `xpctl.py`. A single exe with no installation, built for .NET Framework 3.5. Windows XP does not ship with it: install `dotnetfx35.exe` from Microsoft once if it is missing (it shows up under Add or Remove Programs as "Microsoft .NET Framework 3.5").

The UI is in German on a German Windows and in English on any other. It can be switched at the top right of the setup dialog and later in the tray menu under Setup > Language (**As Windows**, **English**, **Deutsch**), at once and without a restart. The choice is stored in `HKCU\Software\xpctl\xpserver`, value `lang` (`en`, `de`, missing = as Windows); `--lang en` on the command line wins over it. The log file is written in the language of the window. Answers to the client stay as they are in either language: error texts are German, new clients read the `code`.

## Setup on the XP machine

1. Copy `xpserver.exe` into a folder, for example `C:\xpctl\`.
2. Double-click it.
3. The setup dialog asks for a password and the allowed network (prefilled with the machine's network). Autostart and the firewall rule are already ticked. Below stands the command for the other computer (`xpctl.py init NAME ADDRESS`), with a button that copies it. Click "Set up and start".

<img src="../docs/img/setup.png" width="480" alt="Setup dialog">

Done. The server starts by itself at the next login. If you prefer to set it up by hand: put `xpserver.json` and `xpctl.key` next to the exe, then no dialog appears.

Moving from the old Python server: run `./xpctl.py migrate` on the client (see `client/README.md`).

## The tray icon

| Color | Meaning |
|---|---|
| green | ready |
| yellow, with ring | working on a command |
| red | the last command failed (for 8 seconds) |
| grey | connections locked |

Left-click opens the live window: number of commands and errors, open connections, uptime, who holds the machine, activity over the last 30 minutes and the log as a table, newest on top. Each command is one row with its result: time, op, detail, sender and duration in ms, a failed one is red. Esc or × puts the window back into the tray.

| In the log | |
|---|---|
| click a column header | sort, click again for the other direction |
| Ctrl+F, "Errors only" | filter over op, detail and sender |
| Ctrl+C, Ctrl+A | copy the selected rows (columns apart by tabs), select all |
| double click, Enter | the full request and answer as JSON. Kept in memory for the newest 500 commands since the start, answers up to 16,000 characters, never for `productkey` |
| Ctrl+Tab, Ctrl+1 to Ctrl+4 | change the tab |

Options that were not given (`patterns=None`) are left out in the table; the log file and the request have them.

The "Games" tab lists the games the built-in version database knows, with installed and latest version: "patch out" first, then "unclear", "current" and "unknown" (desktop shortcut without a database entry). The list is there within a fraction of a second, the md5 check then runs in the background at lowest priority and pauses while a program runs fullscreen. "Check again" searches again. How the search works is described in `client/README.md` under "Game versions" (`xpctl gamecheck` shows the same list).

| In the list of games | |
|---|---|
| click a column header | sort, click again for the other direction |
| All, Patch out, Unclear, Unknown | show only these, "Unknown" includes games whose exe is missing |
| type letters | jump to the game |
| Enter, double click | start the game, through its desktop shortcut if it has one |
| right click, context menu key, Shift+F10 | start, open folder, details, copy the row, the path or the md5, back up the saves |

![Games tab](../docs/img/games.png)

The "Backup" tab backs up save games. At the top is the target folder: a local folder, a mapped network drive or a UNC path (`\\server\share`). It is stored in `HKCU\Software\xpctl\xpserver`, value `backup_dir`. The folder has to exist: if it doesn't (drive not connected, share unreachable), the backup stops and writes nothing. xpserver never creates the target folder, only one subfolder per game inside it. "Back up save games" writes one plain zip per installed game, `<game>\<game>_YYYY-MM-DD_HH-MM-SS.zip`, but only if a file changed since the last zip of that game. At most 50 zips per game are kept, older ones are deleted after a new zip (`SaveZips.Keep` in `Core/SaveZips.cs`). A window shows the progress; closing it does not stop the backup. Below, the tab lists the installed games with newest zip, its size, file count and save folder, sorted and searched like the games. Where the games keep their saves is in `client/save-locations.json`, embedded when building.

`xpctl saves backup` starts the same backup. The progress window then shows up in the bottom right corner without taking the focus, not on top of other windows, not at all while a program runs fullscreen, and closes itself 8 seconds after a successful run. Only one backup runs at a time; a second start (button or command) is refused because a backup is already running.

"Restore ..." in the row of a game (also Enter) opens the list of its backups. A dry run first shows how many files would be replaced or deleted, after confirming the current state is backed up and the save folder is set to the content of the chosen zip, then compared byte by byte. Refused while the game is running. The zips open in any zip tool, including the XP Explorer, so restoring by hand works without xpctl. Each zip contains the files with their path relative to the save folder and an `info.json` (game, exe version, original folders, time with UTC offset, size, change time and md5 per file). Before the final name the zip is written as `.part`, read back completely and checked (CRC of every entry).

![Backup tab](../docs/img/backup.png)

![Live window](../docs/img/live-window.png)

Right-click shows the menu:

<img src="../docs/img/tray-menu.png" width="230" alt="Tray icon menu">

- **Take the computer back for**: 30 minutes to 4 hours. Ends the lock of whoever has the machine (`xpctl.py lock`, shown above as "held by ...", also in the tray tip and in the overview) and refuses clicks, keys, mounts and program starts from the network with `busy` until the time is over. Reading and screenshots go on. **Give the computer back** ends it early. Programs that already run are not ended.
- **Lock connections**: new connections are refused, running commands finish. Handy when someone is sitting at the machine.
- **Notify on every command**: a balloon tip per command (off by default).
- **FPS counter in the game**: on/off, see below (on by default).
- **Setup**: autostart on/off, language, firewall rule, configuration, log file, open folder.
- **Restart**, **Quit**.

The server never steals focus and shows no balloon tips while a program runs fullscreen (games).

## FPS counter and screenshots

A small Fraps replacement: while a game runs, a yellow FPS number sits in the top left corner, below it a chart of the last 100 frame times. Bars are frame times, red bars are spikes (at least 1.5 times and 4 ms above the average). The number changes once per second, like in Fraps. It works with Direct3D 9, Direct3D 8, DirectDraw (which covers Direct3D 7 and older and most 2D games) and OpenGL.

In the game:

- **F12** moves the counter to the next corner: top left, top right, bottom right, bottom left, hidden. The corner is shared by all games until xpserver restarts.
- **F10** saves the current frame as a JPEG without the counter: `<exe>_YYYY-MM-DD_HH-MM-SS.jpg` (for example `speed_2026-11-29_14-47-53.jpg`), with `_2`, `_3` appended if a name already exists. The counter flashes white for a moment. Copying the frame takes a few milliseconds in the game, encoding happens in xpserver (about 200 ms for 1920x1080).
- Keys only count while the game window is in the foreground.

The "FPS" tab in the live window sets the screenshot folder, both keys (names like `F10`, `F11`, `Scroll`, `Pause`, or `off`), the exe names that never get a counter (separated by `;`, applies to games started afterwards) and the on/off switch. Below it shows the FPS of the game currently measured as a seven segment number, and the last messages. The screenshot folder follows the same rule as the backup folder: it has to exist, xpserver never creates it. Without it there is no screenshot, only an entry in the log.

![FPS tab](../docs/img/fps-tab.png)

`xpctl fps` shows the same number in the terminal, once per second. Nothing is written to disk except the screenshots: no benchmark log, no CSV.

Settings are stored in `HKCU\Software\xpctl\xpserver`: `fps_enabled` (DWORD, default 1), `shot_dir` (string), `fps_key_shot` and `fps_key_overlay` (virtual key codes, default `0x79` F10 and `0x7B` F12), `fps_blacklist` (string).

### How it gets into the game

The drawing happens in a native DLL inside the game process, `xpfps.dll` (source in [`native/`](native/)). It is embedded in `xpserver.exe` and written next to it at startup as `xpfps-<md5>.dll`. The checksum in the name means a running game that still holds an older version does not block an update; old versions are deleted once nothing uses them.

1. **Probe**: at startup xpserver runs `rundll32 xpfps-<md5>.dll,Probe` once (about 1 s). In that separate process the DLL creates a Direct3D 9, a Direct3D 8 and a DirectDraw object on a hidden window and records where `Present`, `Flip` and `Blt` live inside `d3d9.dll`, `d3d8.dll` and `ddraw.dll`, relative to the DLL, together with the timestamp and size of each file. A crashing driver only takes down that process. The result is in the log ("probe run").
2. **Global hook**: xpserver calls `SetWindowsHookEx` (`WH_GETMESSAGE` and `WH_CBT`, all threads). Windows then loads the DLL into every program with a window. It stays passive there: once per second at most it checks whether the program has one of the graphics DLLs loaded. Because many games load `d3d9.dll` only after creating their window and then pick up few messages, the first check also starts a short watcher thread that looks four times per second for 20 s.
3. **Redirect**: in a game it redirects `IDirect3DDevice9::Present`, `IDirect3DSwapChain9::Present`, `IDirect3DDevice8::Present`, `IDirectDrawSurface::Flip`, `IDirectDrawSurface::Blt` (only when copying at least half a frame to the primary surface) and `wglSwapBuffers`/`SwapBuffers`. XP system functions start with `mov edi, edi` and five padding bytes; the DLL uses that hot-patch area, so the switch is a single atomic 2-byte write even while the game is drawing. Only the system DLLs from the probe get redirected (full path, timestamp and size must match), a `d3d9.dll` in the game folder (ASI loader, wrapper) does not count; the system DLL it forwards to does. From that moment the DLL stays loaded until the game exits.
4. **Drawing**: the counter is a list of rectangles. Direct3D fills them with `Clear`, OpenGL with scissor and `glClear`, DirectDraw with a color-fill `Blt` (in 8-bit modes with the nearest palette entry). No textures, no shaders, no state the game has to restore, nothing to release on `Reset`.
5. **Screenshot**: Direct3D 9 copies the back buffer (`GetRenderTargetData`, multisampling is resolved first), OpenGL reads the back buffer, DirectDraw locks the surface. Direct3D 8 cannot read back its back buffer, so that frame is shown without the counter and the next frame reads the front buffer. The pixels go to xpserver through shared memory, xpserver writes the JPEG.
6. **`xpctl shot`** uses the same path without F10 (`Core/FrameRequest.cs`): xpserver puts the key code `0xE8`, which no keyboard has, into the shared memory in place of the screenshot key, presses it, takes the frame and puts the key back. The DLL needs no change for it and no screenshot folder has to be set. The game does get a key message with that code: a screen that waits for "any key" may take it as one.

Fraps 3.5.99 works the same way as far as can be seen from the outside: `fraps32.dll` exports `FrapsProcCBT` and `FrapsProcCALLWND`, so it also comes in through global window hooks (checked statically with `dumpbin` on the installer contents, Fraps was not run). How Fraps finds `Present` in the game was not checked.

Limits:

- A second overlay that redirects the same functions (RivaTuner Statistics Server, an older Fraps) blocks the counter: the log then says "already redirected by another program". Quit it or exclude the game there.
- A game in the exclusion list, `xpserver.exe`, `rundll32.exe` and `explorer.exe` never get a counter.
- Games with copy protection (SafeDisc, SecuROM) are untested so far. If one refuses to start with the counter on, put its exe into the exclusion list.
- Games that only write into the primary surface with `Lock` (some early DirectDraw games) are not counted.

## Configuration

`xpserver.json` next to `xpserver.exe` (other location: `--config` or `XPCTL_CONFIG`). Template: `xpserver.example.json`. Features that need an entry answer with an error of the form `nicht konfiguriert: ...` (not configured) without it.

| Key | Meaning | Without entry |
|---|---|---|
| `allow` | allowed networks (CIDR). Alternatively `--allow` or `XPCTL_ALLOW` (comma-separated) | setup dialog on start |
| `rm_roots` | folders where `rm` may delete without `--force` (the desktops are always allowed) | `rm` only with `--force` |
| `games_dir` | folder with the games, one subfolder per game (for `games`) | the exe's folder counts as the game folder |
| `cd_drive` | CD/DVD drive, for example `E:` | first CD drive |
| `image_drive` | virtual Alcohol drive, for example `G:` | `mount`/`unmount` report "not configured" |
| `alcohol_axcmd` | path to `AxCmd.exe` from Alcohol 120% | `mount`/`unmount` report "not configured" |
| `launcher_script` | your own VBS that mounts an image and starts an exe (arguments: image, folder, exe) | `lnk launcher` reports "not configured" |
| `launcher_backup_dir` | folder where `lnk launcher` backs up an existing shortcut | no backup |

Password, in this order: `--key-file FILE`, environment variable `XPCTL_KEY`, `xpctl.key` next to the exe, otherwise a dialog asks (with "Merken", remember).

More start options: `--port N` (default 5050), `--bind ADDRESS` (default 0.0.0.0), `--no-watchdog`, `--demo` (shows neutral values instead of machine name, IPs and path, for screenshots; the images here were made that way).

## Files next to the exe

| File | Contents |
|---|---|
| `xpserver.json` | configuration |
| `xpctl.key` | password (plain text, only for this machine) |
| `xpserver.log` | log of all commands (UTF-8, grows; can be deleted at any time). A command is written when it starts, its duration behind it when it ends (`  ls, 12 ms`): a command without that line did not finish |
| `xpserver-md5.tsv` | md5 cache for the game check (can be deleted, gets rebuilt) |
| `jobs\<id>\` | output, exit code and state of programs started with `start` (the newest 50) |
| `dumps\`, `state\crash-previous.json` | after `crash --setup`: dump and log of Dr. Watson, the old registry values |
| `xpserver.exe.bak` | only briefly during an update |
| `xpfps-<md5>.dll` | DLL of the FPS counter, written at startup from the exe (see above) |

## Update, crash, restart

- **Update** (`xpctl.py update` from the client): the server checks the checksum and that the file is an `xpserver.exe`, renames the running exe to `.bak`, puts the new one in place and starts it. Only once the new one is listening does the old one exit. If the new one does not come up within 30 seconds, it is stopped, the old exe is put back and the old version keeps listening.
- **Crash**: a second, invisible `xpserver.exe` process runs next to the server as a watchdog. If the server exits unexpectedly, the watchdog restarts it (at most three times in a row, then it gives up, see the log).
- Sockets are not inherited by child processes, so a program started with `run --detach` or `start` does not hold on to the port.
- **Jobs** (`start`): the job object has a name stored in `job.json`, and the started program holds a handle to it, so the new server finds it again after an update and after a crash.

## Security

- Traffic is **not encrypted**. Only run it in a trusted LAN, never on the internet.
- On request the server runs **arbitrary commands** and reads and writes files. Anyone who knows the password and sits in an allowed network has full control over the machine.
- Login via HMAC-SHA256 with a challenge in both directions, the password never goes over the wire.
- Without an allowed network the server does not start.

## Building it yourself

Needs only the [dotnet SDK](https://dotnet.microsoft.com/download) (6 or newer). Builds on macOS, Linux and Windows, the reference assemblies for .NET 3.5 come from NuGet.

    cd server
    ./build.sh            # -> server/dist/xpserver.exe (+ README.txt, LIESMICH.txt, xpserver.example.json)

Without the script: `dotnet build -c Release`, result in `bin/Release/net35/xpserver.exe`.

The FPS counter DLL is checked in ready-built as `native/xpfps.dll`, so `build.sh` needs no Windows toolchain. To change it you need Windows with Visual Studio 2022 and the components "MSVC v141 x86/x64 (14.16)" and "C++ Windows XP Support for VS 2017 (v141)" (brings the Windows SDK 7.1A):

    pwsh -File server\native\build.ps1 [-XpDlls FOLDER]

That builds `xpfps.dll`, the test `xpfps_tests.exe` (overlay layout, frame counting, both redirect methods on real machine code) and the test program `xpfps_test.exe`, runs the test, checks every file against the system DLLs of XP SP3 (`check-xp-imports.ps1`: every import must exist there, no static TLS) and copies the DLL to `native/xpfps.dll`. Commit that file together with the source. The XP DLLs are not in the repo, `check-xp-imports.ps1` says where to get them.

`xpfps_test.exe d3d9|d3d8|ddraw|ddflip|gl [seconds]` draws moving color fields with one API (`ddflip`: fullscreen 640x480 with flipping), with a deliberately slow frame every 2 seconds so the chart shows a spike.

## Layout

| Folder | Contents |
|---|---|
| `Core/` | startup and options (`Program.cs`), login and dispatch (`Net.cs`), frames on the wire (`Conn.cs`, tested by `tests/frame`), JSON (`Json.cs`), zip writer and reader for .NET 3.5 (`Zip.cs`), restoring a folder from a zip (`Restore.cs`, tested by `tests/restore`: `dotnet run --project server/tests/restore`), registry access modeled on Python's `winreg` (`Reg.cs`), child processes without a console window (`Proc.cs`), configuration, log, watchdog and update (`Supervisor.cs`), the rows of the live log (`LogTable.cs`, tested by `tests/log`), columns, order and search of the other lists (`Table.cs`, `GameTable.cs`, `SaveTable.cs`, tested by `tests/tables`) |
| `Ops/` | the commands, one file per group: `Core.cs` (ping, run, put, get, update), `Ui.cs`, `Inventory.cs`, `Shell.cs`, `Drives.cs`, `Files.cs`, `Crash.cs` (crash; parsers in `Core/CrashInfo.cs` and `Core/PeImports.cs`), `Job.cs` (start, job; the work is in `Core/Jobs.cs` and `Core/JobStore.cs`), `SaveBackup.cs` and `SaveRestore.cs` (save game backup and restore) |
| `Ui/` | tray icon, menu, live window, dialogs, first-run setup. `DarkList.cs` is the table of the window, a real virtual `ListView` with dark headers and scroll bar, for every list; `TableList<T>` in the same file shows a `Table<T>` |
| `tests/` | `parity.py` and test cases (`_answer` in a case is the recorded answer, replayed by `client/tests/fakeserver.py`) |
| `native/` | FPS counter: `xpfps/` (DLL, C++17 with the `v141_xp` toolset), `xpfps/tests/`, `testapp/`, `build.ps1`, the built `xpfps.dll`. The C# side is `Core/Fps.cs` and `Ui/DashboardFps.cs` |
| `legacy-python/` | the old Python server (reference for the port, no longer developed) |

A new command is a static method with an attribute, it is found via reflection at startup:

```csharp
[Op("hello")]
static J Hello(Conn c, Req r)
{
    return J.Ok("text", "Hello " + r.Str("name", "World"));
}
```

Rules for .NET 3.5 and for the response format are in [`PORTING.md`](PORTING.md).

### Temperature sources

`temps` queries all sources from `Ops/Temps.cs`. Built in:

| Source | Delivers | Needs |
|---|---|---|
| `acpi` | mainboard thermal zone with throttle and shutdown limits | ACPI BIOS with a thermal zone |
| `smart` | temperature of every hard disk and SSD (SMART 194/190) | IDE/SATA drives, admin rights |
| `nvidia` | GPU temperature | NVIDIA driver with `nvapi.dll` (from about 2007) |
| `hwinfo` | every temperature HWiNFO knows (CPU cores, chipset, GPU, drives) with names | HWiNFO running with "Shared Memory Support" |
| `speedfan` | temperatures from SpeedFan, numbered only | SpeedFan running |

If a source is missing, the reason is listed under `sources` in the response and the others still deliver. A new source is a class:

```csharp
public class MySource : TempSource
{
    public override string Name { get { return "mine"; } }
    public override void Read(List<J> into)
    {
        // not available: throw new Unavailable("reason");
        into.Add(Temps.Sensor(Name, "Sensor name", "cpu", 42.0));
    }
}
```

plus an entry in `Temps.Sources`. In the client, add it to the `TEMP_SOURCES` list (only used for the help text).

### uxtheme patch

`uxtheme` (`Ops/UxTheme.cs`, byte logic in `Core/UxThemePatch.cs`) makes `CheckThemeFileSignature` in `uxtheme.dll` 6.0.2900.5512 return success (8 bytes at file offset `0x19925`: `8B FF 55 8B EC 83 EC 1C` becomes `B8 00 00 00 00 C2 04 00`, then the PE checksum is recalculated). Actions: `status`, `patch`, `restore`; only the known original (md5 `7a2cc3719b255e6b5d74396183b7715b`) and the patched file (md5 `86e76eb58d8ada5fc537c1bb58fb112c`) are accepted.

Replacement order: back up the original to `C:\xpctl\backup\uxtheme-6.0.2900.5512.dll` (md5 checked), stage the new file in `C:\xpctl\staging\`, replace `system32\dllcache` and `ServicePackFiles\i386` immediately (not loaded there, write next to it, verify md5, `File.Replace`), then schedule `system32\uxtheme.dll` with `MoveFileEx(MOVEFILE_DELAY_UNTIL_REBOOT | MOVEFILE_REPLACE_EXISTING)`. The entry in `PendingFileRenameOperations` is processed by smss before winlogon and Windows File Protection start, so the loaded DLL is never renamed or overwritten and WFP never sees a half state. The op never reboots.

### Out-of-band fallback (XP no longer reaches the desktop)

The patch is only swapped in at the next boot, so this is the moment it can go wrong: logon hangs, Explorer crashes in a loop, or xpserver is not reachable. A foreign, unsigned style cannot do harm without the patch (the signature check rejects it and the old style stays). With the patch, a broken `.msstyles` can crash `explorer.exe` or the logon screen when it is applied or loaded at the next logon. Work from the least to the most invasive step:

1. **Emergency exit while xpserver still answers:** `xpctl visualstyle classic` switches visual styles off in the running session (Windows Classic), then `xpctl visualstyle status`. `xpctl visualstyle restore-previous` goes back to the style that was active before the last change (state in `C:\xpctl\state\`).
2. **Safe mode (F8 at boot, "Safe Mode"):** XP does not start the Themes service there, so no visual style is active (not verified on usagi). Log on, then either run `xpctl uxtheme restore` (needs xpserver; start it by hand, it is not a service) or reset the style by hand: `regedit`, `HKCU\Software\Microsoft\Windows\CurrentVersion\ThemeManager`, set `ThemeActive` to `0`. A logon that hangs only because of a broken style usually works again after that. Check with `xpctl visualstyle status` or by looking at the registry value.
3. **Recovery Console** (XP SP3 setup CD or ISO, boot it, press `R`, pick the installation, administrator password). `copy C:\xpctl\backup\uxtheme-6.0.2900.5512.dll C:\WINDOWS\system32\uxtheme.dll` and answer `J` (German) or `Y` to overwrite. Do the same for the cache copies: `copy C:\xpctl\backup\uxtheme-6.0.2900.5512.dll C:\WINDOWS\system32\dllcache\uxtheme.dll` and `copy C:\xpctl\backup\uxtheme-6.0.2900.5512.dll C:\WINDOWS\ServicePackFiles\i386\uxtheme.dll`. Then `exit`. If the backup file is missing, take `uxtheme.dll` from the original SP3 CD (`I386\UXTHEME.DL_`, expand it with `expand`).
4. **Booting from the network:** if there is no setup CD at hand, boot the recovery tools from a PXE menu (the author's homelab has one with the XP setup, so the Recovery Console works without a disc). That setup is not part of this repo.

Why the order of the patch is safe: `dllcache` and `ServicePackFiles` are replaced first, `system32` last and only at boot, so Windows File Protection never restores the old file behind your back, and the Recovery Console steps above undo exactly what `uxtheme patch` did. After any of these, run `xpctl uxtheme status` and check that all three copies report `original`.

### visualstyle

`visualstyle` (`Ops/VisualStyle.cs`, pure logic in `Core/VisualStyleState.cs`) applies a `.msstyles` file in the running session, without logoff, reboot or the Display Properties dialog. Actions: `status` (read only), `apply PATH [color] [size]` (defaults `NormalColor`, `NormalSize`), `restore-previous`, `classic` (visual styles off, the emergency exit). Request fields: `action`, `path`, `color`, `size`.

Method: the undocumented export `SetSystemVisualStyle` of `uxtheme.dll`, ordinal 65 (no name in the export table), called with `HRESULT __stdcall (LPCWSTR file, LPCWSTR color, LPCWSTR size, DWORD flags)`. Verified against the real 6.0.2900.5512 file and `uxtheme.pdb` (`~/development/projects/themeloom-fixtures`): the PDB has `_SetSystemVisualStyle@16` at RVA `0x2C2A5`, the export table lists ordinal 65 at that RVA, the function takes four stack arguments (`ret 0x10`), checks file, color and size with `IsBadStringPtrW` (color and size may be NULL), loads the style, calls `CThemeServices::ApplyTheme(file, flags, NULL)` (the same function the export `ApplyTheme@12`, ordinal 4, wraps) and closes the file. `ApplyTheme` itself writes `ThemeActive`, `DllName`, `ColorName` and `SizeName` under `HKCU\Software\Microsoft\Windows\CurrentVersion\ThemeManager` (via `RegOpenCurrentUser`, so the user of the xpserver process) unless flag bit `0x10` is set, and tells the running windows through the Themes service. File NULL turns visual styles off (`ThemeActive` 0, the names stay). `tests/visualstyle` checks the ordinal, the RVA and the argument layout against the real DLL.

Why not the alternatives: writing `ThemeManager` and broadcasting `WM_THEMECHANGED`/`WM_SETTINGCHANGE` does not change the style (the Themes service holds the loaded style, the registry is only a record; assumption, not measured); `EnableTheming` (ordinal 41) is per process; `themeui.dll` is what the Display Properties dialog uses and needs the dialog.

Not verified (assumption, to be checked on a real XP before relying on it): the exact HRESULT a failed signature check returns (the op reports whatever comes back), the meaning of flag bits 1, 2, 4 and 0x20 (the op always passes 0), and that a failed load leaves the registry untouched (the disassembly loads before `ApplyTheme` writes, and the op re-reads the registry after a failure and reports `registry_unchanged`). The export is only used if `system32\uxtheme.dll` reports file version 6.0.2900.5512, otherwise the op refuses. The call runs on a worker thread with a 60 s limit. The server must run in the interactive session of the user whose style should change, and the Themes service must be running (`status` shows `themes_service_start`, 2 = automatic).

State: before every change the current values are written to `C:\xpctl\state\visualstyle-previous.json` (moved into place only after success, so a failed apply keeps the older backup); the very first state also goes to `visualstyle-first.json` and is never overwritten. `restore-previous` applies the backup and stores the state before it as the new backup, so calling it twice toggles. The op never reboots and never writes a system file.

## Tests

`tests/parity.py` sends the same requests to two servers and compares the JSON responses field by field. That is how the port was checked against the old Python server (old server on 5050, new one on a test port):

    tests/parity.py --host 192.168.1.50 --a 5050 --b 5051 tests/cases/*.jsonl

The cases are JSON lines, `_ignore` hides fields that may change between two calls (free memory, time).

The protocol is described in [`../docs/protocol.md`](../docs/protocol.md).

`tests/lang` (`dotnet run` in that folder) reads the source and fails when a text of the window, the log or an error is missing in one language (`Core/Lang.cs`, tables in `Core/LangTexts.cs`). A text of the window stands in English in `T("...")` and gets its German line in `Lang.German`. A text that also travels in an answer or the log stands in German and gets its English line in `Lang.English`.

`tests/tables` (`dotnet run` in that folder) checks order, filter, jump by letters and the copied text of the lists of games and save games (`Core/Table.cs`).

`tests/holds` (`dotnet run` in that folder) lets 16 threads ask for the lock at once, 200 times, and checks expiry, older clients and the machine taken back (`Core/Holds.cs`).

`tests/wait` (`dotnet run` in that folder) checks every condition of the `wait` op and the time-out with stubbed probes and a stubbed clock (`Core/Wait.cs`; the real probes are in `Ops/Wait.cs`).

`tests/framerequest` (`dotnet run` in that folder) runs the frame request of `shot` against a stand-in for the DLL: one frame per request, slow frames, no frame, F10 back in place.

`tests/manifest` checks the `manifest` op and the md5 cache it shares with the game scan (`Core/Manifest.cs`, `Core/Md5Cache.cs`).

`tests/uxtheme` (`dotnet run` in that folder) checks the byte patch and the PE checksum with synthetic data, and with the real file if `~/development/projects/themeloom-fixtures/uxtheme-5512.dll` exists (the Microsoft file is never part of this repo).

`tests/crash` (`dotnet run` in that folder) checks the Dr. Watson parser and the import check of `crash`. `dotnet run -- --write DIR` writes three test programs for the XP machine: `null.exe` writes to address 0, `nodll.exe` needs a DLL that does not exist, `gdip.exe` needs `gdiplus.dll` without a manifest and has to end with 0.

`tests/jobs` (`dotnet run` in that folder) checks the job folder logic: ids, state file, output tail, argument quoting.

`tests/visualstyle` (`dotnet run` in that folder) checks the style state parsing, the JSON backup round trip and the HRESULT text, and with the real DLL that ordinal 65 sits at RVA `0x2C2A5` and reads four stack arguments.
