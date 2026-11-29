// Test für die API-unabhängige Logik der FPS-Anzeige: Zählung, Frametime-Verlauf, Spitzen, Aufbau der Rechtecke.
// 32-Bit-Konsolenprogramm, Exitcode 0 = alles grün. Läuft in tools/build.ps1 nach dem Bauen.
#include "xpfps/overlay.h"
#include "xpfps/patch.h"

#include <windows.h>
#include <cstdio>
#include <cstring>

using namespace xpfps;

namespace {

int g_failed = 0, g_checks = 0;

void check(bool ok, const char* what, int line) {
    ++g_checks;
    if (!ok) {
        ++g_failed;
        std::printf("FEHLER Zeile %d: %s\n", line, what);
    }
}
#define CHECK(x) check((x), #x, __LINE__)

bool inside(const DrawList& l, int w, int h) {
    for (int c = 0; c < kColorCount; ++c)
        for (int i = 0; i < l.count[c]; ++i) {
            const Rect& r = l.rects[c][i];
            if (r.x < 0 || r.y < 0 || r.x + r.w > w || r.y + r.h > h) return false;
        }
    return true;
}

void bounds(const DrawList& l, int* x0, int* y0, int* x1, int* y1) {
    *x0 = *y0 = 1 << 30;
    *x1 = *y1 = -1;
    for (int c = 0; c < kColorCount; ++c)
        for (int i = 0; i < l.count[c]; ++i) {
            const Rect& r = l.rects[c][i];
            if (r.x < *x0) *x0 = r.x;
            if (r.y < *y0) *y0 = r.y;
            if (r.x + r.w > *x1) *x1 = r.x + r.w;
            if (r.y + r.h > *y1) *y1 = r.y + r.h;
        }
}

void testFps() {
    Stats s;
    CHECK(s.fps() == 0);
    double t = 1000;
    for (int i = 0; i <= 60; ++i, t += 1000.0 / 60) s.frame(t);
    CHECK(s.fps() == 60);
    CHECK(s.count() == 60);
    CHECK(s.frametime(0) > 16.6f && s.frametime(0) < 16.7f);
    for (int i = 0; i < 30; ++i, t += 1000.0 / 30) s.frame(t);
    CHECK(s.fps() == 60);  // ändert sich erst nach der vollen Sekunde
    for (int i = 0; i < 31; ++i, t += 1000.0 / 30) s.frame(t);
    CHECK(s.fps() == 30);
    CHECK(s.frametime(0) > 33.3f && s.frametime(0) < 33.4f);
    CHECK(s.frametime(s.count()) == 0);  // außerhalb
    CHECK(s.count() == 121);  // 122 Bilder, das erste hat keine Frametime

    // lange Pause: Verlauf beginnt neu, keine Riesenspitze
    s.frame(t + 5000);
    CHECK(s.count() == 0);
    s.frame(t + 5016);
    CHECK(s.count() == 1 && s.frametime(0) > 15.9f && s.frametime(0) < 16.1f);
}

void testSpike() {
    CHECK(!isSpike(17, 16.7f));
    CHECK(!isSpike(24, 16.7f));   // 1,44x
    CHECK(isSpike(30, 16.7f));
    CHECK(!isSpike(9, 5));        // 1,8x, aber nur 4 ms mehr: kein Ausreißer bei hohen FPS
    CHECK(isSpike(10, 5));
    CHECK(!isSpike(10, 0));
}

void testBuild() {
    Stats s;
    double t = 0;
    for (int i = 0; i < 200; ++i, t += (i % 50 == 0 ? 60.0 : 1000.0 / 60)) s.frame(t);
    DrawList l;

    build(s, 4, false, 1024, 768, l);
    CHECK(l.total() == 0);  // aus

    for (int corner = 0; corner < 4; ++corner) {
        build(s, corner, false, 1024, 768, l);
        CHECK(inside(l, 1024, 768));
        CHECK(l.count[kChartBg] == 1);
        CHECK(l.count[kBar] + l.count[kSpike] == kBars);
        CHECK(l.count[kSpike] >= 1);  // die eingestreuten 60-ms-Bilder
        CHECK(l.count[kText] > 0 && l.count[kText] == l.count[kShadow]);
        CHECK(l.count[kTextFlash] == 0);
        int x0, y0, x1, y1;
        bounds(l, &x0, &y0, &x1, &y1);
        int s3 = scale(768);
        if (corner == 0) CHECK(x0 == 2 * s3 && y0 == 2 * s3);
        if (corner == 1) CHECK(x1 == 1024 - 2 * s3 && y0 == 2 * s3);
        if (corner == 2) CHECK(x1 == 1024 - 2 * s3 && y1 == 768 - 2 * s3);
        if (corner == 3) CHECK(x0 == 2 * s3 && y1 == 768 - 2 * s3);
    }

    build(s, 0, true, 640, 480, l);
    CHECK(l.count[kText] == 0 && l.count[kTextFlash] > 0);
    CHECK(inside(l, 640, 480));

    build(s, 0, false, 32, 32, l);  // zu klein: nichts
    CHECK(l.total() == 0);

    // "8" besteht aus 5 Zeilen: 3 volle, 2 mit zwei Punkten = 7 Rechtecke
    Stats eight;
    double u = 0;
    for (int i = 0; i <= 8; ++i, u += 125) eight.frame(u);
    CHECK(eight.fps() == 8);
    build(eight, 0, false, 640, 480, l);
    CHECK(l.count[kText] == 7);

    CHECK(scale(240) == 2 && scale(480) == 3 && scale(768) == 4 && scale(1080) == 6 && scale(4000) == 8);
}

// Umleiten an echtem Code: int add(int a, int b) als Maschinencode in ausführbarem Speicher,
// einmal mit Hotpatch-Prolog (5 Füllbytes + mov edi, edi), einmal ohne (Trampolin).
using AddFn = int(__cdecl*)(int, int);
AddFn g_original = nullptr;
int __cdecl detour(int a, int b) { return g_original(a, b) * 10; }

void testPatch(bool hotpatchable) {
    const uint8_t body[] = {0x55, 0x8B, 0xEC, 0x8B, 0x45, 0x08, 0x03, 0x45, 0x0C, 0x5D, 0xC3};
    auto* mem = static_cast<uint8_t*>(VirtualAlloc(nullptr, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE));
    CHECK(mem != nullptr);
    if (mem == nullptr) return;
    // weit weg vom Testprogramm, damit ein falsch berechneter rel32 nicht zufällig passt
    uint8_t* fn = mem + 64;
    size_t n = 0;
    if (hotpatchable) {
        std::memset(fn - 5, 0x90, 5);
        fn[n++] = 0x8B;
        fn[n++] = 0xFF;
    }
    std::memcpy(fn + n, body, sizeof(body));
    auto add = reinterpret_cast<AddFn>(fn);
    CHECK(add(2, 3) == 5);
    const char* why = nullptr;
    void* original = nullptr;
    CHECK(xpfps::patch::install(fn, reinterpret_cast<const void*>(&detour), &original, &why));
    g_original = reinterpret_cast<AddFn>(original);
    CHECK(g_original != nullptr);
    if (g_original == nullptr) return;
    CHECK(g_original(2, 3) == 5);  // Original bleibt aufrufbar
    CHECK(add(2, 3) == 50);        // Aufruf landet in der Umleitung
    if (hotpatchable) {
        CHECK(fn[0] == 0xEB && fn[1] == 0xF9 && original == fn + 2);
        CHECK(!xpfps::patch::install(fn, reinterpret_cast<const void*>(&detour), &original, &why));  // zweimal: abgelehnt
    }
    VirtualFree(mem, 0, MEM_RELEASE);
}

}  // namespace

int main() {
    testPatch(true);
    testPatch(false);
    testFps();
    testSpike();
    testBuild();
    std::printf("%d Prüfungen, %d Fehler\n", g_checks, g_failed);
    return g_failed == 0 ? 0 : 1;
}
