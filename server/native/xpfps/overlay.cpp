#include "xpfps/overlay.h"

#include <algorithm>

namespace xpfps {

namespace {

// Ziffern 3x5, eine Zeile pro Byte, Bit 2 = linke Spalte.
const uint8_t kGlyphs[10][5] = {
    {7, 5, 5, 5, 7}, {2, 6, 2, 2, 7}, {7, 1, 7, 4, 7}, {7, 1, 7, 1, 7}, {5, 5, 7, 1, 1},
    {7, 4, 7, 1, 7}, {7, 4, 7, 5, 7}, {7, 1, 1, 1, 1}, {7, 5, 7, 5, 7}, {7, 5, 7, 1, 7},
};

// Ziffer als Rechtecke: pro Zeile ein Rechteck je zusammenhängendem Lauf gesetzter Pixel.
void digit(int d, int x, int y, int s, Color c, DrawList& out) {
    for (int row = 0; row < 5; ++row) {
        uint8_t bits = kGlyphs[d][row];
        int col = 0;
        while (col < 3) {
            if (!(bits & (4 >> col))) {
                ++col;
                continue;
            }
            int start = col;
            while (col < 3 && (bits & (4 >> col))) {
                ++col;
            }
            out.add(c, x + start * s, y + row * s, (col - start) * s, s);
        }
    }
}

}  // namespace

uint32_t rgb(Color c) {
    switch (c) {
        case kShadow: return 0x000000;
        case kText: return 0xFFE020;
        case kTextFlash: return 0xFFFFFF;
        case kChartBg: return 0x101010;
        case kBar: return 0xC8B020;
        case kSpike: return 0xFF3020;
        default: return 0;
    }
}

void DrawList::clear() {
    for (int i = 0; i < kColorCount; ++i) {
        count[i] = 0;
    }
}

void DrawList::add(Color c, int x, int y, int w, int h) {
    if (w <= 0 || h <= 0 || count[c] >= kMax) {
        return;
    }
    rects[c][count[c]++] = Rect{x, y, w, h};
}

int DrawList::total() const {
    int n = 0;
    for (int i = 0; i < kColorCount; ++i) {
        n += count[i];
    }
    return n;
}

void Stats::frame(double nowMs) {
    ++frames_;
    if (last_ >= 0) {
        double ft = nowMs - last_;
        if (ft > 2000) {
            // lange Pause (Ladebildschirm, Alt+Tab): neu anfangen, sonst steht eine Riesenspitze im Chart
            count_ = 0;
            windowStart_ = nowMs;
            windowFrames_ = 0;
        } else {
            history_[head_] = static_cast<float>(ft);
            head_ = (head_ + 1) % kHistory;
            if (count_ < kHistory) {
                ++count_;
            }
        }
    }
    last_ = nowMs;
    if (windowStart_ < 0) {
        windowStart_ = nowMs;
        return;
    }
    ++windowFrames_;
    double elapsed = nowMs - windowStart_;
    if (elapsed >= 1000) {
        fps_ = static_cast<int>(windowFrames_ * 1000.0 / elapsed + 0.5);
        windowStart_ = nowMs;
        windowFrames_ = 0;
    }
}

float Stats::frametime(int age) const {
    if (age < 0 || age >= count_) {
        return 0;
    }
    return history_[(head_ - 1 - age + kHistory * 2) % kHistory];
}

int scale(int height) {
    return std::min(8, std::max(2, height / 160));
}

bool isSpike(float ms, float average) {
    return average > 0 && ms > average * 1.5f && ms > average + 4.0f;
}

void build(const Stats& stats, int corner, bool flash, int width, int height, DrawList& out) {
    out.clear();
    if (corner < 0 || corner > 3 || width < 64 || height < 48) {
        return;
    }
    const int s = scale(height);
    const int margin = 2 * s;
    const int shadow = std::max(1, s / 2);

    char text[12];
    int fps = std::min(stats.fps(), 99999);
    int len = 0;
    do {
        text[len++] = static_cast<char>('0' + fps % 10);
        fps /= 10;
    } while (fps > 0);
    const int numW = len * 4 * s - s;
    const int numH = 5 * s;

    const int bw = std::max(1, s / 2);
    const int pad = s;
    const int chartW = kBars * bw + 2 * pad;
    const int chartH = 8 * s + 2 * pad;
    const int blockW = std::max(numW, chartW);
    const int blockH = numH + 2 * s + chartH;

    const bool right = corner == 1 || corner == 2;
    const bool bottom = corner == 2 || corner == 3;
    const int bx = right ? width - margin - blockW : margin;
    const int by = bottom ? height - margin - blockH : margin;

    // Zahl, bündig zur Ecke
    int nx = right ? bx + blockW - numW - shadow : bx;  // Schatten bleibt innerhalb des Rands
    Color tc = flash ? kTextFlash : kText;
    for (int i = len - 1, k = 0; i >= 0; --i, ++k) {
        int d = text[i] - '0';
        digit(d, nx + k * 4 * s + shadow, by + shadow, s, kShadow, out);
        digit(d, nx + k * 4 * s, by, s, tc, out);
    }

    // Chart: neuestes Bild rechts
    int cx = right ? bx + blockW - chartW : bx;
    int cy = by + numH + 2 * s;
    out.add(kChartBg, cx, cy, chartW, chartH);
    int n = std::min(stats.count(), kBars);
    if (n == 0) {
        return;
    }
    float sum = 0;
    for (int i = 0; i < n; ++i) {
        sum += stats.frametime(i);
    }
    float avg = sum / n;
    float top = std::max(avg * 2.5f, 25.0f);  // Skala: normaler Balken bei etwa 40 %, Spitzen stoßen oben an
    int inner = chartH - 2 * pad;
    for (int i = 0; i < n; ++i) {
        float ft = stats.frametime(i);
        int h = static_cast<int>(ft / top * inner + 0.5f);
        h = std::min(inner, std::max(1, h));
        int x = cx + pad + (kBars - 1 - i) * bw;
        out.add(isSpike(ft, avg) ? kSpike : kBar, x, cy + pad + inner - h, bw, h);
    }
}

}  // namespace xpfps
