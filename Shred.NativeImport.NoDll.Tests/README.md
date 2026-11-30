# Native Shred import safety without the ruleset

This standalone headless test references only official osu! packages. It starts a fresh profile with no Shred assembly or custom ruleset installed.

Build and run against an actual native export produced by Shred:

```sh
dotnet build NoDllProbe.csproj -c Release
dotnet bin/Release/net10.0/NoDllProbe.dll --native-source /absolute/path/to/exported.osz
```

The argument also accepts a native `.olz` archive or a standalone native `.osu` file. The original supplied file is never imported directly or modified: the test copies an archive into its temporary profile and extracts a native payload for additional cases.

Checks cover the exact supplied archive (when present), the same native payload in pure and mixed `.osz`/`.olz` archives, stream-based import, raw `.osu` handling, and ordinary imports before and after rejection. It verifies that failed imports leave the source archive intact, do not create partial sets or change existing map metadata/hashes, and leave the game running. Raw `.osu` is not registered by the tested stock clients and is safely ignored.

Run the same source against both `2026.916.0` and `2026.1124.0` official package versions. The first is the default; use `dotnet build -c Release -p:OsuPackageVersion=2026.1124.0` for the second. The property changes all five package references together. No Shred project or assembly reference may be added to this project.

Expected import-error messages are part of this test: the success criterion is a controlled rejected import with no propagated exception, catalogue mutation, deleted source file, or process crash. A passed run ends with `PASS no-DLL safety probe`.

Without an argument, the legacy feasibility fixtures remain available through `SHRED_PROBE_FORMAT=json-shred` and `SHRED_PROBE_FORMAT=json-empty`. Those synthetic cases do not replace validation against an actual export.
