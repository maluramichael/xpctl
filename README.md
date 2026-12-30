# <img src="docs/img/symbol.png" width="40" align="top"> xpctl

<!-- links:start -->
[![Support me on Ko-fi](https://malura.de/assets/badge/kofi.svg)](https://malura.de/go/kofi?ref=xpctl)
[![Check out my page](https://malura.de/assets/badge/malura.svg)](https://malura.de/go/site?ref=xpctl)
[![Join the Discord](https://malura.de/assets/badge/discord.svg)](https://malura.de/go/discord?ref=xpctl)
<!-- links:end -->

Project page with the backstory and how it works: [malura.de/en/projects/xpctl](https://malura.de/en/projects/xpctl) (German: [malura.de/projekte/xpctl](https://malura.de/projekte/xpctl))

Remote control for Windows XP machines from your terminal. Built for retro PCs: start programs and installers, transfer files, read and operate windows, read the registry and system settings, arrange desktop shortcuts, mount CD images, back up CDs, install drivers, identify game versions, edit save games and back them up as zip files.

| Live window: commands, errors, activity, log | Games tab: installed vs. latest version of every known game |
|---|---|
| ![xpserver live window](docs/img/live-window.png) | ![xpserver games tab](docs/img/games.png) |

The games tab checks every game the built-in version database knows (found via the GOG registry, registry hints and desktop shortcuts), matches it by file size first and confirms with an MD5 in the background. On the XP test machine (156 executables) the first run takes 2 s, every further run about 0.3 s. Same list in the terminal: `./xpctl.py gamecheck`.

**In-game FPS counter**, a small Fraps replacement built into the server: a yellow FPS number in a corner of the game, a chart of the last 100 frame times below it (spikes in red), F12 moves it to the next corner or hides it, F10 saves a JPEG without the counter. Works with Direct3D 9, Direct3D 8, DirectDraw (also Direct3D 7 and older) and OpenGL. Nothing is logged to disk except the screenshots. Details in [`server/README.md`](server/README.md#fps-counter-and-screenshots).

| Need for Speed Underground (Direct3D 9, 1920x1080) | Test program: Direct3D 9, Direct3D 8, DirectDraw, OpenGL |
|---|---|
| ![FPS counter in NFS Underground](docs/img/fps-nfsu.jpg) | ![FPS counter with all four APIs](docs/img/fps-apis.png) |

The client speaks English, German with `--lang de` or `XPCTL_LANG=de`. The window on the XP machine takes the language of Windows, German or English, and can be switched in its setup.

Two parts:

| Part | Runs on | What |
|---|---|---|
| [`server/`](server/) | Windows XP | `xpserver.exe`: tray icon with a live window, .NET 3.5, a single file, no installation |
| [`client/`](client/) | macOS, Linux, Windows | `xpctl.py`: a single Python script with no dependencies (Python 3.9+) |

## Five-minute setup

**On the XP machine**

1. Build `xpserver.exe`: `cd server && ./build.sh` (needs only the [dotnet SDK](https://dotnet.microsoft.com/download), works on macOS, Linux and Windows). Result: `server/dist/xpserver.exe`.
   The XP machine needs .NET Framework 3.5 (Windows XP does not ship with it, the installer is `dotnetfx35.exe` from Microsoft).
2. Put it in a folder, for example `C:\xpctl\`, and double-click it.
3. In the setup dialog, choose a password and click "Einrichten und starten" (set up and start). Network, autostart and firewall are prefilled.

**On your own machine**

    git clone https://github.com/maluramichael/xpctl && cd xpctl/client
    ./xpctl.py init retro 192.168.1.50          # name and address of the XP machine, asks for the password
    export XPCTL_MACHINE=retro                  # or -m retro before every command
    ./xpctl.py run ver
    ./xpctl.py sysinfo

All commands: [`client/README.md`](client/README.md). Server, tray icon, configuration, updates: [`server/README.md`](server/README.md).

Still running the old Python server (`xpserver.py` + `xpserver.bat`)? `./xpctl.py migrate` switches the XP machine over to `xpserver.exe` in one step.

Bugs, questions, ideas: come to the [Discord](https://malura.de/go/discord?ref=xpctl).

## Security

The server runs arbitrary commands on request. Anyone who knows the password and sits in an allowed network has full control over the XP machine. Traffic is not encrypted. The login uses HMAC-SHA256 challenge-response, so the password never goes over the wire. Only run it in your own LAN, never expose it to the internet.

## Folders

| Path | Contents |
|---|---|
| `client/` | `xpctl.py`, save game formats (`savegames/`) with tests, game version and copy protection databases, example for desktop groups |
| `server/` | Source of `xpserver.exe` (C#), `build.sh`, example config, tests, the old Python server under `legacy-python/`, the native DLL of the FPS counter under `native/` (C++, built on Windows, checked in as `native/xpfps.dll`) |
| `docs/` | [Protocol](docs/protocol.md) |
| `tools/` | `wpchanger.pyw`: small wallpaper changer for the XP machine (`pythonw wpchanger.pyw FOLDER`, a random BMP every 30 minutes) |

## License

MIT, see `LICENSE`.
