/* SPDX-License-Identifier: MIT
 * Copyright (c) 2026 mrphyslaw
 */
/* Gen 2 MPC5534 RAM driver wrapper. See README.md for bench qualification.
 * Book E entry points for the resident Mazda loader's four-vector ABI.
 * Vendor flash algorithms are linked separately with their original license.
 */
typedef unsigned char u8;
typedef unsigned short u16;
typedef unsigned int u32;
typedef struct { u32 reg, base, size, shadow, shadowSize, low, mid, high, page, debug; } Config;
typedef struct {
    u32 prefix, status, address, length, source, support;
    Config *config;
    u32 zero, timer, watchdog;
} Params;
extern u32 FlashInit(Config *);
extern u32 FlashErase(Config *, u32, u32, u32, u32, void (*)(void));
extern u32 FlashProgram(Config *, u32, u32, u32, void (*)(void));
#define BYTE(a) (*(volatile u8 *)(a))
#define HALF(a) (*(volatile u16 *)(a))
#define WORD(a) (*(volatile u32 *)(a))
#define CONFIG ((Config *)0x4000abb8u)
#define MCR 0xc3f88000u
#define BAD_ABI 0xe001u
#define BAD_CHIP 0xe002u
#define BAD_RANGE 0xe003u
#define BAD_SOURCE 0xe004u
#define VERIFY_ERROR 0xe005u
#define BAD_LOCK 0xe006u

/* Reimplementation of 1F436/1C64A, executing entirely in Book E RAM.
 * No calls into flash, the copied VLE templates, or unresolved relocations.
 */
__attribute__((used, noinline)) void poll(void) {
    u32 tick;
    /* Ghidra names this spr150 in hexadecimal: TSR is decimal SPR 336. */
    __asm__ volatile ("mfspr %0,336" : "=r"(tick));
    tick &= 0x08000000u;
    if (BYTE(0x4000ac02u) != 1 || !tick) return;
    __asm__ volatile ("mtspr 336,%0" :: "r"(tick) : "memory");
    if (HALF(0x4000ac00u) > 0) {
        HALF(0x4000ac00u)--;
        if (HALF(0x4000ac00u) < 2000 && (HALF(0x4000aaa8u) & 1)) {
            HALF(0xfffc8080u) = HALF(0x4000ab64u) | 0xc00u;
            HALF(0x4000abe6u) = HALF(0x4000ab68u);
            HALF(0x4000ac00u) = 4000;
        }
    }
    if (BYTE(0x4000ae0cu)) {
        BYTE(0x4000ae0cu)--;
        if (!BYTE(0x4000ae0cu)) {
            if (!(BYTE(0xc3f90869u) & 1) || (BYTE(0xc3f90872u) & 1))
                BYTE(0xc3f90663u) ^= 1;
            BYTE(0x4000ae0cu) = 5;
        }
    }
}

static int abi(Params *p) {
    return (u32)p == 0x4000ab78u && p->config == CONFIG &&
        p->support == 0x4000ac04u && p->timer == 0x4000ac00u &&
        p->watchdog == 0x4000ae0cu;
}
static int geometry(Config *c) {
    return c->reg == MCR && c->base == 0 && c->size == 0x100000u &&
        c->shadow == 0xfffc00u && c->shadowSize == 0x400u &&
        c->low == 6 && c->mid == 2 && c->high == 4 && c->page == 1 && c->debug == 0;
}
static int range(u32 at, u32 length) {
    return length && at < 0x100000u && length <= 0x100000u - at &&
        ((at >= 0x4000u && at + length <= 0x1c000u) || at >= 0x20000u);
}
/* Keep the two retained boot sectors locked even if the resident initializer
 * cleared its lock masks. Low and secondary low use bits 0 and 3.
 */
static int locks(void) {
    WORD(MCR + 4) = 0xa1a11111u;
    WORD(MCR + 4) = 9;
    WORD(MCR + 8) = 0xb2b22222u;
    WORD(MCR + 8) = 0;
    WORD(MCR + 12) = 0xc3c33333u;
    WORD(MCR + 12) = 9;
    __asm__ volatile ("msync" ::: "memory");
    return (WORD(MCR + 4) & 0x3003fu) == 9 &&
        (WORD(MCR + 12) & 0x3fu) == 9 && (WORD(MCR + 8) & 15) == 0;
}
__attribute__((used)) void initialize(Params *p) {
    if (!abi(p)) { p->status = BAD_ABI; return; }
    /* The native initializer's supported H7Fb geometry is MPC5534. Reject
     * unidentified silicon/revision before enabling erase/program.
     */
    u32 midr = WORD(0xc3f90004u);
    if ((midr >> 16) != 0x5534u || !(midr & 0xfff0u)) { p->status = BAD_CHIP; return; }
    p->status = FlashInit(p->config);
    if (p->status) return;
    if (!geometry(p->config)) { p->status = BAD_CHIP; return; }
    p->status = locks() ? 0 : BAD_LOCK;
}
__attribute__((used)) void deinitialize(Params *p) {
    p->status = abi(p) ? 0 : BAD_ABI;
}
__attribute__((used)) void erase(Params *p) {
    if (!abi(p) || !geometry(p->config)) { p->status = BAD_ABI; return; }
    u32 at = p->address, len = p->length, low = 0, mid = 0, high = 0;
    /* Exact resident windows. Never round a caller's range into another block. */
    if (at == 0x4000u && len == 0xc000u) low = 2;
    else if (at == 0x10000u && len == 0xc000u) low = 4;
    else if (at == 0x20000u && len == 0x10000u) low = 16;
    else if (at == 0x30000u && len == 0x10000u) low = 32;
    else if (len == 0x20000u && at >= 0x40000u && at < 0x80000u && !(at & 0x1ffffu))
        mid = 1u << ((at - 0x40000u) >> 17);
    else if (len == 0x20000u && at >= 0x80000u && at < 0x100000u && !(at & 0x1ffffu))
        high = 1u << ((at - 0x80000u) >> 17);
    else { p->status = BAD_RANGE; return; }
    if (!locks()) { p->status = BAD_LOCK; return; }
    p->status = FlashErase(p->config, 0, low, mid, high, poll);
    if (p->status) return;
    /* Vendor success alone does not prove that a locked block changed. */
    for (u32 i = 0; i < len; i += 4) {
        if (WORD(at + i) != 0xffffffffu) { p->status = VERIFY_ERROR; return; }
        poll();
    }
}
__attribute__((used)) void program(Params *p) {
    if (!abi(p) || !geometry(p->config)) { p->status = BAD_ABI; return; }
    u32 at = p->address, len = p->length, src = p->source;
    if (!range(at, len) || (at & 7) || (len & 7) || len > 256) { p->status = BAD_RANGE; return; }
    if (src != 0x4000a998u) { p->status = BAD_SOURCE; return; }
    p->status = FlashProgram(p->config, at, len, src, poll);
    if (p->status) return;
    for (u32 i = 0; i < len; i += 4)
        if (WORD(at + i) != WORD(src + i)) { p->status = VERIFY_ERROR; return; }
}
