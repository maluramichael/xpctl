// Gemeinsamer Ablauf pro Bild: Zeit messen, Tasten abfragen, Anzeige bauen, Screenshot übergeben.
#include "xpfps/xpfps.h"

#include <cstdarg>
#include <cstdio>
#include <cstring>

namespace xpfps {

Shared* g_shared = nullptr;
char g_exe[64] = "";

namespace {

DWORD g_tls = TLS_OUT_OF_INDEXES;  // dynamisches TLS (TlsAlloc): statisches TLS kann XP in nachgeladenen DLLs nicht
volatile LONG g_frameLock = 0;
Stats g_stats;
DrawList g_list;
double g_freq = 0;
bool g_keyShotDown = false, g_keyOverlayDown = false;
int g_flash = 0;
DWORD g_lastPublish = 0;

HANDLE g_shotHandle = nullptr;     // Mapping des letzten Screenshots, bis xpserver ihn abgeholt hat
uint8_t* g_shotView = nullptr;
LONG g_shotMine = 0;
DWORD g_shotTick = 0;
int g_shotW = 0, g_shotH = 0;
char g_shotName[64];
char g_stamp[32];

double nowMs() {
    LARGE_INTEGER c;
    if (g_freq == 0) {
        LARGE_INTEGER f;
        QueryPerformanceFrequency(&f);
        g_freq = static_cast<double>(f.QuadPart) / 1000.0;
    }
    QueryPerformanceCounter(&c);
    return static_cast<double>(c.QuadPart) / g_freq;
}

bool foreground() {
    DWORD pid = 0;
    HWND w = GetForegroundWindow();
    if (w == nullptr) {
        return false;
    }
    GetWindowThreadProcessId(w, &pid);
    return pid == GetCurrentProcessId();
}

// Flanke: true genau beim Drücken. Bit 0 ("seit der letzten Abfrage gedrückt") fängt auch Tipper, die kürzer
// als ein Bild sind (bei 20 FPS dauert ein Bild 50 ms). prime: nur abfragen, damit alte Drücke nicht zählen.
bool pressed(uint32_t vk, bool& down, bool prime) {
    if (vk == 0 || vk > 254) {
        return false;
    }
    SHORT state = GetAsyncKeyState(static_cast<int>(vk));
    bool now = (state & 0x8000) != 0;
    bool edge = !prime && !down && (now || (state & 1));
    down = now;
    return edge;
}

bool g_primed = false;

void releaseShot(bool force) {
    if (g_shotHandle == nullptr) {
        return;
    }
    bool done = g_shared != nullptr && g_shared->shotAck - g_shotMine >= 0;
    if (done || force || GetTickCount() - g_shotTick > 30000) {
        CloseHandle(g_shotHandle);
        g_shotHandle = nullptr;
    }
}

}  // namespace

void appendf(char* buffer, size_t size, const char* fmt, ...) {
    size_t used = strlen(buffer);
    if (used + 1 >= size) {
        return;
    }
    va_list ap;
    va_start(ap, fmt);
    _vsnprintf(buffer + used, size - used - 1, fmt, ap);
    va_end(ap);
    buffer[size - 1] = 0;
}

void event(const char* fmt, ...) {
    if (g_shared == nullptr) {
        return;
    }
    char text[252];
    int n = _snprintf(text, sizeof(text) - 1, "%s: ", g_exe[0] ? g_exe : "?");
    va_list ap;
    va_start(ap, fmt);
    _vsnprintf(text + n, sizeof(text) - 1 - n, fmt, ap);
    va_end(ap);
    text[sizeof(text) - 1] = 0;
    LONG seq = InterlockedIncrement(&g_shared->eventSeq);
    Event& e = g_shared->events[seq % 16];
    memcpy(e.text, text, sizeof(text));
    MemoryBarrier();
    InterlockedExchange(&e.seq, seq);
}

Guard::Guard() {
    if (g_tls == TLS_OUT_OF_INDEXES) {
        // erster Aufruf kommt aus dem Hook-Setup (ein Thread), danach nur noch lesen
        g_tls = TlsAlloc();
    }
    nested_ = TlsGetValue(g_tls) != nullptr;
    if (!nested_) {
        TlsSetValue(g_tls, reinterpret_cast<void*>(1));
    }
}

Guard::~Guard() {
    if (!nested_) {
        TlsSetValue(g_tls, nullptr);
    }
}

FrameOut onFrame(const char* api, int width, int height) {
    FrameOut out = {false, false, &g_list};
    if (g_shared == nullptr || InterlockedCompareExchange(&g_frameLock, 1, 0) != 0) {
        return out;
    }
    double t = nowMs();
    g_stats.frame(t);
    releaseShot(false);

    DWORD tick = GetTickCount();
    if (tick - g_lastPublish >= 250) {
        g_lastPublish = tick;
        g_shared->livePid = GetCurrentProcessId();
        g_shared->fps = static_cast<uint32_t>(g_stats.fps());
        g_shared->frames = g_stats.frames();
        lstrcpynA(g_shared->liveExe, g_exe, sizeof(g_shared->liveExe));
        lstrcpynA(g_shared->liveApi, api, sizeof(g_shared->liveApi));
        g_shared->liveTick = tick;
    }

    if (g_shared->enabled) {
        if (foreground()) {
            bool prime = !g_primed;
            g_primed = true;
            if (pressed(g_shared->keyOverlay, g_keyOverlayDown, prime)) {
                g_shared->corner = (g_shared->corner + 1) % kCorners;
            }
            if (pressed(g_shared->keyShot, g_keyShotDown, prime)) {
                if (g_shared->shotDir[0] == 0) {
                    event("Screenshot: kein Ordner eingestellt (xpserver, Reiter FPS)");
                } else {
                    SYSTEMTIME st;
                    GetLocalTime(&st);
                    _snprintf(g_stamp, sizeof(g_stamp), "%04u-%02u-%02u_%02u-%02u-%02u", st.wYear, st.wMonth, st.wDay,
                              st.wHour, st.wMinute, st.wSecond);
                    out.shot = true;
                    g_flash = 20;
                }
            }
        }
        int corner = static_cast<int>(g_shared->corner);
        if (corner < 4) {
            build(g_stats, corner, g_flash > 0 && !out.shot, width, height, g_list);
            out.draw = g_list.total() > 0;
        }
        if (g_flash > 0 && !out.shot) {
            --g_flash;
        }
    }
    InterlockedExchange(&g_frameLock, 0);
    return out;
}

uint8_t* shotBegin(int w, int h) {
    if (g_shared == nullptr || w <= 0 || h <= 0 || w > 8192 || h > 8192) {
        return nullptr;
    }
    releaseShot(false);
    if (g_shotHandle != nullptr || g_shared->shotAck != g_shared->shotSeq) {
        // xpserver speichert noch (oder läuft nicht): nach 10 s gilt der alte Auftrag als verloren
        if (GetTickCount() - g_shotTick < 10000) {
            event("Screenshot verworfen: der vorige wird noch gespeichert");
            return nullptr;
        }
        releaseShot(true);
    }
    static LONG counter = 0;
    _snprintf(g_shotName, sizeof(g_shotName), "xpctl_xpfps_shot_%lu_%ld", GetCurrentProcessId(), ++counter);
    DWORD bytes = static_cast<DWORD>(w) * static_cast<DWORD>(h) * 4;
    g_shotHandle = CreateFileMappingA(INVALID_HANDLE_VALUE, nullptr, PAGE_READWRITE, 0, bytes, g_shotName);
    if (g_shotHandle == nullptr) {
        event("Screenshot: kein Speicher für %dx%d", w, h);
        return nullptr;
    }
    g_shotView = static_cast<uint8_t*>(MapViewOfFile(g_shotHandle, FILE_MAP_WRITE, 0, 0, bytes));
    if (g_shotView == nullptr) {
        CloseHandle(g_shotHandle);
        g_shotHandle = nullptr;
        event("Screenshot: kein Speicher für %dx%d", w, h);
        return nullptr;
    }
    g_shotW = w;
    g_shotH = h;
    g_shotTick = GetTickCount();
    return g_shotView;
}

void shotCommit() {
    if (g_shotView == nullptr) {
        return;
    }
    UnmapViewOfFile(g_shotView);
    g_shotView = nullptr;
    lstrcpynA(g_shared->shotMap, g_shotName, sizeof(g_shared->shotMap));
    lstrcpynA(g_shared->shotExe, g_exe, sizeof(g_shared->shotExe));
    lstrcpynA(g_shared->shotStamp, g_stamp, sizeof(g_shared->shotStamp));
    g_shared->shotW = static_cast<uint32_t>(g_shotW);
    g_shared->shotH = static_cast<uint32_t>(g_shotH);
    g_shared->shotPid = GetCurrentProcessId();
    MemoryBarrier();
    g_shotMine = InterlockedIncrement(&g_shared->shotSeq);
    g_shotTick = GetTickCount();
}

void shotAbort(const char* why) {
    if (g_shotView != nullptr) {
        UnmapViewOfFile(g_shotView);
        g_shotView = nullptr;
    }
    if (g_shotHandle != nullptr) {
        CloseHandle(g_shotHandle);
        g_shotHandle = nullptr;
    }
    event("Screenshot fehlgeschlagen: %s", why);
}

namespace {

int shiftOf(uint32_t mask) {
    int s = 0;
    while (mask != 0 && !(mask & 1)) {
        mask >>= 1;
        ++s;
    }
    return s;
}

int bitsOf(uint32_t mask) {
    int n = 0;
    for (; mask != 0; mask >>= 1) {
        n += mask & 1;
    }
    return n;
}

inline uint8_t expand(uint32_t v, int bits) {
    if (bits >= 8) {
        return static_cast<uint8_t>(v >> (bits - 8));
    }
    if (bits <= 0) {
        return 0;
    }
    // auf 8 Bit hochskalieren, sodass das Maximum 255 ergibt
    return static_cast<uint8_t>((v * 255 + ((1u << bits) - 1) / 2) / ((1u << bits) - 1));
}

}  // namespace

void convertMasked(const uint8_t* src, int pitch, int bpp, uint32_t rmask, uint32_t gmask, uint32_t bmask,
                   int w, int h, uint8_t* dst) {
    int rs = shiftOf(rmask), gs = shiftOf(gmask), bs = shiftOf(bmask);
    int rb = bitsOf(rmask), gb = bitsOf(gmask), bb = bitsOf(bmask);
    int bytes = bpp / 8;
    for (int y = 0; y < h; ++y) {
        const uint8_t* s = src + y * pitch;
        uint8_t* d = dst + y * w * 4;
        if (bpp == 32 && rmask == 0xFF0000 && gmask == 0xFF00 && bmask == 0xFF) {
            for (int x = 0; x < w; ++x) {
                d[x * 4] = s[x * 4];
                d[x * 4 + 1] = s[x * 4 + 1];
                d[x * 4 + 2] = s[x * 4 + 2];
                d[x * 4 + 3] = 255;
            }
            continue;
        }
        for (int x = 0; x < w; ++x) {
            uint32_t v = 0;
            memcpy(&v, s + x * bytes, bytes);
            d[x * 4] = expand((v & bmask) >> bs, bb);
            d[x * 4 + 1] = expand((v & gmask) >> gs, gb);
            d[x * 4 + 2] = expand((v & rmask) >> rs, rb);
            d[x * 4 + 3] = 255;
        }
    }
}

void convertPalette(const uint8_t* src, int pitch, const uint32_t* palette, int w, int h, uint8_t* dst) {
    for (int y = 0; y < h; ++y) {
        const uint8_t* s = src + y * pitch;
        uint8_t* d = dst + y * w * 4;
        for (int x = 0; x < w; ++x) {
            uint32_t e = palette[s[x]];  // PALETTEENTRY: peRed, peGreen, peBlue, peFlags
            d[x * 4] = static_cast<uint8_t>(e >> 16);
            d[x * 4 + 1] = static_cast<uint8_t>(e >> 8);
            d[x * 4 + 2] = static_cast<uint8_t>(e);
            d[x * 4 + 3] = 255;
        }
    }
}

bool moduleHeader(HMODULE module, uint32_t* timeDateStamp, uint32_t* sizeOfImage) {
    auto* base = reinterpret_cast<const uint8_t*>(module);
    auto* dos = reinterpret_cast<const IMAGE_DOS_HEADER*>(base);
    if (dos->e_magic != IMAGE_DOS_SIGNATURE) {
        return false;
    }
    auto* nt = reinterpret_cast<const IMAGE_NT_HEADERS32*>(base + dos->e_lfanew);
    if (nt->Signature != IMAGE_NT_SIGNATURE) {
        return false;
    }
    *timeDateStamp = nt->FileHeader.TimeDateStamp;
    *sizeOfImage = nt->OptionalHeader.SizeOfImage;
    return true;
}

void addTarget(ModuleInfo& m, HMODULE module, const void* address, Kind kind, uint16_t ver) {
    uintptr_t base = reinterpret_cast<uintptr_t>(module);
    uintptr_t a = reinterpret_cast<uintptr_t>(address);
    if (a < base || a - base >= m.sizeOfImage) {
        return;  // liegt nicht in der DLL (schon fremd umgeleitet?)
    }
    uint32_t rva = static_cast<uint32_t>(a - base);
    for (uint32_t i = 0; i < m.count; ++i) {
        if (m.targets[i].rva == rva && m.targets[i].kind == kind) {
            return;
        }
    }
    if (m.count < 16) {
        m.targets[m.count++] = Target{rva, static_cast<uint16_t>(kind), ver};
    }
}

}  // namespace xpfps
