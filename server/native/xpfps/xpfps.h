// Interne Schnittstelle der DLL: gemeinsamer Ablauf pro Bild, Meldungen an xpserver, Screenshot-Übergabe.
#pragma once

#include "xpfps/overlay.h"
#include "xpfps/shared.h"

#include <windows.h>
#include <cstdint>

namespace xpfps {

extern Shared* g_shared;  // nullptr, solange xpserver keinen gemeinsamen Speicher angelegt hat
extern char g_exe[64];    // Exe-Name dieses Prozesses, klein

// Meldung an xpserver (landet dort im Log). printf-Format.
void event(const char* fmt, ...);

// Pro Thread: true, solange der Thread schon in einem unserer Hooks steckt (z. B. Device::Present ruft
// intern SwapChain::Present, oder unser eigenes Blt landet wieder im Blt-Hook).
class Guard {
public:
    Guard();
    ~Guard();
    bool nested() const { return nested_; }

private:
    bool nested_;
};

struct FrameOut {
    bool draw;              // Anzeige zeichnen
    bool shot;              // Screenshot wurde angefordert (vor dem Zeichnen aufnehmen)
    const DrawList* list;
};

// Einmal pro gezeigtem Bild aufrufen, vor dem Original-Present/Flip/Swap.
FrameOut onFrame(const char* api, int width, int height);

// Screenshot: Puffer für w*h Pixel BGRA (32 Bit, oberste Zeile zuerst). nullptr: geht gerade nicht (Grund gemeldet).
// Danach genau einmal shotCommit oder shotAbort.
uint8_t* shotBegin(int w, int h);
void shotCommit();
void shotAbort(const char* why);

// Pixel mit Farbmasken (16/24/32 Bit) in BGRA umrechnen. src zeigt auf Pixel (x0, y0).
void convertMasked(const uint8_t* src, int pitch, int bpp, uint32_t rmask, uint32_t gmask, uint32_t bmask,
                   int w, int h, uint8_t* dst);
// 8 Bit mit Palette (256 Einträge 0x00BBGGRR wie PALETTEENTRY).
void convertPalette(const uint8_t* src, int pitch, const uint32_t* palette, int w, int h, uint8_t* dst);

// Hooks je API. Liefern die Zahl der gesetzten Hooks.
int hookD3d9(HMODULE module, const ModuleInfo& info);
int hookD3d8(HMODULE module, const ModuleInfo& info);
int hookDdraw(HMODULE module, const ModuleInfo& info);
int hookGl(HMODULE opengl32);

// Probe-Teile (laufen in rundll32, nie im Spiel). Hängen Text an log an.
void probeD3d9(HWND window, ModuleInfo& out, char* log, size_t logSize);
void probeD3d8(HWND window, ModuleInfo& out, char* log, size_t logSize);
void probeDdraw(HWND window, ModuleInfo& out, char* log, size_t logSize);

// Gemeinsame Helfer
void appendf(char* buffer, size_t size, const char* fmt, ...);
bool moduleHeader(HMODULE module, uint32_t* timeDateStamp, uint32_t* sizeOfImage);
void addTarget(ModuleInfo& m, HMODULE module, const void* address, Kind kind, uint16_t ver);

// Aufruf einer COM-Methode über den Vtable-Index (für D3D8, dessen Header nicht im Windows SDK liegt).
template <class R, class... A>
R vcall(void* object, int index, A... args) {
    using Fn = R(__stdcall*)(void*, A...);
    return reinterpret_cast<Fn>((*reinterpret_cast<void***>(object))[index])(object, args...);
}

}  // namespace xpfps
