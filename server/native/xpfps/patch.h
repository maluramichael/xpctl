// Funktionsanfang auf eine eigene Funktion umleiten, während andere Threads die Funktion vielleicht gerade ausführen.
// 1. Hotpatch (bevorzugt): XP-Systemfunktionen beginnen mit "mov edi, edi" (8B FF) und haben davor 5 Füllbytes.
//    Dort kommt ein jmp rel32 hin, dann ersetzt ein atomarer 2-Byte-Schreibvorgang das 8B FF durch "jmp short -7".
//    Das Original ist dann einfach target + 2.
// 2. Sonst Trampolin: ganze Befehle bis 5 Bytes kopieren (Decoder aus xp-gamefixes/core/hook.cpp, gleicher Autor).
#pragma once

namespace xpfps::patch {

// original bekommt die aufrufbare Originalfunktion. error (optional): Grund bei false.
bool install(void* target, const void* detour, void** original, const char** error);

}  // namespace xpfps::patch
