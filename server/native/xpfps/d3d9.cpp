// Direct3D 9: IDirect3DDevice9::Present und IDirect3DSwapChain9::Present.
// Gezeichnet wird mit Clear und einer Rechteckliste auf den Backbuffer: keine eigenen Ressourcen,
// deshalb gibt es bei Reset nichts freizugeben (Reset muss nicht gehookt werden).
#include "xpfps/patch.h"
#include "xpfps/xpfps.h"

#include <d3d9.h>

namespace xpfps {

namespace {

using DevPresentFn = HRESULT(__stdcall*)(IDirect3DDevice9*, const RECT*, const RECT*, HWND, const RGNDATA*);
using SwapPresentFn = HRESULT(__stdcall*)(IDirect3DSwapChain9*, const RECT*, const RECT*, HWND, const RGNDATA*, DWORD);

const int kSlots = 4;
DevPresentFn g_dev[kSlots];
SwapPresentFn g_swap[kSlots];

bool formatMasks(D3DFORMAT f, int* bpp, uint32_t* r, uint32_t* g, uint32_t* b) {
    switch (f) {
        case D3DFMT_X8R8G8B8:
        case D3DFMT_A8R8G8B8:
            *bpp = 32; *r = 0xFF0000; *g = 0xFF00; *b = 0xFF;
            return true;
        case D3DFMT_R8G8B8:
            *bpp = 24; *r = 0xFF0000; *g = 0xFF00; *b = 0xFF;
            return true;
        case D3DFMT_R5G6B5:
            *bpp = 16; *r = 0xF800; *g = 0x7E0; *b = 0x1F;
            return true;
        case D3DFMT_X1R5G5B5:
        case D3DFMT_A1R5G5B5:
            *bpp = 16; *r = 0x7C00; *g = 0x3E0; *b = 0x1F;
            return true;
        default:
            return false;
    }
}

void capture(IDirect3DDevice9* dev, IDirect3DSurface9* bb, const D3DSURFACE_DESC& desc) {
    int bpp;
    uint32_t rm, gm, bm;
    if (!formatMasks(desc.Format, &bpp, &rm, &gm, &bm)) {
        event("Screenshot: Backbuffer-Format %d wird nicht unterstützt", static_cast<int>(desc.Format));
        return;
    }
    IDirect3DSurface9* src = bb;
    IDirect3DSurface9* resolved = nullptr;
    IDirect3DSurface9* sys = nullptr;
    if (desc.MultiSampleType != D3DMULTISAMPLE_NONE) {
        // Kantenglättung: erst in ein normales Renderziel auflösen, GetRenderTargetData kann kein Multisampling
        if (FAILED(dev->CreateRenderTarget(desc.Width, desc.Height, desc.Format, D3DMULTISAMPLE_NONE, 0, FALSE, &resolved, nullptr)) ||
            FAILED(dev->StretchRect(bb, nullptr, resolved, nullptr, D3DTEXF_NONE))) {
            if (resolved) resolved->Release();
            event("Screenshot: Multisampling-Backbuffer lässt sich nicht auflösen");
            return;
        }
        src = resolved;
    }
    D3DLOCKED_RECT lr;
    if (SUCCEEDED(dev->CreateOffscreenPlainSurface(desc.Width, desc.Height, desc.Format, D3DPOOL_SYSTEMMEM, &sys, nullptr)) &&
        SUCCEEDED(dev->GetRenderTargetData(src, sys)) && SUCCEEDED(sys->LockRect(&lr, nullptr, D3DLOCK_READONLY))) {
        uint8_t* dst = shotBegin(static_cast<int>(desc.Width), static_cast<int>(desc.Height));
        if (dst != nullptr) {
            convertMasked(static_cast<const uint8_t*>(lr.pBits), lr.Pitch, bpp, rm, gm, bm, desc.Width, desc.Height, dst);
            shotCommit();
        }
        sys->UnlockRect();
    } else {
        event("Screenshot: Backbuffer nicht lesbar (D3D9)");
    }
    if (sys) sys->Release();
    if (resolved) resolved->Release();
}

void draw(IDirect3DDevice9* dev, IDirect3DSurface9* bb, const D3DSURFACE_DESC& desc, const DrawList& list) {
    IDirect3DSurface9* rt = nullptr;
    if (FAILED(dev->GetRenderTarget(0, &rt))) {
        return;
    }
    D3DVIEWPORT9 vp;
    bool haveVp = SUCCEEDED(dev->GetViewport(&vp));
    bool switched = rt != bb;
    if (switched && !haveVp) {
        rt->Release();  // reines Device (PUREDEVICE): Viewport ließe sich danach nicht zurücksetzen
        return;
    }
    if (switched) {
        dev->SetRenderTarget(0, bb);  // setzt den Viewport auf den ganzen Backbuffer
    }
    D3DVIEWPORT9 full = {0, 0, desc.Width, desc.Height, 0.0f, 1.0f};
    bool setVp = haveVp && !switched && (vp.X != 0 || vp.Y != 0 || vp.Width != desc.Width || vp.Height != desc.Height);
    if (setVp) {
        dev->SetViewport(&full);
    }
    DWORD scissor = FALSE;
    bool haveScissor = SUCCEEDED(dev->GetRenderState(D3DRS_SCISSORTESTENABLE, &scissor));
    if (haveScissor && scissor) {
        dev->SetRenderState(D3DRS_SCISSORTESTENABLE, FALSE);
    }

    D3DRECT rects[DrawList::kMax];
    for (int c = 0; c < kColorCount; ++c) {
        int n = list.count[c];
        if (n == 0) continue;
        for (int i = 0; i < n; ++i) {
            const Rect& r = list.rects[c][i];
            rects[i] = D3DRECT{r.x, r.y, r.x + r.w, r.y + r.h};
        }
        dev->Clear(static_cast<DWORD>(n), rects, D3DCLEAR_TARGET, 0xFF000000u | rgb(static_cast<Color>(c)), 1.0f, 0);
    }

    if (haveScissor && scissor) {
        dev->SetRenderState(D3DRS_SCISSORTESTENABLE, TRUE);
    }
    if (switched) {
        dev->SetRenderTarget(0, rt);
        dev->SetViewport(&vp);
    } else if (setVp) {
        dev->SetViewport(&vp);
    }
    rt->Release();
}

void frame(IDirect3DDevice9* dev, IDirect3DSwapChain9* sc) {
    IDirect3DSurface9* bb = nullptr;
    HRESULT hr = sc ? sc->GetBackBuffer(0, D3DBACKBUFFER_TYPE_MONO, &bb) : dev->GetBackBuffer(0, 0, D3DBACKBUFFER_TYPE_MONO, &bb);
    if (FAILED(hr) || bb == nullptr) {
        return;
    }
    D3DSURFACE_DESC desc;
    if (SUCCEEDED(bb->GetDesc(&desc))) {
        FrameOut f = onFrame("D3D9", static_cast<int>(desc.Width), static_cast<int>(desc.Height));
        if (f.shot) capture(dev, bb, desc);
        if (f.draw) draw(dev, bb, desc, *f.list);
    }
    bb->Release();
}

HRESULT devPresent(int slot, IDirect3DDevice9* dev, const RECT* a, const RECT* b, HWND w, const RGNDATA* r) {
    Guard g;
    if (!g.nested()) frame(dev, nullptr);
    return g_dev[slot](dev, a, b, w, r);
}

HRESULT swapPresent(int slot, IDirect3DSwapChain9* sc, const RECT* a, const RECT* b, HWND w, const RGNDATA* r, DWORD flags) {
    Guard g;
    if (!g.nested()) {
        IDirect3DDevice9* dev = nullptr;
        if (SUCCEEDED(sc->GetDevice(&dev)) && dev != nullptr) {
            frame(dev, sc);
            dev->Release();
        }
    }
    return g_swap[slot](sc, a, b, w, r, flags);
}

template <int N>
HRESULT __stdcall DevPresentN(IDirect3DDevice9* d, const RECT* a, const RECT* b, HWND w, const RGNDATA* r) {
    return devPresent(N, d, a, b, w, r);
}

template <int N>
HRESULT __stdcall SwapPresentN(IDirect3DSwapChain9* s, const RECT* a, const RECT* b, HWND w, const RGNDATA* r, DWORD f) {
    return swapPresent(N, s, a, b, w, r, f);
}

const void* const kDev[kSlots] = {(void*)&DevPresentN<0>, (void*)&DevPresentN<1>, (void*)&DevPresentN<2>, (void*)&DevPresentN<3>};
const void* const kSwap[kSlots] = {(void*)&SwapPresentN<0>, (void*)&SwapPresentN<1>, (void*)&SwapPresentN<2>, (void*)&SwapPresentN<3>};

}  // namespace

int hookD3d9(HMODULE module, const ModuleInfo& info) {
    int devUsed = 0, swapUsed = 0, ok = 0;
    for (uint32_t i = 0; i < info.count; ++i) {
        const Target& t = info.targets[i];
        void* target = reinterpret_cast<uint8_t*>(module) + t.rva;
        const char* why = nullptr;
        bool done = false;
        if (t.kind == kD9Present && devUsed < kSlots) {
            done = patch::install(target, kDev[devUsed], reinterpret_cast<void**>(&g_dev[devUsed]), &why);
            if (done) ++devUsed;
        } else if (t.kind == kD9SwapPresent && swapUsed < kSlots) {
            done = patch::install(target, kSwap[swapUsed], reinterpret_cast<void**>(&g_swap[swapUsed]), &why);
            if (done) ++swapUsed;
        } else {
            continue;
        }
        if (done) ++ok;
        else event("D3D9-Hook an +%X nicht gesetzt: %s", t.rva, why ? why : "?");
    }
    return ok;
}

void probeD3d9(HWND window, ModuleInfo& out, char* log, size_t logSize) {
    HMODULE m = LoadLibraryA("d3d9.dll");
    if (m == nullptr) {
        appendf(log, logSize, "d3d9: keine DLL. ");
        return;
    }
    GetModuleFileNameA(m, out.path, sizeof(out.path));
    moduleHeader(m, &out.timeDateStamp, &out.sizeOfImage);
    using CreateFn = IDirect3D9*(WINAPI*)(UINT);
    auto create = reinterpret_cast<CreateFn>(GetProcAddress(m, "Direct3DCreate9"));
    IDirect3D9* d3d = create ? create(D3D_SDK_VERSION) : nullptr;
    if (d3d == nullptr) {
        appendf(log, logSize, "d3d9: Direct3DCreate9 fehlgeschlagen. ");
        return;
    }
    // Reine und normale Devices sind in d3d9.dll verschiedene Klassen: alle Varianten probieren, Adressen sammeln
    const DWORD flags[] = {D3DCREATE_HARDWARE_VERTEXPROCESSING | D3DCREATE_PUREDEVICE, D3DCREATE_HARDWARE_VERTEXPROCESSING,
                           D3DCREATE_SOFTWARE_VERTEXPROCESSING};
    int devices = 0;
    for (DWORD f : flags) {
        D3DPRESENT_PARAMETERS pp = {};
        pp.Windowed = TRUE;
        pp.SwapEffect = D3DSWAPEFFECT_DISCARD;
        pp.BackBufferFormat = D3DFMT_UNKNOWN;
        pp.hDeviceWindow = window;
        IDirect3DDevice9* dev = nullptr;
        HRESULT hr = d3d->CreateDevice(D3DADAPTER_DEFAULT, D3DDEVTYPE_HAL, window, f | D3DCREATE_FPU_PRESERVE, &pp, &dev);
        if (FAILED(hr) || dev == nullptr) {
            appendf(log, logSize, "d3d9: CreateDevice(%lX) = %lX. ", f, hr);
            continue;
        }
        ++devices;
        void** vt = *reinterpret_cast<void***>(dev);
        addTarget(out, m, vt[17], kD9Present, 0);
        IDirect3DSwapChain9* sc = nullptr;
        if (SUCCEEDED(dev->GetSwapChain(0, &sc)) && sc != nullptr) {
            addTarget(out, m, (*reinterpret_cast<void***>(sc))[3], kD9SwapPresent, 0);
            sc->Release();
        }
        dev->Release();
    }
    d3d->Release();
    appendf(log, logSize, "d3d9: %d Devices, %lu Ziele. ", devices, out.count);
}

}  // namespace xpfps
