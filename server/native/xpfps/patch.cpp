#include "xpfps/patch.h"

#include <windows.h>
#include <intrin.h>
#include <cstdint>
#include <cstring>

namespace xpfps::patch {

namespace {

size_t modrmLength(const uint8_t* p) {
    uint8_t mod = p[0] >> 6;
    uint8_t rm = p[0] & 7;
    size_t length = 1;
    if (mod == 3) {
        return length;
    }
    if (rm == 4) {
        length += 1;
        if (mod == 0 && (p[1] & 7) == 5) {
            length += 4;
        }
    } else if (mod == 0 && rm == 5) {
        length += 4;
    }
    if (mod == 1) {
        length += 1;
    } else if (mod == 2) {
        length += 4;
    }
    return length;
}

// Länge eines Prolog-Befehls, 0 = unbekannt. rel = E8/E9 (muss umgerechnet werden).
size_t decode(const uint8_t* p, bool* rel, bool* ends) {
    *rel = false;
    *ends = false;
    uint8_t op = p[0];
    switch (op) {
        case 0x50: case 0x51: case 0x52: case 0x53: case 0x54: case 0x55: case 0x56: case 0x57:
        case 0x58: case 0x59: case 0x5A: case 0x5B: case 0x5C: case 0x5D: case 0x5E: case 0x5F:
        case 0x90:
            return 1;
        case 0x6A:
            return 2;
        case 0x68: case 0xA1: case 0xA3:
        case 0xB8: case 0xB9: case 0xBA: case 0xBB: case 0xBC: case 0xBD: case 0xBE: case 0xBF:
            return 5;
        case 0x01: case 0x03: case 0x09: case 0x0B: case 0x21: case 0x23: case 0x29: case 0x2B:
        case 0x31: case 0x33: case 0x39: case 0x3B: case 0x85: case 0x89: case 0x8B: case 0x8D:
            return 1 + modrmLength(p + 1);
        case 0x83:
            return 1 + modrmLength(p + 1) + 1;
        case 0x81:
            return 1 + modrmLength(p + 1) + 4;
        case 0xC7:
            return ((p[1] >> 3) & 7) == 0 ? 1 + modrmLength(p + 1) + 4 : 0;
        case 0xE8:
            *rel = true;
            return 5;
        case 0xE9:
            *rel = true;
            *ends = true;
            return 5;
        case 0xFF: {
            uint8_t reg = (p[1] >> 3) & 7;
            if (reg == 0 || reg == 1 || reg == 2 || reg == 6) {
                return 1 + modrmLength(p + 1);
            }
            if (reg == 4) {
                *ends = true;
                return 1 + modrmLength(p + 1);
            }
            return 0;
        }
        case 0x64:
            if (p[1] == 0xA1) {
                return 6;
            }
            if (p[1] == 0x8B) {
                return 2 + modrmLength(p + 2);
            }
            return 0;
        default:
            return 0;
    }
}

// Schreibt opcode + rel32 nach buffer. placed = Adresse, an der der Befehl später steht (rel32 zählt ab dessen Ende).
void writeRel32(uint8_t* buffer, uint8_t opcode, const void* destination, const void* placed) {
    buffer[0] = opcode;
    int32_t rel = static_cast<int32_t>(reinterpret_cast<uintptr_t>(destination) - (reinterpret_cast<uintptr_t>(placed) + 5));
    std::memcpy(buffer + 1, &rel, 4);
}

void writeRel32(uint8_t* at, uint8_t opcode, const void* destination) {
    writeRel32(at, opcode, destination, at);
}

bool writeCode(void* at, const void* data, size_t size) {
    DWORD old = 0;
    if (!VirtualProtect(at, size, PAGE_EXECUTE_READWRITE, &old)) {
        return false;
    }
    if (size == 2) {
        // ein ausgerichteter 16-Bit-Schreibzugriff ist atomar, ein Thread sieht entweder 8B FF oder EB F9
        _InterlockedExchange16(static_cast<volatile short*>(at), *static_cast<const short*>(data));
    } else {
        std::memcpy(at, data, size);
    }
    VirtualProtect(at, size, old, &old);
    FlushInstructionCache(GetCurrentProcess(), at, size);
    return true;
}

uint8_t* g_pool = nullptr;
size_t g_poolUsed = 0;
const size_t kPoolSize = 4096;
const size_t kTrampolineSize = 32;

uint8_t* allocateTrampoline() {
    if (g_pool == nullptr || g_poolUsed + kTrampolineSize > kPoolSize) {
        g_pool = static_cast<uint8_t*>(VirtualAlloc(nullptr, kPoolSize, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE));
        g_poolUsed = 0;
        if (g_pool == nullptr) {
            return nullptr;
        }
    }
    uint8_t* p = g_pool + g_poolUsed;
    g_poolUsed += kTrampolineSize;
    std::memset(p, 0xCC, kTrampolineSize);
    return p;
}

bool hotpatch(uint8_t* code, const void* detour, void** original) {
    if (code[0] != 0x8B || code[1] != 0xFF || (reinterpret_cast<uintptr_t>(code) & 1) != 0) {
        return false;
    }
    for (int i = 1; i <= 5; ++i) {
        if (code[-i] != 0x90 && code[-i] != 0xCC) {
            return false;
        }
    }
    uint8_t jump[5];
    writeRel32(jump, 0xE9, detour, code - 5);
    // Reihenfolge: erst das Original freigeben, dann den langen Sprung, zuletzt der kurze Sprung am Anfang
    *original = code + 2;
    if (!writeCode(code - 5, jump, 5)) {
        *original = nullptr;
        return false;
    }
    const uint8_t shortJump[2] = {0xEB, 0xF9};
    return writeCode(code, shortJump, 2);
}

}  // namespace

bool install(void* target, const void* detour, void** original, const char** error) {
    const char* dummy = nullptr;
    const char*& why = error ? *error : dummy;
    why = nullptr;
    auto* code = static_cast<uint8_t*>(target);
    if (code == nullptr || detour == nullptr || original == nullptr) {
        why = "Ziel fehlt";
        return false;
    }
    if (code[0] == 0xEB && code[1] == 0xF9) {
        // Wohin zeigt der Sprung? Eine ältere xpfps-Version (nach einem Update von xpserver) ist kein Fremd-Overlay.
        why = "schon von einem anderen Programm umgeleitet (Overlay wie RTSS?)";
        if (code[-5] == 0xE9) {
            int32_t rel = 0;
            std::memcpy(&rel, code - 4, 4);
            HMODULE owner = nullptr;
            char name[MAX_PATH] = "";
            if (GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                                   reinterpret_cast<LPCSTR>(code + rel), &owner) &&
                GetModuleFileNameA(owner, name, sizeof(name)) && std::strstr(CharLowerA(name), "\\xpfps") != nullptr) {
                why = "schon von einer anderen xpfps-Version umgeleitet (Spiel lief schon vor dem Update von xpserver)";
            }
        }
        return false;
    }
    if (hotpatch(code, detour, original)) {
        return true;
    }

    uint8_t* trampoline = allocateTrampoline();
    if (trampoline == nullptr) {
        why = "kein Speicher für das Trampolin";
        return false;
    }
    size_t copied = 0;
    uint8_t* out = trampoline;
    bool ended = false;
    while (copied < 5) {
        bool rel = false, ends = false;
        size_t len = decode(code + copied, &rel, &ends);
        if (len == 0) {
            why = "unbekannter Befehl am Funktionsanfang";
            return false;
        }
        if (rel) {
            int32_t r = 0;
            std::memcpy(&r, code + copied + 1, 4);
            writeRel32(out, code[copied], code + copied + 5 + r);
        } else {
            std::memcpy(out, code + copied, len);
        }
        out += len;
        copied += len;
        if (ends) {
            ended = true;
            break;
        }
    }
    if (copied > 16 || out + 5 > trampoline + kTrampolineSize) {
        why = "Prolog zu lang";
        return false;
    }
    if (!ended) {
        writeRel32(out, 0xE9, code + copied);
    }
    FlushInstructionCache(GetCurrentProcess(), trampoline, kTrampolineSize);
    uint8_t patchBytes[16];
    std::memset(patchBytes, 0x90, sizeof(patchBytes));
    writeRel32(patchBytes, 0xE9, detour, code);
    *original = trampoline;
    if (!writeCode(code, patchBytes, copied)) {
        *original = nullptr;
        why = "Speicher nicht beschreibbar";
        return false;
    }
    return true;
}

}  // namespace xpfps::patch
