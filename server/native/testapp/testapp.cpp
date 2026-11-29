// Testprogramm für die FPS-Anzeige: zeigt mit einer Grafik-API bewegte Farbflächen.
//   xpfps_test.exe d3d9|d3d8|ddraw|ddflip|gl [sekunden]
// ddraw: Fenster, Blt vom Hintergrundpuffer auf die Primärfläche. ddflip: Vollbild 640x480x16 mit Flip.
// Alle 2 Sekunden ein absichtlich langsames Bild (60 ms), damit im Chart eine Spitze zu sehen ist.
// Esc oder Ablauf der Sekunden beendet. Keine Importe von d3d8/d3d9/ddraw: alles per LoadLibrary, wie in Spielen
// mit dynamischem Laden auch (die statisch gelinkten Spiele laden die DLLs nur früher).
#include <windows.h>
#include <d3d9.h>
#include <ddraw.h>
#include <gl/GL.h>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <cstdlib>

namespace {

const int W = 800, H = 600;
HWND g_wnd;
bool g_quit = false;

LRESULT CALLBACK WndProc(HWND h, UINT m, WPARAM w, LPARAM l) {
    if (m == WM_DESTROY || (m == WM_KEYDOWN && w == VK_ESCAPE)) {
        g_quit = true;
        PostQuitMessage(0);
        return 0;
    }
    // F10 öffnet sonst das Fenstermenü (modale Schleife, das Programm zeichnet nicht mehr); Spiele schlucken es auch
    if ((m == WM_SYSKEYDOWN || m == WM_SYSKEYUP) && w == VK_F10) return 0;
    return DefWindowProcA(h, m, w, l);
}

bool pump() {
    MSG msg;
    while (PeekMessageA(&msg, nullptr, 0, 0, PM_REMOVE)) {
        if (msg.message == WM_QUIT) return false;
        TranslateMessage(&msg);
        DispatchMessageA(&msg);
    }
    return !g_quit;
}

void color(double t, int* r, int* g, int* b) {
    *r = static_cast<int>(127 + 120 * sin(t));
    *g = static_cast<int>(127 + 120 * sin(t * 0.7 + 2));
    *b = static_cast<int>(127 + 120 * sin(t * 1.3 + 4));
}

void slowFrame(DWORD start, DWORD* lastSlow) {
    DWORD now = GetTickCount();
    if (now - *lastSlow >= 2000) {
        *lastSlow = now;
        Sleep(60);
    }
    (void)start;
}

template <class R, class... A>
R vcall(void* o, int i, A... a) {
    using Fn = R(__stdcall*)(void*, A...);
    return reinterpret_cast<Fn>((*reinterpret_cast<void***>(o))[i])(o, a...);
}

int runD3d9(DWORD seconds) {
    HMODULE m = LoadLibraryA("d3d9.dll");
    auto create = reinterpret_cast<IDirect3D9*(WINAPI*)(UINT)>(GetProcAddress(m, "Direct3DCreate9"));
    IDirect3D9* d3d = create ? create(D3D_SDK_VERSION) : nullptr;
    if (!d3d) return 2;
    D3DPRESENT_PARAMETERS pp = {};
    pp.Windowed = TRUE;
    pp.SwapEffect = D3DSWAPEFFECT_DISCARD;
    pp.BackBufferWidth = W;
    pp.BackBufferHeight = H;
    pp.PresentationInterval = D3DPRESENT_INTERVAL_IMMEDIATE;
    IDirect3DDevice9* dev = nullptr;
    if (FAILED(d3d->CreateDevice(0, D3DDEVTYPE_HAL, g_wnd, D3DCREATE_HARDWARE_VERTEXPROCESSING, &pp, &dev))) return 3;
    DWORD start = GetTickCount(), slow = start;
    while (pump() && GetTickCount() - start < seconds * 1000) {
        double t = (GetTickCount() - start) / 1000.0;
        int r, g, b;
        color(t, &r, &g, &b);
        dev->Clear(0, nullptr, D3DCLEAR_TARGET, D3DCOLOR_XRGB(r, g, b), 1, 0);
        int x = static_cast<int>((W - 100) * (0.5 + 0.5 * sin(t * 2)));
        D3DRECT box = {x, 250, x + 100, 350};
        dev->Clear(1, &box, D3DCLEAR_TARGET, D3DCOLOR_XRGB(255 - r, 255 - g, 255 - b), 1, 0);
        dev->BeginScene();
        dev->EndScene();
        dev->Present(nullptr, nullptr, nullptr, nullptr);
        slowFrame(start, &slow);
        Sleep(5);
    }
    dev->Release();
    d3d->Release();
    return 0;
}

int runD3d8(DWORD seconds) {
    HMODULE m = LoadLibraryA("d3d8.dll");
    auto create = reinterpret_cast<void*(WINAPI*)(UINT)>(GetProcAddress(m, "Direct3DCreate8"));
    void* d3d = create ? create(220) : nullptr;
    if (!d3d) return 2;
    D3DDISPLAYMODE mode;
    vcall<HRESULT>(d3d, 8, 0u, &mode);  // GetAdapterDisplayMode
    struct { UINT w, h, fmt, count, ms, swap; HWND wnd; BOOL windowed, autoDepth; UINT depth; DWORD flags; UINT refresh, interval; } pp = {};
    pp.w = W;
    pp.h = H;
    pp.fmt = mode.Format;
    pp.swap = 1;
    pp.wnd = g_wnd;
    pp.windowed = TRUE;
    void* dev = nullptr;
    if (FAILED(vcall<HRESULT>(d3d, 15, 0u, 1u, g_wnd, static_cast<DWORD>(0x40), &pp, &dev)) || !dev) return 3;
    DWORD start = GetTickCount(), slow = start;
    while (pump() && GetTickCount() - start < seconds * 1000) {
        double t = (GetTickCount() - start) / 1000.0;
        int r, g, b;
        color(t, &r, &g, &b);
        vcall<HRESULT>(dev, 36, 0ul, static_cast<const D3DRECT*>(nullptr), 1ul, static_cast<DWORD>(D3DCOLOR_XRGB(r, g, b)), 1.0f, 0ul);
        int x = static_cast<int>((W - 100) * (0.5 + 0.5 * sin(t * 2)));
        D3DRECT box = {x, 250, x + 100, 350};
        vcall<HRESULT>(dev, 36, 1ul, static_cast<const D3DRECT*>(&box), 1ul, static_cast<DWORD>(D3DCOLOR_XRGB(255 - r, 255 - g, 255 - b)), 1.0f, 0ul);
        vcall<HRESULT>(dev, 34);  // BeginScene
        vcall<HRESULT>(dev, 35);  // EndScene
        vcall<HRESULT>(dev, 15, static_cast<const RECT*>(nullptr), static_cast<const RECT*>(nullptr), static_cast<HWND>(nullptr), static_cast<const RGNDATA*>(nullptr));
        slowFrame(start, &slow);
        Sleep(5);
    }
    vcall<ULONG>(dev, 2);
    vcall<ULONG>(d3d, 2);
    return 0;
}

void fill(IDirectDrawSurface* s, int x, int y, int w, int h, DWORD c) {
    DDBLTFX fx = {};
    fx.dwSize = sizeof(fx);
    fx.dwFillColor = c;
    RECT r = {x, y, x + w, y + h};
    s->Blt(&r, nullptr, nullptr, DDBLT_COLORFILL | DDBLT_WAIT, &fx);
}

DWORD pack565(int r, int g, int b) { return ((r >> 3) << 11) | ((g >> 2) << 5) | (b >> 3); }

int runDdraw(DWORD seconds, bool flip) {
    HMODULE m = LoadLibraryA("ddraw.dll");
    auto create = reinterpret_cast<HRESULT(WINAPI*)(GUID*, IDirectDraw**, IUnknown*)>(GetProcAddress(m, "DirectDrawCreate"));
    IDirectDraw* dd = nullptr;
    if (!create || FAILED(create(nullptr, &dd, nullptr))) return 2;
    IDirectDrawSurface *primary = nullptr, *back = nullptr;
    int w = W, h = H;
    if (flip) {
        w = 640;
        h = 480;
        dd->SetCooperativeLevel(g_wnd, DDSCL_EXCLUSIVE | DDSCL_FULLSCREEN);
        if (FAILED(dd->SetDisplayMode(640, 480, 16))) return 4;
        DDSURFACEDESC sd = {};
        sd.dwSize = sizeof(sd);
        sd.dwFlags = DDSD_CAPS | DDSD_BACKBUFFERCOUNT;
        sd.ddsCaps.dwCaps = DDSCAPS_PRIMARYSURFACE | DDSCAPS_FLIP | DDSCAPS_COMPLEX;
        sd.dwBackBufferCount = 1;
        if (FAILED(dd->CreateSurface(&sd, &primary, nullptr))) return 3;
        DDSCAPS caps = {DDSCAPS_BACKBUFFER};
        if (FAILED(primary->GetAttachedSurface(&caps, &back))) return 3;
    } else {
        dd->SetCooperativeLevel(g_wnd, DDSCL_NORMAL);
        DDSURFACEDESC sd = {};
        sd.dwSize = sizeof(sd);
        sd.dwFlags = DDSD_CAPS;
        sd.ddsCaps.dwCaps = DDSCAPS_PRIMARYSURFACE;
        if (FAILED(dd->CreateSurface(&sd, &primary, nullptr))) return 3;
        IDirectDrawClipper* clip = nullptr;
        dd->CreateClipper(0, &clip, nullptr);
        clip->SetHWnd(0, g_wnd);
        primary->SetClipper(clip);
        DDSURFACEDESC bd = {};
        bd.dwSize = sizeof(bd);
        bd.dwFlags = DDSD_CAPS | DDSD_WIDTH | DDSD_HEIGHT;
        bd.ddsCaps.dwCaps = DDSCAPS_OFFSCREENPLAIN;
        bd.dwWidth = W;
        bd.dwHeight = H;
        if (FAILED(dd->CreateSurface(&bd, &back, nullptr))) return 3;
    }
    DDPIXELFORMAT pf = {};
    pf.dwSize = sizeof(pf);
    back->GetPixelFormat(&pf);
    bool is16 = pf.dwRGBBitCount == 16;
    DWORD start = GetTickCount(), slow = start;
    while (pump() && GetTickCount() - start < seconds * 1000) {
        double t = (GetTickCount() - start) / 1000.0;
        int r, g, b;
        color(t, &r, &g, &b);
        DWORD c1 = is16 ? pack565(r, g, b) : static_cast<DWORD>((r << 16) | (g << 8) | b);
        DWORD c2 = is16 ? pack565(255 - r, 255 - g, 255 - b) : static_cast<DWORD>(((255 - r) << 16) | ((255 - g) << 8) | (255 - b));
        fill(back, 0, 0, w, h, c1);
        int x = static_cast<int>((w - 100) * (0.5 + 0.5 * sin(t * 2)));
        fill(back, x, h / 2 - 50, 100, 100, c2);
        if (flip) {
            primary->Flip(nullptr, DDFLIP_WAIT);
        } else {
            POINT p = {0, 0};
            ClientToScreen(g_wnd, &p);
            RECT dst = {p.x, p.y, p.x + W, p.y + H};
            primary->Blt(&dst, back, nullptr, DDBLT_WAIT, nullptr);
        }
        slowFrame(start, &slow);
        Sleep(5);
    }
    if (!flip) back->Release();
    primary->Release();
    if (flip) dd->RestoreDisplayMode();
    dd->Release();
    return 0;
}

int runGl(DWORD seconds) {
    HDC dc = GetDC(g_wnd);
    PIXELFORMATDESCRIPTOR pfd = {sizeof(pfd), 1, PFD_DRAW_TO_WINDOW | PFD_SUPPORT_OPENGL | PFD_DOUBLEBUFFER, PFD_TYPE_RGBA, 32};
    pfd.cDepthBits = 24;
    SetPixelFormat(dc, ChoosePixelFormat(dc, &pfd), &pfd);
    HMODULE gl = LoadLibraryA("opengl32.dll");
    auto wglCreateContext_ = reinterpret_cast<HGLRC(WINAPI*)(HDC)>(GetProcAddress(gl, "wglCreateContext"));
    auto wglMakeCurrent_ = reinterpret_cast<BOOL(WINAPI*)(HDC, HGLRC)>(GetProcAddress(gl, "wglMakeCurrent"));
    auto glClearColor_ = reinterpret_cast<void(WINAPI*)(float, float, float, float)>(GetProcAddress(gl, "glClearColor"));
    auto glClear_ = reinterpret_cast<void(WINAPI*)(GLbitfield)>(GetProcAddress(gl, "glClear"));
    auto glBegin_ = reinterpret_cast<void(WINAPI*)(GLenum)>(GetProcAddress(gl, "glBegin"));
    auto glEnd_ = reinterpret_cast<void(WINAPI*)()>(GetProcAddress(gl, "glEnd"));
    auto glColor3f_ = reinterpret_cast<void(WINAPI*)(float, float, float)>(GetProcAddress(gl, "glColor3f"));
    auto glVertex2f_ = reinterpret_cast<void(WINAPI*)(float, float)>(GetProcAddress(gl, "glVertex2f"));
    HGLRC rc = wglCreateContext_(dc);
    if (!rc || !wglMakeCurrent_(dc, rc)) return 3;
    DWORD start = GetTickCount(), slow = start;
    while (pump() && GetTickCount() - start < seconds * 1000) {
        double t = (GetTickCount() - start) / 1000.0;
        int r, g, b;
        color(t, &r, &g, &b);
        glClearColor_(r / 255.0f, g / 255.0f, b / 255.0f, 1);
        glClear_(GL_COLOR_BUFFER_BIT);
        float a = static_cast<float>(t);
        glBegin_(GL_TRIANGLES);
        glColor3f_(1, 1, 1);
        glVertex2f_(cosf(a) * 0.5f, sinf(a) * 0.5f);
        glVertex2f_(cosf(a + 2.09f) * 0.5f, sinf(a + 2.09f) * 0.5f);
        glVertex2f_(cosf(a + 4.19f) * 0.5f, sinf(a + 4.19f) * 0.5f);
        glEnd_();
        SwapBuffers(dc);  // gdi32, wie die meisten Spiele
        slowFrame(start, &slow);
        Sleep(5);
    }
    wglMakeCurrent_(nullptr, nullptr);
    ReleaseDC(g_wnd, dc);
    return 0;
}

}  // namespace

int WINAPI WinMain(HINSTANCE inst, HINSTANCE, LPSTR cmd, int) {
    char api[16] = "d3d9";
    unsigned seconds = 60;
    sscanf(cmd, "%15s %u", api, &seconds);
    WNDCLASSA wc = {};
    wc.lpfnWndProc = WndProc;
    wc.hInstance = inst;
    wc.hCursor = LoadCursor(nullptr, IDC_ARROW);
    wc.lpszClassName = "xpfps_test";
    RegisterClassA(&wc);
    bool full = strcmp(api, "ddflip") == 0;
    RECT r = {0, 0, W, H};
    DWORD style = full ? WS_POPUP : WS_OVERLAPPEDWINDOW;
    AdjustWindowRect(&r, style, FALSE);
    char title[64];
    _snprintf(title, sizeof(title), "xpfps-Test: %s", api);
    g_wnd = CreateWindowA("xpfps_test", title, style | WS_VISIBLE, 40, 40, r.right - r.left, r.bottom - r.top, nullptr, nullptr, inst, nullptr);
    pump();
    int rc = 1;
    if (strcmp(api, "d3d9") == 0) rc = runD3d9(seconds);
    else if (strcmp(api, "d3d8") == 0) rc = runD3d8(seconds);
    else if (strcmp(api, "ddraw") == 0) rc = runDdraw(seconds, false);
    else if (full) rc = runDdraw(seconds, true);
    else if (strcmp(api, "gl") == 0) rc = runGl(seconds);
    DestroyWindow(g_wnd);
    return rc;
}
