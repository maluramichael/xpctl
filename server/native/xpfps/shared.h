// Gemeinsamer Speicher zwischen xpserver (legt ihn an, schreibt die Einstellungen), dem Probe-Lauf
// (rundll32 xpfps.dll,Probe: schreibt die Adressen der Present-/Flip-Funktionen) und der DLL in den Spielen
// (liest Einstellungen und Adressen, schreibt FPS, Meldungen und Screenshots).
// Feste Offsets: xpserver liest dieselben Felder in Core/Fps.cs (Konstanten dort gleich halten).
#pragma once

#include <windows.h>
#include <cstddef>
#include <cstdint>

#define XPFPS_MAP_NAME "xpctl_xpfps"
#define XPFPS_MAGIC 0x31504658u  // "XFP1"
#define XPFPS_VERSION 1u
#define XPFPS_SIZE 8192u

namespace xpfps {

enum Kind : uint16_t {
    kD9Present = 1,    // IDirect3DDevice9::Present
    kD9SwapPresent,    // IDirect3DSwapChain9::Present
    kD8Present,        // IDirect3DDevice8::Present
    kDdFlip,           // IDirectDrawSurface*::Flip (ver = Interface 1, 2, 3, 4, 7)
    kDdBlt,            // IDirectDrawSurface*::Blt
};

enum Module { kModD3d9 = 0, kModD3d8, kModDdraw, kModCount };

enum ProbeState : uint32_t { kProbeNone = 0, kProbeRunning, kProbeDone, kProbeFailed };

#pragma pack(push, 4)
struct Target {
    uint32_t rva;
    uint16_t kind;
    uint16_t ver;
};

struct ModuleInfo {             // 400 Bytes
    uint32_t timeDateStamp;     // aus dem PE-Kopf: nur dieselbe Datei bekommt die Hooks
    uint32_t sizeOfImage;
    uint32_t count;
    Target targets[16];
    char path[260];
};

struct Event {                  // 256 Bytes
    volatile LONG seq;          // zuletzt gesetzt: erst Text, dann seq
    char text[252];
};

struct Shared {
    uint32_t magic;             // 0
    uint32_t version;           // 4
    uint32_t size;              // 8
    volatile uint32_t enabled;  // 12  0 = Anzeige aus (Hooks bleiben, zeichnen aber nichts)
    volatile uint32_t keyShot;  // 16  virtueller Tastencode, Standard VK_F10
    volatile uint32_t keyOverlay;  // 20 Standard VK_F12
    volatile uint32_t corner;   // 24  0 oben links, 1 oben rechts, 2 unten rechts, 3 unten links, 4 aus
    volatile uint32_t probeState;  // 28
    volatile uint32_t livePid;  // 32
    volatile uint32_t liveTick; // 36  GetTickCount der letzten Messung
    volatile uint32_t fps;      // 40
    volatile LONG eventSeq;     // 44
    volatile LONG shotSeq;      // 48  Spiel: Screenshot liegt bereit
    volatile LONG shotAck;      // 52  xpserver: fertig gespeichert (= shotSeq)
    uint32_t shotW;             // 56
    uint32_t shotH;             // 60
    uint32_t shotPid;           // 64
    uint32_t frames;            // 68  Bilder seit Start des Spiels (für xpctl fps)
    uint8_t reserved1[128 - 72];
    char shotDir[272];          // 128
    char blacklist[1024];       // 400  Exe-Namen klein, durch ; getrennt
    char liveExe[64];           // 1424
    char liveApi[16];           // 1488
    char shotMap[64];           // 1504 Name des Mappings mit den Pixeln (BGRA, oben zuerst)
    char shotExe[64];           // 1568
    char shotStamp[32];         // 1632 JJJJ-MM-TT_hh-mm-ss, Zeit des Tastendrucks
    char probeLog[512];         // 1664
    Event events[16];           // 2176
    uint8_t reserved2[6400 - 6272];
    ModuleInfo modules[kModCount];  // 6400
};
#pragma pack(pop)

static_assert(sizeof(ModuleInfo) == 400, "ModuleInfo");
static_assert(offsetof(Shared, frames) == 68, "frames");
static_assert(offsetof(Shared, shotDir) == 128, "shotDir");
static_assert(offsetof(Shared, blacklist) == 400, "blacklist");
static_assert(offsetof(Shared, liveExe) == 1424, "liveExe");
static_assert(offsetof(Shared, liveApi) == 1488, "liveApi");
static_assert(offsetof(Shared, shotMap) == 1504, "shotMap");
static_assert(offsetof(Shared, shotExe) == 1568, "shotExe");
static_assert(offsetof(Shared, shotStamp) == 1632, "shotStamp");
static_assert(offsetof(Shared, probeLog) == 1664, "probeLog");
static_assert(offsetof(Shared, events) == 2176, "events");
static_assert(offsetof(Shared, modules) == 6400, "modules");
static_assert(sizeof(Shared) <= XPFPS_SIZE, "size");

}  // namespace xpfps
