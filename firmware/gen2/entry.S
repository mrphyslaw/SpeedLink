/* SPDX-License-Identifier: MIT
 * Copyright (c) 2026 mrphyslaw
 */
/* The resident VLE caller reserves an eight-byte frame and saves LR at SP+4.
 * LLVM's Book E callee may use caller SP+4 for its own LR save. Give it a
 * private standard linkage/outgoing-argument area before entering C.
 */
.section .text.entry,"ax",@progbits
.macro ENTRY name
.balign 4
.global \name\()_entry
\name\()_entry:
    stwu 1,-128(1)
    mflr 0
    stw 0,124(1)
    bl \name
    lwz 0,124(1)
    mtlr 0
    addi 1,1,128
    blr
.endm
ENTRY initialize
ENTRY deinitialize
ENTRY erase
ENTRY program
