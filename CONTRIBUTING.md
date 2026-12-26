# Contributing

Release packaging, failure artifacts and reviewed dependency updates are described
in [maintenance](docs/MAINTENANCE.md). Unexpected crashes must be captured locally
without uploading data, copying firmware or silently continuing after a fatal error.

SpeedLink supports reading, editing, logging, engine diagnostics and separate
[Gen 1](docs/FLASHING.md) and [Gen 2](docs/GEN2_FLASHING.md) programming workflows.
See the [13 bundled layouts](docs/SUPPORTED_ROMS.md) and
[adapter test coverage](docs/ADAPTERS.md) before making compatibility claims.

The current app uses C#/.NET and WPF. Use the SDK pinned in `dotnet/global.json`.
From `dotnet/`, run:

```powershell
dotnet restore SpeedLink.slnx --locked-mode
dotnet test SpeedLink.slnx -c Release --no-restore --logger "trx;LogFileName=CSharp.trx" --results-directory TestResults
./tools/Verify-Regression.ps1 -Results TestResults/CSharp.trx
./tools/Verify-RomSaveIntegrity.ps1 -Results TestResults/CSharp.trx
./tools/Publish-Windows.ps1 -Output publish
```

Tests generate synthetic data in memory. They do not need a Mazda ROM, serial
adapter or vehicle, and they must not silently skip when private files are absent.
Fixture boot hashes are patched only within tests. Production profile recognition
must keep its independent pinned value.

ROM-save integrity is mandatory. See [Saving a revision](docs/EDITOR.md#save-a-revision).
Every editor ROM export must automatically receive its established checksum correction
and pass verification before publication. There is no opt-out. Profiles with a
verified validation-only policy must preserve valid native code and reject invalid
code without guessed repair. Verify the durable file readback, preserve originals,
and run `RomSaveIntegrityTests` across every supported editor profile. Definition
imports and alternate UI paths must retain the same mandatory save operation.

Keep protocol models in `dotnet/tests/SpeedLink.Tests`. The standalone desktop
smoke test uses its own synthetic peer with no adapter access.

Keep reader and logger allowlists read-only. Restrict programming requests to
the dedicated programming workflow for each generation. Record physical
qualification separately from synthetic test results.

Do not commit firmware dumps, customer backups, VINs, credentials, commercial
assemblies, vendor drivers or local research archives. Share a minimal synthetic
reproducer and redact local paths from logs. Never include an ECU image in a
release archive. Contributions use GPL-3.0-or-later.
