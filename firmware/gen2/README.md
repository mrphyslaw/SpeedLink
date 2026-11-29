# Gen 2 ECU RAM program

This is a separate PowerPC Book E program downloaded into ECU RAM by SpeedLink.
It executes on the ECU, not in the Windows host process. The committed
`driver.bin` is the exact 3,264-byte program used in the recorded
[L3ECEA000 bench tests](../../docs/GEN2_BENCH_TESTS.md).

SHA-256: `fc5c00b15bc5594ea6e8af7d934697b381fa7caf934526e97bb72916255b2468`.

The MIT-licensed wrapper implements the retained loader's four-entry ABI, private
caller stack frames, timer/pending/watchdog callback and strict MPC5534/flash
geometry checks. It maps only the ten allowed application ranges, protects
both retained boot sectors, and checks erased/programmed memory in addition to
the flash controller result.

The unchanged Freescale MPC5500 H7F 3.2.3 FlashInit, FlashErase and FlashProgram
object routines are provided in their original C-array representation under
`vendor/`. Their source and machine-code hashes are recorded in
`vendor/manifest.json`. Their original
[Freescale license](vendor/LICENSE.txt) applies to those routines; the
[MIT license](LICENSE) applies to the new wrapper/build sources. The host
application retains its GPL-3.0-or-later license.

## Rebuild

Use Python 3 and Zig **0.15.2**, with an output directory outside this source
folder:

```text
python firmware/gen2/build.py --zig <path-to-zig> --output <separate-build-folder>
```

The script validates the vendor inputs, builds a freestanding PowerPC image,
rejects BSS or oversized output, and requires the exact bench-tested image hash.
It does not communicate with an ECU or replace the committed image. Normal
Windows builds embed the committed program and do not need Zig.

Changing driver instructions requires new model and physical qualification;
changing the expected hash alone does not establish compatibility.
