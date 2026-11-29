# Baut die native DLL der FPS-Anzeige (xpfps.dll), den Test und die Testprogramme für Windows XP SP3
# (Release|Win32, MSBuild-Toolset v141_xp, Windows SDK 7.1A), lässt den Test laufen, prüft alles gegen die
# Systemdateien von XP (check-xp-imports.ps1) und legt die fertige DLL nach server/native/xpfps.dll.
# Diese Datei ist eingecheckt: server/build.sh bettet sie in xpserver.exe ein und braucht dafür kein Windows.
#   -XpDlls   Ordner mit den XP-SP3-DLLs (siehe check-xp-imports.ps1)
# Braucht VS 2022 mit "MSVC v141 x86/x64 (14.16)" und "C++ Windows XP Support for VS 2017 (v141)".
param([string]$XpDlls = "D:\development\projects\games\xp-gamefixes\.local\xpdlls")
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot

$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$msbuild = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find "MSBuild\**\Bin\MSBuild.exe" | Select-Object -First 1
if (-not $msbuild) { throw "MSBuild nicht gefunden (vswhere)" }

$projects = Get-ChildItem -Path $root -Recurse -Filter *.vcxproj | Where-Object { $_.FullName -notlike '*obj*' } | Sort-Object FullName
foreach ($p in $projects) {
	"== $($p.FullName.Substring($root.Length + 1))"
	& $msbuild $p.FullName /nologo /v:minimal /m /p:Configuration=Release /p:Platform=Win32
	if ($LASTEXITCODE) { "Build fehlgeschlagen: $($p.Name)"; exit $LASTEXITCODE }
}

"== Test"
& (Join-Path $root "bin\xpfps_tests.exe")
if ($LASTEXITCODE) { "Test fehlgeschlagen"; exit 1 }

"== XP-Importprüfung"
$files = Get-ChildItem (Join-Path $root "bin") -File | Where-Object { $_.Extension -in ".dll", ".exe" } | ForEach-Object FullName
& (Join-Path $root "check-xp-imports.ps1") -XpDlls $XpDlls -Files $files
if ($LASTEXITCODE) { exit $LASTEXITCODE }

Copy-Item (Join-Path $root "bin\xpfps.dll") (Join-Path $root "xpfps.dll") -Force
"fertig: $(Join-Path $root 'xpfps.dll')"
exit 0
