// Einstieg der DLL.
// xpserver setzt mit SetWindowsHookEx einen systemweiten WH_GETMESSAGE- und WH_CBT-Hook auf XpfpsMsgProc/XpfpsCbtProc.
// Windows lädt die DLL dadurch in jeden GUI-Prozess. Dort passiert erst beim Aufruf der Hook-Prozedur etwas,
// höchstens einmal pro Sekunde: Ist d3d9.dll, d3d8.dll, ddraw.dll oder opengl32.dll geladen, werden die
// Present-/Flip-/Swap-Funktionen umgeleitet und die DLL bleibt bis zum Prozessende geladen.
// Die Adressen kommen aus dem Probe-Lauf (rundll32 xpfps.dll,Probe), den xpserver beim Start ausführt: der legt
// in einem eigenen Prozess Devices an und merkt sich die Funktionen relativ zur DLL. Im Spiel wird dann nur noch
// gerechnet, nie ein eigenes Device angelegt (so macht es auch Fraps, siehe server/README.md).
#include "xpfps/xpfps.h"

#include <cstring>

namespace xpfps {

namespace {

HMODULE g_self = nullptr;
HANDLE g_map = nullptr;
volatile LONG g_checking = 0;
DWORD g_lastCheck = 0;
int g_state = 0;  // 0 noch nicht geprüft, 1 ausgenommen, 2 Kandidat
bool g_done[kModCount] = {};
bool g_glDone = false;
bool g_pinned = false;

const char* const kModuleNames[kModCount] = {"D3D9", "D3D8", "DirectDraw"};

void readExeName() {
    char path[MAX_PATH] = "";
    GetModuleFileNameA(nullptr, path, sizeof(path));
    const char* base = strrchr(path, '\\');
    base = base ? base + 1 : path;
    lstrcpynA(g_exe, base, sizeof(g_exe));
    CharLowerA(g_exe);
}

// list: Exe-Namen durch ; , oder Leerzeichen getrennt, ohne Groß/Klein
bool listed(const char* list, const char* exe) {
    size_t n = strlen(exe);
    const char* p = list;
    while (*p) {
        while (*p == ';' || *p == ',' || *p == ' ' || *p == '\r' || *p == '\n') ++p;
        const char* start = p;
        while (*p && *p != ';' && *p != ',' && *p != '\r' && *p != '\n') ++p;
        const char* end = p;
        while (end > start && end[-1] == ' ') --end;
        if (static_cast<size_t>(end - start) == n && _strnicmp(start, exe, n) == 0) return true;
    }
    return false;
}

bool openShared() {
    if (g_shared != nullptr) return true;
    if (g_map == nullptr) {
        g_map = OpenFileMappingA(FILE_MAP_ALL_ACCESS, FALSE, XPFPS_MAP_NAME);
        if (g_map == nullptr) return false;
    }
    auto* s = static_cast<Shared*>(MapViewOfFile(g_map, FILE_MAP_ALL_ACCESS, 0, 0, XPFPS_SIZE));
    if (s == nullptr) return false;
    if (s->magic != XPFPS_MAGIC || s->version != XPFPS_VERSION) {
        UnmapViewOfFile(s);
        CloseHandle(g_map);
        g_map = nullptr;
        return false;
    }
    g_shared = s;
    return true;
}

// Bevor ein Sprung auf uns zeigt: DLL festhalten. UnhookWindowsHookEx (xpserver beendet) würde sie sonst entladen.
void pin() {
    if (g_pinned) return;
    char path[MAX_PATH];
    if (GetModuleFileNameA(g_self, path, sizeof(path)) && LoadLibraryA(path) != nullptr) g_pinned = true;
}

void hookModules() {
    { Guard warm; }  // TLS-Index anlegen, bevor ein anderer Thread einen Hook betritt
    for (int i = 0; i < kModCount; ++i) {
        const ModuleInfo& info = g_shared->modules[i];
        if (g_done[i] || info.path[0] == 0 || info.count == 0) continue;
        HMODULE m = GetModuleHandleA(info.path);  // voller Pfad: eine gleichnamige DLL im Spielordner zählt nicht
        if (m == nullptr) continue;
        g_done[i] = true;
        uint32_t ts = 0, size = 0;
        if (!moduleHeader(m, &ts, &size) || ts != info.timeDateStamp || size != info.sizeOfImage) {
            event("%s: andere Version von %s als beim Probe-Lauf, keine Anzeige", kModuleNames[i], info.path);
            continue;
        }
        pin();
        if (!g_pinned) {
            event("%s: DLL lässt sich nicht festhalten, keine Anzeige", kModuleNames[i]);
            continue;
        }
        int n = i == kModD3d9 ? hookD3d9(m, info) : i == kModD3d8 ? hookD3d8(m, info) : hookDdraw(m, info);
        if (n > 0) event("Anzeige aktiv (%s, %d Hooks)", kModuleNames[i], n);
    }
    if (!g_glDone) {
        HMODULE gl = GetModuleHandleA("opengl32.dll");
        if (gl != nullptr) {
            g_glDone = true;
            pin();
            if (g_pinned) {
                int n = hookGl(gl);
                if (n > 0) event("Anzeige aktiv (OpenGL, %d Hooks)", n);
            }
        }
    }
}

volatile LONG g_watching = 0;

bool anyHooked() {
    for (int i = 0; i < kModCount; ++i) {
        if (g_done[i]) return true;
    }
    return g_glDone;
}

// Ein Durchgang: Prozess einordnen, geladene Grafik-DLLs umleiten. Liefert true, wenn ein Wächter sinnvoll ist.
bool checkNow() {
    if (InterlockedCompareExchange(&g_checking, 1, 0) != 0) return false;
    bool candidate = false;
    if (g_state == 0) {
        readExeName();
        // xpserver selbst, der Probe-Lauf und die Shell bekommen nie Hooks
        if (listed("xpserver.exe;rundll32.exe;explorer.exe", g_exe)) g_state = 1;
    }
    if (g_state != 1 && openShared()) {
        if (g_state == 0) g_state = listed(g_shared->blacklist, g_exe) ? 1 : 2;
        if (g_state == 2 && g_shared->probeState == kProbeDone) {
            hookModules();
            candidate = !anyHooked();
        }
    }
    InterlockedExchange(&g_checking, 0);
    return candidate;
}

// Wächter: Viele Programme laden d3d9.dll erst nach dem ersten Fenster und holen danach kaum noch Nachrichten ab,
// die Hook-Prozedur käme also nicht mehr dran. Der Thread schaut 20 s lang viermal pro Sekunde nach. Er hält eine
// eigene Referenz auf die DLL und gibt sie erst mit FreeLibraryAndExitThread ab, so kann sie unter ihm nicht entladen werden.
DWORD WINAPI watch(LPVOID) {
    for (int i = 0; i < 80 && !anyHooked(); ++i) {
        Sleep(250);
        checkNow();
    }
    InterlockedExchange(&g_watching, 0);
    FreeLibraryAndExitThread(g_self, 0);
}

void check() {
    if (g_state == 1) return;
    DWORD now = GetTickCount();
    if (g_lastCheck != 0 && now - g_lastCheck < 1000) return;
    g_lastCheck = now | 1;
    if (!checkNow() || InterlockedCompareExchange(&g_watching, 1, 0) != 0) return;
    char path[MAX_PATH];
    HMODULE ref = GetModuleFileNameA(g_self, path, sizeof(path)) ? LoadLibraryA(path) : nullptr;
    HANDLE t = ref ? CreateThread(nullptr, 0, watch, nullptr, 0, nullptr) : nullptr;
    if (t != nullptr) {
        CloseHandle(t);
    } else {
        if (ref) FreeLibrary(ref);
        InterlockedExchange(&g_watching, 0);
    }
}

// Probe-Teile einzeln absichern: stürzt ein Treiber ab, fehlen nur diese Ziele
template <class F>
void guarded(F probe, HWND w, ModuleInfo& m, char* log, size_t size, const char* name) {
    __try {
        probe(w, m, log, size);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        m.count = 0;
        appendf(log, size, "%s: Ausnahme %lX. ", name, GetExceptionCode());
    }
}

}  // namespace

}  // namespace xpfps

using namespace xpfps;

extern "C" LRESULT CALLBACK XpfpsMsgProc(int code, WPARAM w, LPARAM l) {
    check();
    return CallNextHookEx(nullptr, code, w, l);
}

extern "C" LRESULT CALLBACK XpfpsCbtProc(int code, WPARAM w, LPARAM l) {
    check();
    return CallNextHookEx(nullptr, code, w, l);
}

// rundll32 xpfps.dll,Probe
extern "C" void CALLBACK Probe(HWND, HINSTANCE, LPSTR, int) {
    readExeName();
    if (!openShared()) return;
    g_shared->probeState = kProbeRunning;
    WNDCLASSA wc = {};
    wc.lpfnWndProc = DefWindowProcA;
    wc.hInstance = g_self;
    wc.lpszClassName = "xpfps_probe";
    RegisterClassA(&wc);
    HWND w = CreateWindowA("xpfps_probe", "xpfps", WS_POPUP, 0, 0, 64, 64, nullptr, nullptr, g_self, nullptr);
    static ModuleInfo found[kModCount];
    static char log[512];
    memset(found, 0, sizeof(found));
    log[0] = 0;
    if (w == nullptr) {
        appendf(log, sizeof(log), "kein Fenster. ");
    } else {
        guarded(probeD3d9, w, found[kModD3d9], log, sizeof(log), "d3d9");
        guarded(probeD3d8, w, found[kModD3d8], log, sizeof(log), "d3d8");
        guarded(probeDdraw, w, found[kModDdraw], log, sizeof(log), "ddraw");
        DestroyWindow(w);
    }
    memcpy(g_shared->modules, found, sizeof(found));
    lstrcpynA(g_shared->probeLog, log, sizeof(g_shared->probeLog));
    MemoryBarrier();
    g_shared->probeState = kProbeDone;
}

BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, LPVOID) {
    if (reason == DLL_PROCESS_ATTACH) {
        g_self = instance;
        DisableThreadLibraryCalls(instance);
    }
    return TRUE;
}
