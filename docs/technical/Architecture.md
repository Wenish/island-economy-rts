# Architecture and decision records

## Execution

`MatchFactory` validates the map, slots, AI, speed, treasury and victory settings. `GameSimulation` owns `GameState`. Integer player IDs follow active slot order. A separate monotonic allocator assigns entity IDs. Cross-references use IDs. State collections have stable order, string keys use ordinal comparison and the seeded PCG generator saves its state.

Players and AI issue the same registered `IGameCommand` types. The UI can preview validation. On execution the authoritative processor validates ownership, placement, available stock and current conditions again. Commands produce events for the HUD and network acknowledgments. A rejection does not spend goods.

At each 20 Hz tick the simulation processes commands, then advances the following systems in order when running.

1. Recompute dirty territory and road networks, then advance construction.
2. Produce goods and update cart assignments, reservations and movement.
3. Update population every 60 game seconds and finances every 10 seconds.
4. Charge ship upkeep, plan movement, move ships, handle docking and advance routes.
5. Process shipyard orders, restock the trader, run AI decisions and check victory.

The Godot driver uses a speed-scaled accumulator. Rendering, input and the camera run per frame. Network clients run the same pipeline for host-confirmed steps and predict local ship motion separately. Grid changes invalidate terrain overlays, building meshes and roads. Ships and carts interpolate. Procedural meshes, shared materials and MultiMesh instances reduce per-object work. F8 exposes counters and overlays in development. The map is fully visible. Production and consumption readouts estimate current rates. The HUD score ranking is derived from state by `ScoreRules` once per second; only the per-player produced-goods counter (`PlayerState.GoodsProduced`) is stored and saved.

## Decisions for 0.0.1

| Record | Choice and consequence |
|---|---|
| ADR-01 · C# | Godot 4.8 .NET and net10.0 let editor, simulation and xUnit share types. Keep the engine dependency in the client. |
| ADR-02 · Simulation | A single-threaded fixed-step simulation keeps timing independent of frame rate. Slow systems run at explicit intervals. No cross-machine bitwise floating-point guarantee. |
| ADR-03 · Synchronization | The host validates and sequences commands without waiting for every guest. Guests replay accepted inputs, verify checksums and recover individually from snapshots (DD-004). |
| ADR-04 · Grid and navigation | One tile equals one world unit. The minimum footprint corner anchors rotation in quarter turns. Roads use orthogonal flood fill and cached BFS cart paths. Ships use eight-neighbour water A* with corner restrictions and line-of-sight smoothing. Ships may overlap. |
| ADR-05 · Inventory | A settlement owns one stock per good per island, shared by its warehouses. Production buffers, carts and ships have separate stocks. Incoming and outgoing reservations prevent double allocation. Inter-island delivery requires cargo movement. |
| ADR-06 · Population | Each residence aggregates residents, satisfaction, happiness and growth. Services require coverage and road access. Unlocks count the player's tier population across islands. |
| ADR-07 · Persistence | Compressed JSON with a versioned header keeps state portable and shares its body with snapshots. Map and balance changes invalidate saves via content hash. |
| ADR-08 · Steam | Steamworks.NET standalone supplies matchmaking, invitations and networking through C# with native libraries for all targets. The standalone distribution includes a universal macOS library. This avoids a separate Godot extension. Keep its binding isolated from offline tests. Review [licences](../../src/IslandEconomyRTS.Steam/native/README.md) before distribution. |
| ADR-09 · Desktop packages | Godot exports self-contained .NET builds. Pass the target runtime through the client project reference so cross-exports select the correct Steam bindings. Use a universal macOS bundle and separate Windows and Linux x64 archives. |

## Change a rule

The simulation embeds `Content/Data/*.json` and `Content/Maps/*.json` under stable logical names. `ContentLoader` validates references and rejects unknown fields. It hashes file names and normalized content with SHA-256. Use English IDs and keep balance in these files. Regenerate the map using `dotnet run --project tools/MapGen` from the repository root. Add tests for new rules, validation failures, saved state and ownership. Review format and protocol versions before changing serialized fields. See [multiplayer and saves](Multiplayer.md).
