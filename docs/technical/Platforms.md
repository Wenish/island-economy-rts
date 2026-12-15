# Desktop builds and verification · 0.0.1

## Produce the three packages

Use the [source setup](../../README.md) and matching 4.8 stable Mono export templates. The scripts read [pinned versions](../../tools/versions.env). Use Bash on macOS or Linux with curl, unzip, zip and tar. From the repository root run the following after tests.

```sh
tools/build/export.sh --check
tools/build/export.sh --install-templates --require-steam --version 0.0.1-dev windows macos linux
```

The second command downloads missing templates into the current user's Godot directory. Omit platform names for all three. On Windows use PowerShell 7 with the GODOT variable set to the editor console executable.

```powershell
./tools/build/export.ps1 -Platforms windows -InstallTemplates -RequireSteam -Version 0.0.1-dev
```

For Unix executable permissions build Linux and macOS packages on macOS or Linux. The Build workflow can be dispatched or triggered by a v-prefixed tag. It uses Ubuntu, publishes separate Actions artifacts and does not create a release or publish to Steam. The CI workflow builds and tests on Windows, macOS arm64 and Linux, then runs Godot Quick Play and two-process TCP tests headlessly. Logs and TRX output distinguish those checks from native standalone gameplay.

## Development packages

The client uses Forward+ with Metal on macOS and Vulkan on Windows and Linux. Use a supported graphics driver and desktop audio stack. Exports contain the .NET runtime. Each archive in `build/dist` starts with IslandEconomyRTS and the requested version. Keep the full archive contents together.

| Package suffix | Entry point | Steam library |
|---|---|---|
| windows-x86_64.zip | IslandEconomyRTS.exe | steam_api64.dll |
| macos-universal.zip | Island Economy RTS.app/Contents/MacOS/Island Economy RTS | libsteam_api.dylib (arm64 + x86_64) |
| linux-x86_64.tar.gz | IslandEconomyRTS.x86_64 | libsteam_api.so |

On Linux extract with `tar -xzf` and check `chmod +x IslandEconomyRTS.x86_64` if permissions were lost. Verify system graphics, audio and libc compatibility on the target distribution. The Windows development executable is unsigned. For public distribution sign and timestamp the executable and installer. The macOS bundle is ad hoc signed. For public distribution sign nested binaries and the bundle with Developer ID, preserve required .NET runtime entitlements, notarize and staple. Verify on a clean machine.

Use one OS-filtered Steam depot per archive with the matching launch path above, both Mac architectures in the same depot, the same project App ID and matching game content. Keep data directories and licences intact. Do not ship steam_appid.txt or credentials. Check packaging against the linked [notices](../../tools/build/THIRD_PARTY_NOTICES.md). Production signing, Steam deployment and remote export jobs remain pending.

## Verification on 2026-12-15

CI means a native runner with the .NET editor in headless mode. Export means the package was produced on Apple Silicon and checked for managed and native libraries. An exported package still needs a native launch. Local checks used an Apple M4. The Mac app passed ad hoc signature verification and windowed smoke with grid building, road and residence drags, demolition, finance, cargo, route changes and save restoration. All eight scenario launches were checked headlessly in the editor.

| Check | Windows x64 | Mac arm64 | Mac Intel | Linux x64 |
|---|---|---|---|---|
| Compilation | CI | Local + CI | Cross-export | CI |
| Automated tests | CI | 256 local + CI | Pending | CI |
| Standalone export | Passed | Passed | Universal slice included | Passed |
| Standalone launch | Pending | Passed | Pending | Pending |
| Offline gameplay | CI smoke | Windowed smoke | Pending | CI smoke |
| Save/load | CI smoke | Smoke + tests | Pending | CI smoke |
| Steam initialization | Pending | Pending | Pending | Pending |
| Steam lobby | Pending | Pending | Pending | Pending |
| Host | TCP CI | TCP app + editor | Pending | TCP CI |
| Join | TCP CI | TCP app + editor | Pending | TCP CI |

The [Windows x64](https://github.com/Wenish/island-economy-rts/actions/runs/49593780439/job/152718077852) and [Linux x64](https://github.com/Wenish/island-economy-rts/actions/runs/49593780439/job/152718077783) jobs passed compilation, tests, editor import, Quick Play and two-process TCP on 16f379e. The [macOS arm64 job](https://github.com/Wenish/island-economy-rts/actions/runs/49591486844/job/152710021334) passed those checks on ba7fd33. Local Apple Silicon checks also cover the final exported client.

The following table records host and guest combinations separately. Automated TCP checks use two processes on one machine. Steam combinations remain pending. Follow the [manual checklist](Multiplayer.md) using the same commit and content hash.

| Host ↓ / guest → | Windows x64 | Mac arm64 | Mac Intel | Linux x64 |
|---|---|---|---|---|
| Windows x64 | TCP CI passed | Pending | Pending | Pending |
| Mac arm64 | Manual playtest¹ | TCP passed | Pending | Pending |
| Mac Intel | Pending | Pending | Pending | Pending |
| Linux x64 | Pending | Pending | Pending | TCP CI passed |

¹ On 2026-12-16 the player reported a match with a Mac host and a Windows guest without noticeable problems. No resync counters were reported. The reverse direction remains untested.

## Performance

Run `dotnet run -c Release --project tools/Benchmark -- --profile`. These M4 results use .NET 10.0.11 arm64, 200 warm-up ticks, 1,200 measured ticks, 40 ships and 20 routes. The simulation budget is 50 ms at 1×. Tick samples exclude serialization. Snapshot and save body times average ten gzip encodes without disk I/O. Allocations count managed bytes on the benchmark thread.

| Buildings | Tick mean / p95 / max (ms) | B/tick | Body KiB | Encode ms | B/encode | Est. KiB/s per peer |
|---:|---:|---:|---:|---:|---:|---:|
| 516 | 0.286 / 0.356 / 5.26 | 32,884 | 34.7 | 2.59 | 303,488 | 139 |
| 2,060 | 0.231 / 0.554 / 7.18 | 79,972 | 118.0 | 9.94 | 964,463 | 472 |
| 8,234 | 0.305 / 0.572 / 4.61 | 276,476 | 454.2 | 32.03 | 3,808,312 | 1,817 |

The estimate assumes four bodies per second at 1×. Extra command snapshots and framing add traffic. The short two-player TCP smoke measured 10,894 bytes sent and 183 received at the host, with a 2,177-byte snapshot. The guest exits once the response arrives. This short functional test does not measure sustained load.

At 8,234 buildings production averaged 0.154 ms, logistics 0.048 ms and ships 0.006 ms per tick. Population peaked at 2.98 ms. The static grid had no meaningful rebuild cost during sampling. Large construction bursts, sustained ship rerouting and high-speed network sessions need separate profiling.

Run `"$GODOT" --path client -- --scenario 6 --profile-client --no-steam`. One windowed Metal sample after five seconds showed 516 buildings, 924 nodes, 123 draw calls and 60 FPS at 1600×900. There were zero visible carts at sampling. This does not establish a sustained frame rate across hardware.

Run `dotnet run -c Release --project tools/Benchmark -- --pacing --seed 1 --minutes 60`. In continuous play the scripted player reached the first upgrade at minute 13 and 350 Settlers at minute 52. Medium reached these at 14 and 55 and delivered alcohol from its colony at 59. Values are provisional. A human playtest remains open.

## Next milestone

Verify full save and resume with two Steam accounts on different operating systems. Measure full-snapshot cost during a sustained skirmish before considering deltas. Check controls at different DPI settings, long route recovery, cart visibility and pacing with human players. Placeholder art, a single competitive AI level, overlapping ships and the lack of live reconnect remain limitations.
