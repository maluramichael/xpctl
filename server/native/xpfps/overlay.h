// FPS-Zählung und Aufbau der Anzeige als Liste farbiger Rechtecke, unabhängig von der Grafik-API.
// Jede API füllt die Rechtecke auf ihre billigste Art (D3D: Clear mit Rechteckliste, OpenGL: Scissor + glClear,
// DirectDraw: Blt mit Farbfüllung). Keine Texturen, keine Zustände, nichts, was bei Reset neu angelegt werden muss.
#pragma once

#include <cstdint>

namespace xpfps {

struct Rect {
    int x, y, w, h;
};

enum Color { kShadow = 0, kText, kTextFlash, kChartBg, kBar, kSpike, kColorCount };

// 0xRRGGBB je Farbe
uint32_t rgb(Color c);

struct DrawList {
    static const int kMax = 192;
    Rect rects[kColorCount][kMax];
    int count[kColorCount];
    void clear();
    void add(Color c, int x, int y, int w, int h);
    int total() const;
};

// Frametimes und FPS. FPS wie bei Fraps: Bilder je volle Sekunde, die Zahl ändert sich einmal pro Sekunde.
class Stats {
public:
    static const int kHistory = 128;
    void frame(double nowMs);
    int fps() const { return fps_; }
    int count() const { return count_; }
    float frametime(int age) const;  // age 0 = neuestes Bild, in ms
    uint32_t frames() const { return frames_; }

private:
    float history_[kHistory] = {};
    int head_ = 0;
    int count_ = 0;
    double last_ = -1;
    double windowStart_ = -1;
    int windowFrames_ = 0;
    int fps_ = 0;
    uint32_t frames_ = 0;
};

const int kBars = 100;     // Balken im Chart, einer pro Bild
const int kCorners = 5;    // 4 Ecken + aus

// Pixelgröße der Ziffern je Bildhöhe (3 bei 480, 4 bei 768, 6 bei 1080, höchstens 8).
int scale(int height);

// Spitze im Chart: deutlich länger als der Schnitt.
bool isSpike(float ms, float average);

// Baut die Anzeige: FPS-Zahl (gelb, weiß kurz nach einem Screenshot), darunter das Chart der letzten kBars Frametimes.
// corner 0..3, 4 = nichts zeichnen.
void build(const Stats& stats, int corner, bool flash, int width, int height, DrawList& out);

}  // namespace xpfps
