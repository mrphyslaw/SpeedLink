# Logger ROM coverage

SpeedLink includes fourteen logger profiles, with twelve Gen 1 profiles and two
Gen 2 profiles. Each logger profile uses its own identifier records, MAP
calibration locations and code guards. The existing 40-channel baseline was
checked separately in every image. Direct-injection duty on the twelve Gen 1 profiles uses the open calibration's injection window.

| ROM | Parameters | Distinct enhanced identifiers | Excluded baseline parameters | Native vectors |
| --- | ---: | ---: | ---: | ---: |
| L38KEG000 | 40 | 34 | 0 | 300 |
| L38KEH000 | 40 | 34 | 0 | 300 |
| L39SED000 | 40 | 34 | 0 | 300 |
| L39SEE000 | 40 | 34 | 0 | 300 |
| L39SEF000 | 40 | 34 | 0 | 300 |
| L3M6EG000 | 35 | 30 | 5 | 249 |
| L3M7EF000 | 37 | 31 | 3 | 279 |
| L3M7EH000 | 37 | 31 | 3 | 279 |
| L35HEH000 | 38 | 32 | 2 | 286 |
| L37JEF000 | 38 | 32 | 2 | 286 |
| L33XEH000 | 37 | 31 | 3 | 279 |
| L3P4EM000 | 37 | 31 | 3 | 279 |
| L3CGEE000 | 24 | 20 | 20 | 84 |
| L3ECEA000 | 26 | 22 | 18 | 92 |

The counts above describe native enhanced identifiers. The runtime combines
byte-equivalent RPM, absolute-load, spark, MAF and fuel-pressure fields on the
twelve checked Gen 1 layouts. Selecting all five saves four wire requests per
scan. L3M6EG000 goes from 30 to 26, and L37JEF000 goes from 32 to 28. Gen 2
uses 20 separate identifiers for L3CGEE000 and 22 for L3ECEA000. Selection and calculated dependencies determine
the actual plan. The [alias fixtures](Mode01_Aliases.vectors.json) cover 60
curated native cases.

The native checks execute bounded original ROM routines with synthetic RAM.
L3M7EH000 passed 217 independent numeric checks and all 325 legal Mode 01
alias orders and subsets. Its 279 test vectors include two synthetic calculations
for the injection window and available pulse duration.
L37JEF000 adds 224 independent numeric checks and 325 legal Mode 01 alias orders
and subsets. It uses the MAP calibration from the current matching ECU backup.
Read-only query and recording workflows passed on one L3M6EG000 bench ECU with
vLinker FS and Tactrix. The catalog includes 509 ROM/channel combinations.
Physical values and running-engine rates remain to be checked, including CX-7
adapter acceptance. [Bench measurements](../../docs/LOGGER_PERFORMANCE.md)

## Parameters excluded from the current profiles

An excluded channel is not offered or polled by this draft. A similar signal may exist through another interface; that has not been established.

L3M6EG000: Desired fuel rail pressure, Fuel injection amount, Ambient air temperature, Catalyst temperature, Neutral switch. The checked native status encoder does not populate the neutral-switch bit; SpeedLink does not present a permanent zero as a neutral reading.

L3M7EF000 and L3M7EH000 exclude desired fuel rail pressure, fuel injection amount and ambient air temperature.

L35HEH000: Desired fuel rail pressure, Ambient air temperature.

L37JEF000: Desired fuel rail pressure, Ambient air temperature.

L33XEH000: Desired fuel rail pressure, Ambient air temperature, Catalyst temperature.

L3P4EM000: Desired fuel rail pressure, Fuel injection amount, Ambient air temperature.

L3M6EG000, L3M7EF000 and L3P4EM000 export pulsewidth directly from a different internal producer. Its wire scale remains 0.008 ms/count; its profile does not substitute pulsewidth for fuel injection amount. Older revisions also use a direct percentage source for primary fuel trim. Those paths were checked independently.

The selected ROM must match the live ECU calibration ID. Load the vehicle's current full backup so MAP/boost readings use the correct calibration. Unknown ROMs remain readable; their logger layout is not guessed.

See `All_ROM_Coverage.csv` for every included/excluded channel and `All_ROM_ECU_Checklist.csv` for the remaining live checks. The earlier `Coverage.md` and `ECU_Test_Checklist.csv` retain the original L38KEH000 research view.

L3CGEE000 uses independently checked Gen 2 identifiers and conversions. It also
offers calculated load and absolute throttle position beyond the older baseline.
Calculated injector duty uses identifier 036C and the open calibration's injection window. The 20 unoffered baseline channels have no established active interface in this
release; this is not a claim that all comparable ECU signals are absent. Ambient
temperature is disabled in the checked lookup. See [Gen 2 limits](../../docs/GEN2.md).

L3ECEA000 adds ambient-air and catalyst temperature to the shared Gen 2 set, plus calculated injection pulse width 036C and calibration-window injector duty. Its own native descriptors, support flags, response buffers, MAP
calibration and physical encoders passed 519 checks. All 92 offline decoder
vectors passed. Duty is unavailable unless the loaded ROM supplies the injection window. Live ECU acceptance, sensor values and rates remain pending.
