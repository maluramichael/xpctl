// DirectDraw (auch Direct3D 7 und älter): IDirectDrawSurface*::Flip und Blt auf die Primärfläche.
// Ein Bild zählt bei jedem Flip und bei jedem Blt, der mindestens die Hälfte der Quellfläche auf die
// Primärfläche kopiert (kleine Blts sind Teil-Updates und kein neues Bild).
// Gezeichnet wird mit Blt + DDBLT_COLORFILL; bei 8 Bit mit Palette (viele Strategiespiele) wird je Farbe der
// nächstliegende Paletteneintrag genommen.
#include "xpfps/patch.h"
#include "xpfps/xpfps.h"

#include <initguid.h>  // IID_IDirectDrawSurface* hier definieren (nur in dieser Datei)
#include <ddraw.h>

namespace xpfps {

namespace {

// Die Methoden-Indizes sind in allen Surface-Versionen gleich, deshalb Aufrufe über IDirectDrawSurface7.
using Surf = IDirectDrawSurface7;
using FlipFn = HRESULT(__stdcall*)(Surf*, Surf*, DWORD);
using BltFn = HRESULT(__stdcall*)(Surf*, RECT*, Surf*, RECT*, DWORD, DDBLTFX*);

const int kSlots = 8;
FlipFn g_flip[kSlots];
BltFn g_blt[kSlots];

// Breite/Höhe: erst mit DDSURFACEDESC2 (Version 4/7), sonst mit der alten, kürzeren Struktur
bool surfaceSize(Surf* s, int* w, int* h) {
    DDSURFACEDESC2 d = {};
    d.dwSize = sizeof(DDSURFACEDESC2);
    if (FAILED(s->GetSurfaceDesc(&d))) {
        d = DDSURFACEDESC2{};
        d.dwSize = sizeof(DDSURFACEDESC);
        if (FAILED(s->GetSurfaceDesc(&d))) return false;
    }
    *w = static_cast<int>(d.dwWidth);
    *h = static_cast<int>(d.dwHeight);
    return true;
}

bool lockRead(Surf* s, DDSURFACEDESC2* d) {
    *d = DDSURFACEDESC2{};
    d->dwSize = sizeof(DDSURFACEDESC2);
    if (SUCCEEDED(s->Lock(nullptr, d, DDLOCK_WAIT | DDLOCK_READONLY, nullptr))) return true;
    *d = DDSURFACEDESC2{};
    d->dwSize = sizeof(DDSURFACEDESC);
    return SUCCEEDED(s->Lock(nullptr, d, DDLOCK_WAIT | DDLOCK_READONLY, nullptr));
}

// Palette der Primärfläche (8-Bit-Modi), 256 Einträge als 0x00BBGGRR
bool readPalette(Surf* primary, Surf* other, uint32_t* out) {
    IDirectDrawPalette* pal = nullptr;
    if (FAILED(primary->GetPalette(&pal)) || pal == nullptr) {
        if (other == nullptr || FAILED(other->GetPalette(&pal)) || pal == nullptr) return false;
    }
    PALETTEENTRY e[256] = {};
    bool ok = SUCCEEDED(pal->GetEntries(0, 0, 256, e));
    pal->Release();
    if (!ok) return false;
    for (int i = 0; i < 256; ++i) {
        out[i] = e[i].peRed | (e[i].peGreen << 8) | (e[i].peBlue << 16);
    }
    return true;
}

int shiftOf(uint32_t m) {
    int s = 0;
    while (m && !(m & 1)) { m >>= 1; ++s; }
    return s;
}

uint32_t pack(uint32_t rgb24, const DDPIXELFORMAT& pf) {
    uint32_t r = (rgb24 >> 16) & 0xFF, g = (rgb24 >> 8) & 0xFF, b = rgb24 & 0xFF;
    auto part = [](uint32_t v, uint32_t mask) {
        int s = shiftOf(mask);
        uint32_t max = mask >> s;
        return ((v * max + 127) / 255) << s;
    };
    return part(r, pf.dwRBitMask) | part(g, pf.dwGBitMask) | part(b, pf.dwBBitMask);
}

uint32_t nearest(uint32_t rgb24, const uint32_t* pal) {
    int r = (rgb24 >> 16) & 0xFF, g = (rgb24 >> 8) & 0xFF, b = rgb24 & 0xFF;
    uint32_t best = 0;
    int bestD = 1 << 30;
    for (int i = 0; i < 256; ++i) {
        int pr = pal[i] & 0xFF, pg = (pal[i] >> 8) & 0xFF, pb = (pal[i] >> 16) & 0xFF;
        int d = (pr - r) * (pr - r) * 3 + (pg - g) * (pg - g) * 4 + (pb - b) * (pb - b) * 2;
        if (d < bestD) { bestD = d; best = static_cast<uint32_t>(i); }
    }
    return best;
}

void capture(Surf* src, Surf* primary, const RECT& r) {
    DDPIXELFORMAT pf = {};
    pf.dwSize = sizeof(pf);
    if (FAILED(src->GetPixelFormat(&pf))) {
        event("Screenshot: Pixelformat nicht lesbar (DirectDraw)");
        return;
    }
    uint32_t pal[256];
    bool indexed = (pf.dwFlags & DDPF_PALETTEINDEXED8) != 0;
    if (indexed && !readPalette(primary, src, pal)) {
        event("Screenshot: keine Palette (DirectDraw, 8 Bit)");
        return;
    }
    if (!indexed && !(pf.dwFlags & DDPF_RGB)) {
        event("Screenshot: Pixelformat nicht unterstützt (DirectDraw)");
        return;
    }
    DDSURFACEDESC2 d;
    if (!lockRead(src, &d)) {
        event("Screenshot: Fläche nicht lesbar (DirectDraw)");
        return;
    }
    int w = r.right - r.left, h = r.bottom - r.top;
    uint8_t* dst = shotBegin(w, h);
    if (dst != nullptr) {
        int bpp = indexed ? 8 : static_cast<int>(pf.dwRGBBitCount);
        const uint8_t* p = static_cast<const uint8_t*>(d.lpSurface) + r.top * d.lPitch + r.left * (bpp / 8);
        if (indexed) convertPalette(p, d.lPitch, pal, w, h, dst);
        else convertMasked(p, d.lPitch, bpp, pf.dwRBitMask, pf.dwGBitMask, pf.dwBBitMask, w, h, dst);
        shotCommit();
    }
    src->Unlock(nullptr);
}

void draw(Surf* target, Surf* primary, int ox, int oy, int maxW, int maxH, const DrawList& list) {
    DDPIXELFORMAT pf = {};
    pf.dwSize = sizeof(pf);
    if (FAILED(target->GetPixelFormat(&pf))) return;
    bool indexed = (pf.dwFlags & DDPF_PALETTEINDEXED8) != 0;
    uint32_t pal[256];
    if (indexed && !readPalette(primary, target, pal)) return;
    if (!indexed && !(pf.dwFlags & DDPF_RGB)) return;
    for (int c = 0; c < kColorCount; ++c) {
        if (list.count[c] == 0) continue;
        DDBLTFX fx = {};
        fx.dwSize = sizeof(fx);
        uint32_t color = rgb(static_cast<Color>(c));
        fx.dwFillColor = indexed ? nearest(color, pal) : pack(color, pf);
        for (int i = 0; i < list.count[c]; ++i) {
            const Rect& q = list.rects[c][i];
            RECT r = {ox + q.x, oy + q.y, ox + q.x + q.w, oy + q.y + q.h};
            // ohne Clipper lehnt Blt alles ab, was über den Rand ragt
            if (r.left < ox) r.left = ox;
            if (r.top < oy) r.top = oy;
            if (r.right > ox + maxW) r.right = ox + maxW;
            if (r.bottom > oy + maxH) r.bottom = oy + maxH;
            if (r.right <= r.left || r.bottom <= r.top) continue;
            target->Blt(&r, nullptr, nullptr, DDBLT_COLORFILL | DDBLT_WAIT, &fx);
        }
    }
}

HRESULT flip(int slot, Surf* primary, Surf* override, DWORD flags) {
    Guard g;
    if (!g.nested()) {
        Surf* back = override;
        bool attached = false;
        if (back == nullptr) {
            DDSCAPS2 caps = {};
            caps.dwCaps = DDSCAPS_BACKBUFFER;
            attached = SUCCEEDED(primary->GetAttachedSurface(&caps, &back)) && back != nullptr;
        }
        int w = 0, h = 0;
        if (back != nullptr && surfaceSize(back, &w, &h)) {
            FrameOut f = onFrame("DDraw", w, h);
            RECT all = {0, 0, w, h};
            if (f.shot) capture(back, primary, all);
            if (f.draw) draw(back, primary, 0, 0, w, h, *f.list);
        }
        if (attached) back->Release();
    }
    return g_flip[slot](primary, override, flags);
}

HRESULT blt(int slot, Surf* dest, RECT* destRect, Surf* src, RECT* srcRect, DWORD flags, DDBLTFX* fx) {
    Guard g;
    if (!g.nested() && src != nullptr && src != dest) {
        DDSCAPS2 caps = {};
        int sw = 0, sh = 0;
        if (SUCCEEDED(dest->GetCaps(&caps)) && (caps.dwCaps & DDSCAPS_PRIMARYSURFACE) && surfaceSize(src, &sw, &sh)) {
            RECT r = srcRect ? *srcRect : RECT{0, 0, sw, sh};
            if (r.left < 0) r.left = 0;
            if (r.top < 0) r.top = 0;
            if (r.right > sw) r.right = sw;
            if (r.bottom > sh) r.bottom = sh;
            int w = r.right - r.left, h = r.bottom - r.top;
            if (w > 0 && h > 0 && 2 * w * h >= sw * sh) {
                FrameOut f = onFrame("DDraw", w, h);
                if (f.shot) capture(src, dest, r);
                if (f.draw) draw(src, dest, r.left, r.top, w, h, *f.list);
            }
        }
    }
    return g_blt[slot](dest, destRect, src, srcRect, flags, fx);
}

template <int N>
HRESULT __stdcall FlipN(Surf* s, Surf* o, DWORD f) { return flip(N, s, o, f); }
template <int N>
HRESULT __stdcall BltN(Surf* d, RECT* dr, Surf* s, RECT* sr, DWORD f, DDBLTFX* fx) { return blt(N, d, dr, s, sr, f, fx); }

const void* const kFlip[kSlots] = {(void*)&FlipN<0>, (void*)&FlipN<1>, (void*)&FlipN<2>, (void*)&FlipN<3>,
                                   (void*)&FlipN<4>, (void*)&FlipN<5>, (void*)&FlipN<6>, (void*)&FlipN<7>};
const void* const kBlt[kSlots] = {(void*)&BltN<0>, (void*)&BltN<1>, (void*)&BltN<2>, (void*)&BltN<3>,
                                  (void*)&BltN<4>, (void*)&BltN<5>, (void*)&BltN<6>, (void*)&BltN<7>};

}  // namespace

int hookDdraw(HMODULE module, const ModuleInfo& info) {
    int flips = 0, blts = 0;
    for (uint32_t i = 0; i < info.count; ++i) {
        const Target& t = info.targets[i];
        void* target = reinterpret_cast<uint8_t*>(module) + t.rva;
        const char* why = nullptr;
        if (t.kind == kDdFlip && flips < kSlots) {
            if (patch::install(target, kFlip[flips], reinterpret_cast<void**>(&g_flip[flips]), &why)) ++flips;
            else event("DDraw-Flip (v%u) an +%X nicht gesetzt: %s", t.ver, t.rva, why ? why : "?");
        } else if (t.kind == kDdBlt && blts < kSlots) {
            if (patch::install(target, kBlt[blts], reinterpret_cast<void**>(&g_blt[blts]), &why)) ++blts;
            else event("DDraw-Blt (v%u) an +%X nicht gesetzt: %s", t.ver, t.rva, why ? why : "?");
        }
    }
    return flips + blts;
}

void probeDdraw(HWND window, ModuleInfo& out, char* log, size_t logSize) {
    HMODULE m = LoadLibraryA("ddraw.dll");
    if (m == nullptr) {
        appendf(log, logSize, "ddraw: keine DLL. ");
        return;
    }
    GetModuleFileNameA(m, out.path, sizeof(out.path));
    moduleHeader(m, &out.timeDateStamp, &out.sizeOfImage);
    using CreateFn = HRESULT(WINAPI*)(GUID*, IDirectDraw**, IUnknown*);
    auto create = reinterpret_cast<CreateFn>(GetProcAddress(m, "DirectDrawCreate"));
    IDirectDraw* dd = nullptr;
    if (create == nullptr || FAILED(create(nullptr, &dd, nullptr)) || dd == nullptr) {
        appendf(log, logSize, "ddraw: DirectDrawCreate fehlgeschlagen. ");
        return;
    }
    dd->SetCooperativeLevel(window, DDSCL_NORMAL);
    DDSURFACEDESC sd = {};
    sd.dwSize = sizeof(sd);
    sd.dwFlags = DDSD_CAPS;
    sd.ddsCaps.dwCaps = DDSCAPS_PRIMARYSURFACE;
    IDirectDrawSurface* s1 = nullptr;
    HRESULT hr = dd->CreateSurface(&sd, &s1, nullptr);
    if (FAILED(hr) || s1 == nullptr) {
        appendf(log, logSize, "ddraw: CreateSurface = %lX. ", hr);
        dd->Release();
        return;
    }
    struct { const IID* iid; uint16_t ver; } versions[] = {
        {&IID_IDirectDrawSurface, 1}, {&IID_IDirectDrawSurface2, 2}, {&IID_IDirectDrawSurface3, 3},
        {&IID_IDirectDrawSurface4, 4}, {&IID_IDirectDrawSurface7, 7}};
    for (auto& v : versions) {
        IUnknown* s = nullptr;
        if (FAILED(s1->QueryInterface(*v.iid, reinterpret_cast<void**>(&s))) || s == nullptr) {
            appendf(log, logSize, "ddraw: Surface v%u fehlt. ", v.ver);
            continue;
        }
        void** vt = *reinterpret_cast<void***>(s);
        addTarget(out, m, vt[11], kDdFlip, v.ver);
        addTarget(out, m, vt[5], kDdBlt, v.ver);
        s->Release();
    }
    s1->Release();
    dd->Release();
    appendf(log, logSize, "ddraw: %lu Ziele. ", out.count);
}

}  // namespace xpfps
