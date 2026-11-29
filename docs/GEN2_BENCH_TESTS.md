# Gen 2 bench results — 29 November 2026

ECU: **L3ECEA000L3T6020**, isolated bench, engine stopped and supply near 13.9 V.
Only one adapter issued diagnostic requests at a time.

| Test | Application transfer | Verification |
| --- | --- | --- |
| Tactrix stock write | 74.9 seconds | Two exact 1 MiB readbacks |
| vLinker COM baseline stock write | 272.6 seconds | Two exact 1 MiB readbacks |
| Tactrix early interruption → vLinker FTDI stock recovery | 95.8 seconds | Two exact 1 MiB readbacks |
| vLinker late interruption → Tactrix stock recovery | 74.5 seconds | Two exact 1 MiB readbacks |

All eight complete captures matched the original image, including both retained
boot regions. Each completed write also passed all ten region CRC16 checks,
native validity, reset acknowledgement and normal application identification.
The released vLinker path uses FTDI D2XX, as in the recovery row.

The early interruption stopped after the first acknowledged 256-byte application
block. The late interruption stopped after block 3,967, leaving the final
256-byte block and its validity marker unwritten. Both followed all ten erases.

Each interrupted test used an acknowledged diagnostic reset followed by a fresh
host connection. Positive native boot-interface/default-state replies and
absence of normal application identity were recorded. Recovery rewrote the
whole original application. A recovery attempt on the healthy restored ECU
correctly refused after its identity request, without programming or erase.

Final probes through both adapters confirmed the expected normal identity and
zero RPM. FTDI restored its original latency setting without a cleanup warning.

**Not tested:** physical cold power-cycle recovery, interruption during a busy
erase or an unacknowledged program operation, in-vehicle Gen 2 programming, or
physical L3CGEE000 programming. These results do not qualify every Gen 2 ECU or
every possible failure condition. [Gen 2 guide](GEN2_FLASHING.md)
