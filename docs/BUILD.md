# Building SpeedLink for Windows

Use the [release and maintenance workflow](MAINTENANCE.md) for public releases.
The tagged source is tested in GitHub, and that same EXE is packaged and published
with source, hashes and build provenance. Local builds are for development.

The current app uses C#/.NET 10 and WPF. Build on 64-bit Windows using the SDK
pinned in `dotnet/global.json`. From the repository root:

The SDK is pinned exactly, with roll-forward disabled. An implicit SDK dependency
can change between patches and invalidate locked restore. Upgrade the SDK and
its dependency locks together, then rerun the checks. See
[SDK selection](https://learn.microsoft.com/en-us/dotnet/core/tools/global-json)
and the [setup action](https://github.com/actions/setup-dotnet).

The bundled runtime is also pinned with `RuntimeFrameworkVersion` in
`dotnet/Directory.Build.props`. Update it with the SDK and dependency locks.
The standalone startup check reports its actual runtime and requires that exact
version in an x86 process. Self-contained releases need a rebuilt EXE to deliver
runtime patches; installing .NET separately does not update an existing EXE.

```powershell
Set-Location dotnet
dotnet restore SpeedLink.slnx --locked-mode
dotnet test SpeedLink.slnx -c Release --no-restore
./tools/Test-LoggerUi.ps1
./tools/Test-ReplayUi.ps1
./tools/Test-EditorUi.ps1
./tools/Test-DefinitionImportUi.ps1
./tools/Publish-Windows.ps1 -Output publish
```

Publish downloads the current NHTSA vPICList_lite plain release, builds the
offline VIN catalog subset, and embeds it in the executable. The catalog gzip is
not stored in Git. The first Identify extracts it to
`%LOCALAPPDATA%\SpeedLink\vpic.sqlite`. Decoding does not use the network.

The result is **`dotnet/publish/SpeedLink.exe`**, a self-contained Windows x86
executable. Users do not need to install .NET. Runtime libraries may extract to
a temporary folder, while backups stay in `data` beside the EXE. Help, licenses
and dependency notices are embedded. This 32-bit build runs on 64-bit Windows
and loads an installed 32-bit J2534 driver from the path that vendor registered.
Vgate uses its installed FTDI driver. No adapter drivers or ROMs are bundled. The EXE is unsigned.

The build script checks that its output folder contains one EXE and prints its
SHA-256. Release assets include a checksum file and matching source. Pinned SDK
and dependency lockfiles make the inputs explicit; builds do not promise
byte-identical executables.

See [C# validation](../dotnet/docs/Validation.md) for offline and isolated bench
coverage. A build or offline ECU model does not establish real ECU behavior.

## Release retention

The **Release retention** workflow runs after a release is published, with a
daily catch-up at 06:23 UTC. It keeps
the five newest published releases, including prereleases, ordered by
publication time. Older release entries and their attached downloads are
deleted. Drafts do not count toward the five and are left alone. Git tags and
source history are preserved, so tagged source remains available.

For a preview, open **Actions → Release retention → Run workflow**, leave
**dry_run** checked, and run it from the default branch. Uncheck it to perform
cleanup manually. The run log and summary report the outcome. Automated runs
perform cleanup without an additional prompt.

The workflow tests the retention logic before cleanup, uses a repository-scoped
token, serializes cleanup runs and verifies that existing tags retain their
original references. Run the offline checks with:

```sh
node --test .github/scripts/release-retention.test.mjs
```

The daily catch-up also covers releases created using another workflow's
`GITHUB_TOKEN`, which does not trigger follow-on release workflows. See
[workflow trigger rules](https://docs.github.com/en/actions/how-tos/writing-workflows/choosing-when-your-workflow-runs/triggering-a-workflow).

## Publish a version

Set the version in `dotnet/Directory.Build.props` and add its changelog entry
in the same PR. When the PR merges into `main`, the Release workflow detects
the version change and runs the Windows checks on the merged commit. Once they
pass, GitHub verifies and publishes the tested executable and exact source
archive with hashes and provenance. Merges that keep the same version run the
Windows checks only.

To start a release explicitly, use **Run workflow** with the matching version
tag or push a matching `v*` tag that points to a commit on `main`. These routes
use the same checks and verify the source commit before publishing.
