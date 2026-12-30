xpserver for Windows XP
=======================

What you need: Windows XP with .NET Framework 3.5. XP does not come with it: if it is missing under
Control Panel > Add or Remove Programs, install "dotnetfx35.exe" from Microsoft once.

Setting it up:

1. Copy xpserver.exe into a folder, for example C:\xpctl\
2. Double-click xpserver.exe.
3. At the first start a window asks for a password and the allowed network. Click "Set up and start".
   That is all: password (xpctl.key), network (xpserver.json), autostart and firewall exception are done.

The language is that of Windows, German or English. You can change it at the top right of that window,
later in the menu under Setup > Language.

From then on there is an icon with ">_" at the bottom right.
  green  = ready
  yellow = working on a command
  red    = the last command failed
  grey   = connections locked

A click on the icon opens the live window with all commands. A right click shows the menu
(take the computer back, lock, autostart, firewall, log, restart, quit).

Important: whoever knows the password and sits in the allowed network has full control of this computer.
Use it in your own LAN only, never open it to the internet. The traffic is not encrypted.

Files next to xpserver.exe:
  xpserver.json   configuration (template: xpserver.example.json)
  xpctl.key       password (may be missing, then xpserver asks for it at the start)
  xpserver.log    log of all commands
