// OpenGL: wglSwapBuffers (opengl32.dll) und SwapBuffers (gdi32.dll), je nachdem, was das Spiel ruft
// (SwapBuffers landet je nach Treiber selbst wieder in wglSwapBuffers, der Guard zählt das Bild nur einmal).
// Gezeichnet wird mit Scissor + glClear je Rechteck: wirkt unabhängig von Shadern, Texturen und Blending des Spiels.
#include "xpfps/patch.h"
#include "xpfps/xpfps.h"

#include <gl/GL.h>
#include <cstdlib>
#include <cstring>

namespace xpfps {

namespace {

#define GL_BGRA_EXT 0x80E1
#define GL_FRAMEBUFFER_BINDING_EXT 0x8CA6
#define GL_FRAMEBUFFER_EXT 0x8D40
#define GL_PIXEL_PACK_BUFFER_BINDING 0x88ED

using SwapFn = BOOL(WINAPI*)(HDC);
SwapFn g_wglSwap = nullptr, g_gdiSwap = nullptr;

struct Gl {
    void(WINAPI* PushAttrib)(GLbitfield);
    void(WINAPI* PopAttrib)();
    void(WINAPI* PushClientAttrib)(GLbitfield);
    void(WINAPI* PopClientAttrib)();
    void(WINAPI* Enable)(GLenum);
    void(WINAPI* Disable)(GLenum);
    void(WINAPI* Scissor)(GLint, GLint, GLsizei, GLsizei);
    void(WINAPI* ClearColor)(GLclampf, GLclampf, GLclampf, GLclampf);
    void(WINAPI* Clear)(GLbitfield);
    void(WINAPI* ColorMask)(GLboolean, GLboolean, GLboolean, GLboolean);
    void(WINAPI* DrawBuffer)(GLenum);
    void(WINAPI* ReadBuffer)(GLenum);
    void(WINAPI* PixelStorei)(GLenum, GLint);
    void(WINAPI* ReadPixels)(GLint, GLint, GLsizei, GLsizei, GLenum, GLenum, GLvoid*);
    void(WINAPI* GetIntegerv)(GLenum, GLint*);
    GLenum(WINAPI* GetError)();
    HGLRC(WINAPI* GetCurrentContext)();
    PROC(WINAPI* GetProcAddress)(LPCSTR);
} gl;
bool g_glReady = false;

template <class T>
bool load(HMODULE m, T& fn, const char* name) {
    fn = reinterpret_cast<T>(::GetProcAddress(m, name));
    return fn != nullptr;
}

bool loadGl(HMODULE m) {
    return load(m, gl.PushAttrib, "glPushAttrib") && load(m, gl.PopAttrib, "glPopAttrib") &&
           load(m, gl.PushClientAttrib, "glPushClientAttrib") && load(m, gl.PopClientAttrib, "glPopClientAttrib") &&
           load(m, gl.Enable, "glEnable") && load(m, gl.Disable, "glDisable") && load(m, gl.Scissor, "glScissor") &&
           load(m, gl.ClearColor, "glClearColor") && load(m, gl.Clear, "glClear") && load(m, gl.ColorMask, "glColorMask") &&
           load(m, gl.DrawBuffer, "glDrawBuffer") && load(m, gl.ReadBuffer, "glReadBuffer") &&
           load(m, gl.PixelStorei, "glPixelStorei") && load(m, gl.ReadPixels, "glReadPixels") &&
           load(m, gl.GetIntegerv, "glGetIntegerv") && load(m, gl.GetError, "glGetError") &&
           load(m, gl.GetCurrentContext, "wglGetCurrentContext") && load(m, gl.GetProcAddress, "wglGetProcAddress");
}

void capture(int w, int h) {
    GLint pbo = 0;
    gl.GetIntegerv(GL_PIXEL_PACK_BUFFER_BINDING, &pbo);
    gl.GetError();  // ohne PBO-Erweiterung: GL_INVALID_ENUM von eben wegräumen
    if (pbo != 0) {
        event("Screenshot: Pixel-Pack-Buffer gebunden, übersprungen (OpenGL)");
        return;
    }
    uint8_t* dst = shotBegin(w, h);
    if (dst == nullptr) return;
    gl.PushAttrib(GL_PIXEL_MODE_BIT);
    gl.PushClientAttrib(GL_CLIENT_PIXEL_STORE_BIT);
    gl.PixelStorei(GL_PACK_ALIGNMENT, 1);
    gl.PixelStorei(GL_PACK_ROW_LENGTH, 0);
    gl.PixelStorei(GL_PACK_SKIP_ROWS, 0);
    gl.PixelStorei(GL_PACK_SKIP_PIXELS, 0);
    gl.ReadBuffer(GL_BACK);
    gl.ReadPixels(0, 0, w, h, GL_BGRA_EXT, GL_UNSIGNED_BYTE, dst);
    bool ok = gl.GetError() == GL_NO_ERROR;
    gl.PopClientAttrib();
    gl.PopAttrib();
    if (!ok) {
        shotAbort("glReadPixels fehlgeschlagen");
        return;
    }
    // OpenGL liefert die unterste Zeile zuerst
    const size_t row = static_cast<size_t>(w) * 4;
    uint8_t* tmp = static_cast<uint8_t*>(malloc(row));
    if (tmp != nullptr) {
        for (int y = 0; y < h / 2; ++y) {
            uint8_t* a = dst + y * row;
            uint8_t* b = dst + (h - 1 - y) * row;
            memcpy(tmp, a, row);
            memcpy(a, b, row);
            memcpy(b, tmp, row);
        }
        free(tmp);
    }
    for (size_t i = 3; i < row * h; i += 4) dst[i] = 255;
    shotCommit();
}

void draw(int w, int h, const DrawList& list) {
    using BindFbo = void(WINAPI*)(GLenum, GLuint);
    GLint fbo = 0;
    gl.GetIntegerv(GL_FRAMEBUFFER_BINDING_EXT, &fbo);
    gl.GetError();
    BindFbo bind = nullptr;
    if (fbo != 0) {
        bind = reinterpret_cast<BindFbo>(gl.GetProcAddress("glBindFramebufferEXT"));
        if (bind == nullptr) return;
        bind(GL_FRAMEBUFFER_EXT, 0);
    }
    gl.PushAttrib(GL_SCISSOR_BIT | GL_COLOR_BUFFER_BIT | GL_ENABLE_BIT);
    gl.Enable(GL_SCISSOR_TEST);
    gl.ColorMask(GL_TRUE, GL_TRUE, GL_TRUE, GL_TRUE);
    gl.DrawBuffer(GL_BACK);
    for (int c = 0; c < kColorCount; ++c) {
        if (list.count[c] == 0) continue;
        uint32_t v = rgb(static_cast<Color>(c));
        gl.ClearColor(((v >> 16) & 0xFF) / 255.0f, ((v >> 8) & 0xFF) / 255.0f, (v & 0xFF) / 255.0f, 1.0f);
        for (int i = 0; i < list.count[c]; ++i) {
            const Rect& r = list.rects[c][i];
            gl.Scissor(r.x, h - r.y - r.h, r.w, r.h);  // OpenGL zählt y von unten
            gl.Clear(GL_COLOR_BUFFER_BIT);
        }
    }
    gl.PopAttrib();
    if (bind != nullptr) bind(GL_FRAMEBUFFER_EXT, static_cast<GLuint>(fbo));
    (void)w;
}

void frame(HDC dc) {
    if (!g_glReady || gl.GetCurrentContext() == nullptr) return;
    HWND wnd = WindowFromDC(dc);
    RECT c;
    if (wnd == nullptr || !GetClientRect(wnd, &c) || c.right <= 0 || c.bottom <= 0) return;
    FrameOut f = onFrame("OpenGL", c.right, c.bottom);
    if (f.shot) capture(c.right, c.bottom);
    if (f.draw) draw(c.right, c.bottom, *f.list);
}

BOOL WINAPI WglSwap(HDC dc) {
    Guard g;
    if (!g.nested()) frame(dc);
    return g_wglSwap(dc);
}

BOOL WINAPI GdiSwap(HDC dc) {
    Guard g;
    if (!g.nested()) frame(dc);
    return g_gdiSwap(dc);
}

}  // namespace

int hookGl(HMODULE opengl32) {
    if (!loadGl(opengl32)) {
        event("OpenGL: Funktionen fehlen in opengl32.dll");
        return 0;
    }
    g_glReady = true;
    int ok = 0;
    const char* why = nullptr;
    void* wgl = reinterpret_cast<void*>(::GetProcAddress(opengl32, "wglSwapBuffers"));
    if (wgl != nullptr && patch::install(wgl, reinterpret_cast<const void*>(&WglSwap), reinterpret_cast<void**>(&g_wglSwap), &why)) ++ok;
    else event("OpenGL: wglSwapBuffers nicht umgeleitet: %s", why ? why : "nicht gefunden");
    why = nullptr;
    void* gdi = reinterpret_cast<void*>(::GetProcAddress(GetModuleHandleA("gdi32.dll"), "SwapBuffers"));
    if (gdi != nullptr && patch::install(gdi, reinterpret_cast<const void*>(&GdiSwap), reinterpret_cast<void**>(&g_gdiSwap), &why)) ++ok;
    else event("OpenGL: SwapBuffers nicht umgeleitet: %s", why ? why : "nicht gefunden");
    return ok;
}

}  // namespace xpfps
