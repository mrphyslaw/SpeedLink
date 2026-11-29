/* SPDX-License-Identifier: MIT
 * Copyright (c) 2026 mrphyslaw
 */
ENTRY(initialize_entry)
SECTIONS {
  . = 0x40008000;
  .header : { BYTE(1); BYTE(0); BYTE(255); BYTE(85);
    LONG(initialize_entry); LONG(deinitialize_entry); LONG(erase_entry); LONG(program_entry); }
  .text : { *(.text*) }
  .rodata : { *(.rodata*) }
  .data : { *(.data*) }
  .bss : { *(.bss*) }
  /DISCARD/ : { *(.comment*) *(.eh_frame*) *(.note*) }
  ASSERT(. <= 0x40009000, "Driver exceeds resident download window")
}
