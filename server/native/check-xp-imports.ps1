# Kopie aus xp-gamefixes (tools/check-xp-imports.ps1, gleicher Autor), hier für server/native/build.ps1.
# Prüft jede gebaute DLL/ASI/EXE gegen die echten Windows-XP-SP3-Systemdateien:
#   - jede importierte Funktion (Name oder Ordinal) muss die XP-DLL exportieren,
#   - Maschine x86, Subsystem- und Betriebssystem-Version höchstens 5.x (sonst lädt XP das Modul nicht),
#   - DLL/ASI ohne statisches TLS (XP initialisiert es in nachgeladenen DLLs nicht).
# Header-Prüfungen gegen das SDK reichen nicht: FlsAlloc, InitializeSRWLock oder
# InitializeCriticalSectionEx rutschen durch und das Plugin scheitert erst auf usagi.
#
# -XpDlls: Ordner mit den Systemdateien einer XP-SP3-Installation, Standard .local\xpdlls (nicht im Repo).
#   Aus der XP-CD: 7z e <xp-sp3.iso> -o<dir> I386\KERNEL32.DL_ I386\USER32.DL_ ...
#   und dann je Datei: expand <dir>\KERNEL32.DL_ <dir>\kernel32.dll
#   Auf beast liegt ein fertiger Satz in D:\development\projects\generals-netfix\.local\xpdlls
#   (dort dbghelp-xpsp3.dll.bak als dbghelp.dll nehmen, mss32/binkw32 gehören zum Spiel).
# -Files: zu prüfende Dateien, Standard alle .dll/.asi/.exe in bin\.
# Exitcode 1 listet alles, was XP fehlt.
param(
	[string]$XpDlls = (Join-Path (Split-Path -Parent $PSScriptRoot) ".local\xpdlls"),
	[string[]]$Files
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

if (-not $Files) {
	$Files = Get-ChildItem (Join-Path $root "bin") -File |
		Where-Object { $_.Extension -in ".dll", ".asi", ".exe" } | ForEach-Object FullName
}
if (-not $Files) { throw "Keine Dateien zum Prüfen (erst tools\build-xp.ps1)" }
if (-not (Test-Path (Join-Path $XpDlls "kernel32.dll"))) { throw "XP-DLLs fehlen in $XpDlls" }

$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -products * -property installationPath
$dumpbin = Get-ChildItem "$vs\VC\Tools\MSVC\*\bin\Hostx86\x86\dumpbin.exe" | Select-Object -First 1 -ExpandProperty FullName
if (-not $dumpbin) { throw "dumpbin nicht gefunden" }

$exportCache = @{}
function Get-Exports([string]$dll) {
	if ($exportCache.ContainsKey($dll)) { return $exportCache[$dll] }
	$path = Join-Path $XpDlls $dll
	$exports = $null
	if (Test-Path $path) {
		$exports = @{}
		foreach ($line in (& $dumpbin /nologo /exports $path)) {
			if ($line -match '^\s+(\d+)\s+[0-9A-F]+\s+(?:[0-9A-F]{8}\s+)?([A-Za-z_?@$][\w?@$]*)') {
				$exports[$Matches[2]] = 1; $exports["#" + $Matches[1]] = 1
			}
			elseif ($line -match '^\s+(\d+)\s+[0-9A-F]{8}\s+\[NONAME\]') { $exports["#" + $Matches[1]] = 1 }
		}
		if ($exports.Count -eq 0) { throw "Keine Exporte gelesen aus $path" }
	}
	$exportCache[$dll] = $exports
	return $exports
}

$failed = $false
foreach ($file in $Files) {
	$name = Split-Path -Leaf $file
	$problems = @()

	# Kopf: Maschine, Versionen, TLS
	$headers = & $dumpbin /nologo /headers $file
	if (-not ($headers -match '^\s+14C machine \(x86\)')) { $problems += "keine x86-Datei" }
	foreach ($kind in "operating system", "subsystem") {
		$line = $headers -match "^\s+(\d+)\.(\d+) $kind version" | Select-Object -First 1
		if (-not $line -or $line -notmatch '^\s+(\d+)\.(\d+)') { $problems += "$kind version nicht lesbar"; continue }
		if ([int]$Matches[1] -gt 5) { $problems += "$kind version $($Matches[1]).$($Matches[2]) (XP braucht 5.x)" }
	}
	$isDll = [bool]($headers -match '^\s+DLL$')
	$tls = $headers -match '^\s+[0-9A-F]+ \[\s*([0-9A-F]+)\] RVA \[size\] of Thread Storage Directory' | Select-Object -First 1
	if ($isDll -and $tls -and $tls -match '\[\s*([0-9A-F]+)\]' -and [Convert]::ToInt32($Matches[1], 16) -ne 0) {
		$problems += "statisches TLS in einer DLL (thread_local/__declspec(thread) entfernen)"
	}

	# Importe
	$imports = [ordered]@{}
	$dll = $null
	foreach ($line in (& $dumpbin /nologo /imports $file)) {
		if ($line -match '^\s*Summary') { break }
		if ($line -match '^\s{4}(\S+\.dll)\s*$') { $dll = $Matches[1].ToLower(); if (-not $imports.Contains($dll)) { $imports[$dll] = @() }; continue }
		if (-not $dll) { continue }
		# Normale Importe: "Hint Name". Verzögert geladene: "Adresse Hint Name", davor Kopfzeilen wie
		# "00000001 Characteristics" oder "... Address of HMODULE", die keine Funktionen sind.
		if ($line -match '^\s+(?:[0-9A-F]+\s+){1,2}([A-Za-z_?@$][\w?@$]*)\s*$' -and $Matches[1] -ne 'Characteristics') { $imports[$dll] += $Matches[1] }
		elseif ($line -match '^\s+(?:[0-9A-F]+\s+)?Ordinal\s+(\d+)\s*$') { $imports[$dll] += "#" + $Matches[1] }
	}
	$total = 0
	foreach ($d in $imports.Keys) {
		$exports = Get-Exports $d
		if ($null -eq $exports) { $problems += "$d fehlt in $XpDlls"; continue }
		foreach ($fn in $imports[$d]) {
			$total++
			if (-not $exports.ContainsKey($fn)) { $problems += "${d}: $fn" }
		}
	}
	if ($total -eq 0) { $problems += "keine Importe gelesen" }

	if ($problems) {
		$failed = $true
		"FEHLT AUF XP  $name"
		$problems | ForEach-Object { "    $_" }
	}
	else {
		"ok  $name  ($total Importe aus $($imports.Count) DLLs)"
	}
}
if ($failed) { exit 1 }
"Alle Dateien laufen auf XP SP3 (geprüft gegen $XpDlls)."
exit 0
