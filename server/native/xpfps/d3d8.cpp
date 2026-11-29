// Direct3D 8: IDirect3DDevice8::Present. Der D3D8-Header liegt nicht im Windows SDK, deshalb Aufrufe über
// Vtable-Indizes (Reihenfolge aus dem DirectX-8-SDK-Header d3d8.h, geprüft 29.11.2026).
// Screenshot: D3D8 kann den Backbuffer nicht zurücklesen (kein GetRenderTargetData). Deshalb wird im Bild
// mit dem Tastendruck nichts gezeichnet und im nächsten Bild der Frontbuffer gelesen, der dann genau dieses
// Bild ohne Anzeige zeigt.
#include "xpfps/patch.h"
#include "xpfps/xpfps.h"

#include <d3d9types.h>  // D3DRECT, D3DVIEWPORT9 (= D3DVIEWPORT8), D3DLOCKED_RECT, D3DDISPLAYMODE: gleiche Layouts

namespace xpfps {

namespace {

// IDirect3DDevice8
const int kRelease = 2, kGetDisplayMode = 8, kGetCreationParameters = 9, kPresent = 15, kGetBackBuffer = 16,
          kCreateImageSurface = 27, kGetFrontBuffer = 30, kSetRenderTarget = 31, kGetRenderTarget = 32,
          kGetDepthStencilSurface = 33, kClear = 36, kSetViewport = 40, kGetViewport = 41;
// IDirect3DSurface8
const int kSurfGetDesc = 8, kSurfLockRect = 9, kSurfUnlockRect = 10;
// IDirect3D8
const int kD3dCreateDevice = 15;

struct SurfaceDesc8 {
    UINT format, type;
    DWORD usage;
    UINT pool, size, multiSample, width, height;
};

struct PresentParams8 {
    UINT width, height, format, count, multiSample, swapEffect;
    HWND window;
    BOOL windowed, autoDepth;
    UINT depthFormat;
    DWORD flags;
    UINT refresh, interval;
};

struct CreationParams8 {
    UINT adapter, type;
    HWND focus;
    DWORD behavior;
};

using PresentFn = HRESULT(__stdcall*)(void*, const RECT*, const RECT*, HWND, const RGNDATA*);
const int kSlots = 4;
PresentFn g_orig[kSlots];
bool g_frontPending = false;

void release(void* p) {
    if (p) vcall<ULONG>(p, kRelease);
}

void captureFront(void* dev) {
    D3DDISPLAYMODE mode;
    if (FAILED(vcall<HRESULT>(dev, kGetDisplayMode, &mode))) {
        event("Screenshot: Anzeigemodus nicht lesbar (D3D8)");
        return;
    }
    void* surf = nullptr;
    if (FAILED(vcall<HRESULT>(dev, kCreateImageSurface, mode.Width, mode.Height, static_cast<UINT>(D3DFMT_A8R8G8B8), &surf)) || !surf) {
        event("Screenshot: keine Fläche %ux%u (D3D8)", mode.Width, mode.Height);
        return;
    }
    if (SUCCEEDED(vcall<HRESULT>(dev, kGetFrontBuffer, surf))) {
        // Im Fenster liefert GetFrontBuffer den ganzen Bildschirm: auf den Client-Bereich zuschneiden
        RECT r = {0, 0, static_cast<LONG>(mode.Width), static_cast<LONG>(mode.Height)};
        CreationParams8 cp = {};
        if (SUCCEEDED(vcall<HRESULT>(dev, kGetCreationParameters, &cp)) && cp.focus != nullptr) {
            RECT c;
            POINT p = {0, 0};
            if (GetClientRect(cp.focus, &c) && ClientToScreen(cp.focus, &p)) {
                RECT w = {p.x, p.y, p.x + c.right, p.y + c.bottom};
                RECT screen = r;
                if (!IntersectRect(&r, &w, &screen)) r = screen;
            }
        }
        D3DLOCKED_RECT lr;
        if (SUCCEEDED(vcall<HRESULT>(surf, kSurfLockRect, &lr, static_cast<const RECT*>(nullptr), static_cast<DWORD>(D3DLOCK_READONLY)))) {
            int w = r.right - r.left, h = r.bottom - r.top;
            uint8_t* dst = shotBegin(w, h);
            if (dst != nullptr) {
                const uint8_t* src = static_cast<const uint8_t*>(lr.pBits) + r.top * lr.Pitch + r.left * 4;
                convertMasked(src, lr.Pitch, 32, 0xFF0000, 0xFF00, 0xFF, w, h, dst);
                shotCommit();
            }
            vcall<HRESULT>(surf, kSurfUnlockRect);
        } else {
            event("Screenshot: Frontbuffer nicht lesbar (D3D8)");
        }
    } else {
        event("Screenshot: GetFrontBuffer fehlgeschlagen (D3D8)");
    }
    release(surf);
}

void draw(void* dev, void* bb, const SurfaceDesc8& desc, const DrawList& list) {
    void* rt = nullptr;
    void* z = nullptr;
    if (FAILED(vcall<HRESULT>(dev, kGetRenderTarget, &rt)) || rt == nullptr) {
        return;
    }
    vcall<HRESULT>(dev, kGetDepthStencilSurface, &z);
    D3DVIEWPORT9 vp;
    bool haveVp = SUCCEEDED(vcall<HRESULT>(dev, kGetViewport, &vp));
    bool switched = rt != bb;
    if (switched && !haveVp) {
        release(rt);
        release(z);
        return;
    }
    if (switched) {
        vcall<HRESULT>(dev, kSetRenderTarget, bb, z);
    }
    D3DVIEWPORT9 full = {0, 0, desc.width, desc.height, 0.0f, 1.0f};
    bool setVp = haveVp && !switched && (vp.X != 0 || vp.Y != 0 || vp.Width != desc.width || vp.Height != desc.height);
    if (setVp) {
        vcall<HRESULT>(dev, kSetViewport, static_cast<const D3DVIEWPORT9*>(&full));
    }
    D3DRECT rects[DrawList::kMax];
    for (int c = 0; c < kColorCount; ++c) {
        int n = list.count[c];
        if (n == 0) continue;
        for (int i = 0; i < n; ++i) {
            const Rect& r = list.rects[c][i];
            rects[i] = D3DRECT{r.x, r.y, r.x + r.w, r.y + r.h};
        }
        vcall<HRESULT>(dev, kClear, static_cast<DWORD>(n), static_cast<const D3DRECT*>(rects), static_cast<DWORD>(D3DCLEAR_TARGET),
                       static_cast<DWORD>(0xFF000000u | rgb(static_cast<Color>(c))), 1.0f, static_cast<DWORD>(0));
    }
    if (switched) {
        vcall<HRESULT>(dev, kSetRenderTarget, rt, z);
        vcall<HRESULT>(dev, kSetViewport, static_cast<const D3DVIEWPORT9*>(&vp));
    } else if (setVp) {
        vcall<HRESULT>(dev, kSetViewport, static_cast<const D3DVIEWPORT9*>(&vp));
    }
    release(rt);
    release(z);
}

void frame(void* dev) {
    if (g_frontPending) {
        g_frontPending = false;
        captureFront(dev);
    }
    void* bb = nullptr;
    if (FAILED(vcall<HRESULT>(dev, kGetBackBuffer, static_cast<UINT>(0), static_cast<UINT>(0), &bb)) || bb == nullptr) {
        return;
    }
    SurfaceDesc8 desc = {};
    if (SUCCEEDED(vcall<HRESULT>(bb, kSurfGetDesc, &desc))) {
        FrameOut f = onFrame("D3D8", static_cast<int>(desc.width), static_cast<int>(desc.height));
        if (f.shot) {
            g_frontPending = true;  // dieses Bild ohne Anzeige zeigen, im nächsten lesen
        } else if (f.draw) {
            draw(dev, bb, desc, *f.list);
        }
    }
    release(bb);
}

HRESULT present(int slot, void* dev, const RECT* a, const RECT* b, HWND w, const RGNDATA* r) {
    Guard g;
    if (!g.nested()) frame(dev);
    return g_orig[slot](dev, a, b, w, r);
}

template <int N>
HRESULT __stdcall PresentN(void* d, const RECT* a, const RECT* b, HWND w, const RGNDATA* r) {
    return present(N, d, a, b, w, r);
}

const void* const kDetours[kSlots] = {(void*)&PresentN<0>, (void*)&PresentN<1>, (void*)&PresentN<2>, (void*)&PresentN<3>};

}  // namespace

int hookD3d8(HMODULE module, const ModuleInfo& info) {
    int used = 0;
    for (uint32_t i = 0; i < info.count && used < kSlots; ++i) {
        const Target& t = info.targets[i];
        if (t.kind != kD8Present) continue;
        const char* why = nullptr;
        if (patch::install(reinterpret_cast<uint8_t*>(module) + t.rva, kDetours[used], reinterpret_cast<void**>(&g_orig[used]), &why)) {
            ++used;
        } else {
            event("D3D8-Hook an +%X nicht gesetzt: %s", t.rva, why ? why : "?");
        }
    }
    return used;
}

void probeD3d8(HWND window, ModuleInfo& out, char* log, size_t logSize) {
    HMODULE m = LoadLibraryA("d3d8.dll");
    if (m == nullptr) {
        appendf(log, logSize, "d3d8: keine DLL. ");
        return;
    }
    GetModuleFileNameA(m, out.path, sizeof(out.path));
    moduleHeader(m, &out.timeDateStamp, &out.sizeOfImage);
    using CreateFn = void*(WINAPI*)(UINT);
    auto create = reinterpret_cast<CreateFn>(GetProcAddress(m, "Direct3DCreate8"));
    void* d3d = create ? create(220) : nullptr;  // D3D_SDK_VERSION von DirectX 8.1
    if (d3d == nullptr) {
        appendf(log, logSize, "d3d8: Direct3DCreate8 fehlgeschlagen. ");
        return;
    }
    const DWORD flags[] = {0x40 | 0x10 /* HARDWARE_VERTEXPROCESSING | PUREDEVICE */, 0x40, 0x20 /* SOFTWARE */};
    int devices = 0;
    for (DWORD f : flags) {
        PresentParams8 pp = {};
        pp.windowed = TRUE;
        pp.swapEffect = 1;  // D3DSWAPEFFECT_DISCARD
        pp.window = window;
        D3DDISPLAYMODE mode;
        // Fenster-Modus braucht das Format des Desktops: IDirect3D8::GetAdapterDisplayMode (Index 8)
        if (FAILED(vcall<HRESULT>(d3d, 8, static_cast<UINT>(0), &mode))) break;
        pp.format = static_cast<UINT>(mode.Format);
        void* dev = nullptr;
        HRESULT hr = vcall<HRESULT>(d3d, kD3dCreateDevice, static_cast<UINT>(0), static_cast<UINT>(1) /* HAL */, window, f, &pp, &dev);
        if (FAILED(hr) || dev == nullptr) {
            appendf(log, logSize, "d3d8: CreateDevice(%lX) = %lX. ", f, hr);
            continue;
        }
        ++devices;
        addTarget(out, m, (*reinterpret_cast<void***>(dev))[kPresent], kD8Present, 0);
        release(dev);
    }
    release(d3d);
    appendf(log, logSize, "d3d8: %d Devices, %lu Ziele. ", devices, out.count);
}

}  // namespace xpfps
