# License and acknowledgements

The fourteen bundled tuning XML files, ROM identities and checksum layouts follow
[MazdaSpeedDefs](https://github.com/mrphyslaw/MazdaSpeedDefs), copyright (c) 2026
mrphyslaw, under the MIT license. Its notice is retained in
`third_party/MazdaSpeedDefs-LICENSE.txt` and bundled under Help & licenses.

SpeedLink application and test code:
Copyright (C) 2026 SpeedLink contributors.
Licensed under GNU GPL version 3 or, at your option, any later version.
The complete license is in LICENSE. Distributed without warranty.

Public Mazdaspeed protocol implementations consulted during research:

- LibreTuner / Overboost: https://github.com/LibreTuner/LibreTuner
  Source snapshot 2324351928eb4bfe44cec119b57490fb04a2f135;
  Overboost 0.1.4 tag 8128a0098693eddcf1cf6d3a203b7a46d50cf162.
- mzr-disi-utils: https://github.com/jcmnn/mzr-disi-utils
  Snapshot 2b470a88314ffa3037681cb58d36681efd5829af.
- tuneutils: https://github.com/LibreTuner/tuneutils
  Snapshot e2065c6d1d1bdf65db8ef64d083fa91484fc590f.

These references are acknowledgements of research inputs, not claims of
endorsement or compatibility. No reference repository, firmware image,
commercial assembly or vendor driver is bundled with this release.

The current C#/.NET executable includes .NET and WPF. Its dependency notices and
FTDI API acknowledgement are documented in [C# attributions](dotnet/ATTRIBUTIONS.md)
and embedded under Help & licenses. Adapter drivers are installed separately.

Mazda, Mazdaspeed and vLinker names identify the platform and supported hardware.
SpeedLink is an independent project and is not affiliated with those vendors.

## Gen 2 ECU RAM program

The separately executed ECU RAM program uses an MIT-licensed SpeedLink wrapper
and Freescale MPC5500 H7F 3.2.3 FlashInit, FlashErase and FlashProgram routines.
Their original distribution license is retained in
[firmware/gen2/vendor/LICENSE.txt](firmware/gen2/vendor/LICENSE.txt) and bundled
under Help & licenses. These routines are not relicensed under the host application license.
