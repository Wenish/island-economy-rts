# Remaining Anno 1602 production chains

Status: done
Created: 2026-12-18 · Updated: 2026-12-18
Next step: none (done). Follow-ups in Open questions.

## Goal

User: "Implement the whole economy chain like Anno 1602 that is still missing per the feature matrix; it
should simply work the same as in Anno 1602." Missing per `docs/research/Anno1602-FeatureMatrix.md` §2/§5:
hunter + wildlife, cotton, tailor/clothes, vineyard, cocoa, gold mine → goldsmith (jewelry), swords,
muskets, cannons. Population tiers 4–5 and military (the consumers of cocoa, clothes, jewelry, weapons)
are out of scope; those goods are produced, stored and tradeable with the free trader for now.

## Acceptance criteria

- [ ] Goods: cocoa, clothes, gold, jewelry, swords, muskets, cannons (+ prices in traders.json). Cotton has no own good: the cotton plantation produces **wool** like Anno 1602 ("Baumwollfelder → Wolle"), so the existing weaver works for both.
- [ ] Crops/fields: cotton, grapes, cocoa (fertilities already exist; climate mode already assigns them).
- [ ] Buildings with Anno costs (coins/wood/bricks/tools from docs/research/Anno1602.md:65-95):
  hunting_lodge 1×1 50/2/0/2 (wildlife in forest → food), vineyard 2×2 300/3/8/2 (grape fields → alcohol, no distillery),
  cotton_plantation 2×2 200/3/6/2 (cotton fields → wool), tailor 2×2 150/6/2/3 (cloth → clothes),
  cocoa_plantation 2×2 300/3/8/2 (cocoa fields → cocoa), gold_mine (in surveyed gold rock, like iron mine) 1000/20/5/10 → gold,
  goldsmith 2×2 1500/2/10/7 (1 gold → 2 jewelry), swordsmith 2×2 450/4/10/5 (iron → swords),
  gunsmith 2×2 600/4/10/9 (iron + wood → muskets), cannon_foundry 3×3 750/5/15/6 (iron + wood → cannons).
- [ ] Hunter: needs wildlife = natural forest tiles in radius (like fisherman with fish tiles); produces food slowly; available from game start like Anno.
- [ ] Gold: rare gold deposits in mountains (generator, Four Isles map, proc_perf), shown in survey/minimap/nature renderer; mining rules generalised from iron to a deposit kind.
- [ ] Client: meshes for all new buildings, field looks for cotton/grapes/cocoa, cart colours, gold markers, texts.
- [ ] Chains scenario covers the new chains; Godot smoke + chains scenario test pass.
- [ ] Tests: content validation, each chain produces, hunter rejection without forest, gold mine rejection without gold, map determinism/golden hashes updated deliberately, save continuation. `dotnet test` green, client builds.
- [ ] Feature matrix rows + DD + GDD updated.

## Constraints

- CLAUDE.md: pure C# sim; data-driven content in Simulation/Content/Data; content hash changes; review save/protocol versions; stable iteration, seeded RNG only (new generator RNG stage for gold, don't disturb existing rolls more than necessary).
- GDD §8.3–8.16 (docs/GameDesignDocument.md lines 799-900). DD-006/DD-007 (mountains, iron), DD-011 (fields), DD-039..043.
- Unlocks: Anno unlocks where the tier exists (hunter from start; vineyard/cotton like sugarcane = settlers 40; swordsmith citizens). Merchant-tier buildings (cocoa, tailor, goldsmith, gunsmith, cannon foundry, gold mine) unlock by citizens count as **provisional** placeholder until tier 4 exists — note in commit body + feature matrix.
- Worker counts/upkeep/cycle times in the style of existing entries (Anno values unknown).

## Context pointers

Sim = src/IslandEconomyRTS.Simulation, Cl = client/scripts, T = tests/IslandEconomyRTS.Tests.

- Content templates in `Sim/Content/Data/buildings.json`: fishermans_hut (`naturalResource` fish radius 6 minTiles 9), sugarcane_plantation (`harvest` field crop), distillery/weaver (inputs + fetchRadius), iron_smelter (2 inputs), iron_mine (`mining.requiresIron`). natural_resources.json: forest/fish/pasture/rock. crops.json, fertilities.json, resources.json, traders.json, tiers.json.
- Natural resource counting: `Sim/World/GridIndex.cs` CountUsableResource; AI planner `Sim/Ai/SettlementPlanner.cs:163-232`.
- Iron: `Sim/World/TileMap.cs` (HasIron, IronDeposits), `Sim/World/MapDefinition.cs:45`, `Sim/World/IslandPainter.cs:299,371,456,478` (markers), `Sim/World/ProceduralIsles.cs:1509-1514,1579,2004,2018,2101`, `Sim/World/RiverCarver.cs:169,183,855`, `Sim/World/ProceduralMaps.cs:84` (proc_perf), `Sim/Systems/MiningRules.cs:50`, `Sim/Content/ContentValidator.cs:369,383`, `Sim/Scenarios/ScenarioCatalog.cs:258`, Four Isles `Sim/Content/Maps/archipelago_01.json`.
- Client iron: `Cl/Core/GameText.cs:26-31` (survey), `Cl/UI/Minimap.cs:232`, `Cl/UI/Panels/BuildingPanel.cs:151`, `Cl/World/NatureRenderer.cs:236`, `Cl/Game/SmokeTest.cs:403`.
- Client by id (from citizens handoff): `Cl/World/BuildingMeshFactory.cs` (scale switch, cases, `Plantation(m,color)`), `Cl/World/FieldRenderer.cs`, `Cl/World/CartRenderer.cs`, `Cl/Game/ScenarioTest.cs`.
- Previous similar package: `.claude/handoffs/2026-12-18-citizens.md` (test files: T/Content/ContentTests.cs exact counts, T/Content/VegetationTests crop list, T/World/ProceduralIslesTests.cs golden hashes, T/Scenarios/ChainsScenarioTests.cs).

## Work packages

### WP-1 Content: plantations, processors, hunter [x]
Agent: task-worker
Files: Sim/Content/Data/{resources,crops,natural_resources,buildings,traders}.json, Sim/Content/ContentValidator.cs (only if needed), GridIndex/production only if wildlife needs code, T/Content/*, new T/Economy/AnnoChainsTests.cs.
Do: goods cocoa, clothes, swords, muskets, cannons (gold/jewelry come in WP-2); crops cotton (→ wool), grapes (→ alcohol), cocoa; buildings hunting_lodge, vineyard, cotton_plantation, tailor, cocoa_plantation, swordsmith, gunsmith, cannon_foundry per Acceptance criteria. Vineyard is a harvest plantation whose output is alcohol directly. Cotton plantation output wool. Hunter: add natural resource `wildlife` on natural forest (if counting can distinguish natural forest from planted trees, prefer natural forest; else forest terrain), e.g. radius 5, minTiles ~12, slow cycle (Anno hunter is weak); requiresRoad true. Trader prices: finished luxury goods expensive (jewelry/cannons highest).
Check: dotnet test green; tests: each new building produces its output in a minimal sim (fields planted / inputs supplied), hunter rejected without forest (MissingNaturalResource), save continuation.
Result: [x] done
- Data: resources +cocoa, clothes (consumer), swords, muskets, cannons (category `intermediate`, no military category exists); crops cotton→wool, grapes→alcohol, cocoa→cocoa (600 s, 5c); natural resource `wildlife` = forest terrain (GridIndex already excludes vegetation tiles, so planted/felled trees don't count, no code change); traders: cocoa 50, clothes 80, swords 90, muskets 120, cannons 180 (highest so far; jewelry in WP-2 should top it).
- Buildings (Anno costs): hunting_lodge 1×1 (wildlife r5 min12, 1 food/60 s, no unlock), vineyard (grapes→1 alcohol/60 s), cotton_plantation (cotton→wool/45 s), cocoa_plantation, tailor (1 cloth→1 clothes/45 s), swordsmith (1 iron→1 sword/45 s), gunsmith (iron+wood→musket/60 s), cannon_foundry 3×3 (2 iron+wood→cannon/80 s).
- Unlocks: hunter none; vineyard/cotton settlers 40; swordsmith citizens 50; tailor, cocoa, gunsmith, cannon_foundry citizens 150 (provisional merchant placeholder).
- Tests: new T/Economy/AnnoChainsTests.cs (14: content, hunter produces/rejected without forest/planted trees no wildlife, 3 plantations produce on in-memory tropical west_isle, fertility + unlock rejections, 4 processors, save continuation); ContentTests resource/goods(21)/building lists, VegetationTests crop list.
- Verify: `dotnet test IslandEconomyRTS.slnx` 784/784 passed; client build 0 errors. No save/protocol bump (new content ids only; content hash changes).
- Left: client visuals/texts (WP-3) for new visualIds, fields and cart colours; AI ignores the new buildings.

### WP-2 Gold deposits, gold mine, goldsmith [x]
Depends on: WP-1 (same json files)
Agent: task-worker
Files: Sim/World/{TileMap,MapDefinition,IslandPainter,ProceduralIsles,ProceduralMaps,RiverCarver}.cs, Sim/Systems/MiningRules.cs, Sim/Content/{Definitions,ContentValidator}.cs, Sim/Content/Maps/archipelago_01.json, buildings/resources/traders json, tests (ProceduralIslesTests golden hashes, MapTests, mining tests).
Do: generalise mining from `requiresIron` to a deposit kind (`"deposit": "iron"|"gold"`; keep loading `requiresIron` or migrate json). Gold deposits: rare, on mountains (separate marker set like iron; a mountain can have iron, gold or neither), Anno: gold rare. Generated maps: new RNG stage after existing ones; fair layouts: every player gets equal gold access (on start-ring/near islands, not necessarily the start island); proc_perf: one gold deposit; Four Isles: one gold deposit on one island. Gold mine building like iron_mine; goldsmith 1 gold → 2 jewelry. Survey/exploration reveals gold like iron.
Check: dotnet test green; tests: gold mine on gold ok / on iron or plain rock rejected / unexplored rejected; determinism; fair gold access; golden hashes updated deliberately.
Result: [x] done
- Sim: `DepositKind {None, Iron, Gold}` (World/MapDefinition.cs); `MiningRequirement.RequiresIron` replaced by `Deposit` (json `"deposit": "iron"|"gold"`); `IslandDefinition.GoldDeposits`; TileMap stores a deposit per tile (`DepositAt`, `HasGold`, `GoldDeposits(id)`, `Deposits(id, kind)`; HasIron/IronDeposits unchanged; gold+iron on one mountain throws). MiningRules.FindTarget matches the mine's kind; placement hint "must be on gold-bearing rock". `Mining is { RequiresIron: true }` → `Mining is not null` in MediumAi, SettlementPlanner, EconomyLogistics, EconomyRoadPaths, GridIndex, PlacementCheck (mechanical, needed so gold mines get mouth roads/pickup).
- Content: gold (raw) + jewelry (consumer); traders gold 70, jewelry 220 (highest); gold_mine 1×1 1000/20/5/10 gold/60 s, goldsmith 2×2 1500/2/10/7 1 gold→2 jewelry/60 s; both citizens 150 (provisional).
- Maps: Four Isles gold on sugar_isle plain NE mountain (126,37); proc_perf: single gold on isle_0_0 second ridge. Generator: new StageGold (10) after climate, converts existing plain mountains only (terrain/iron/fertility unchanged: old golden hashes matched with gold excluded); fair 2–4 one rotation group, rings all copies of one cluster sketch (non-start first, rng among 3 nearest), random one per player in its Voronoi cell. No g5→g6 bump (content hash already rejects old saves) — noted in the golden-hash doc comment.
- Tests: new T/Economy/GoldTests.cs (6), MapTests +2, ProceduralIslesTests gold fairness theory (9 layouts) + perf gold, Hash includes gold, 14 golden hashes updated; ContentTests lists, AnnoChains jewelry top price, ShipyardRouteTests unknown good "gold"→"diamonds".
- Verify: `dotnet test IslandEconomyRTS.slnx` 802/802 passed; client build 0 errors (BuildingPanel: `def.Mining is not null`).
- For WP-3: use `map.HasGold(tile)`/`DepositAt`, `map.GoldDeposits(islandId)` (minimap, NatureRenderer markers, GameText survey "gold"), visualId `building_gold_mine`/`building_goldsmith`, cart colours gold/jewelry; SmokeTest iron check untouched.

### WP-3 Client presentation [x]
Depends on: WP-1, WP-2
Agent: task-worker
Files: Cl/World/{BuildingMeshFactory,FieldRenderer,CartRenderer,NatureRenderer}.cs, Cl/Core/GameText.cs, Cl/UI/Minimap.cs, Cl/UI/Panels/BuildingPanel.cs, Cl/Game/SmokeTest.cs if needed.
Do: meshes for all new buildings (cannon foundry 3×3), field looks cotton/grapes/cocoa, cart colours for new goods, gold markers on mountains + minimap + survey text ("stone, iron ore and gold" etc.), mining panel hint for gold.
Check: client build; Godot headless build + smoke test (Windows binary in tools/godot/Godot_v4.8-stable_mono_win64/, use _console.exe).
Result: [x] done
- BuildingMeshFactory: HuntingLodge (1×1 log hut, hide frame, logs), Vineyard (trellis rows + grapes, barrels), CottonPlantation (bushes with white bolls), CocoaPlantation (trees with orange pods, bean rack; all 3 scaled like other plantations via shared FieldBase), Tailor (clothes line, bolts, accent awning), Smithy(guns) for swordsmith (blade rack) / gunsmith (musket rack, powder kegs), CannonFoundry 3×3 (hall, furnace stack, casting pit, cannons on carriages, flag), Goldsmith (gold-trimmed blue roof, display window), gold_mine = Portal with gold lamp + gold veins/ore cart. Public `BuildingMeshFactory.Gold` colour.
- FieldRenderer: grapes (purple) and cocoa (orange, tall) crop looks (cotton existed). CartRenderer: colours for cocoa, clothes, gold, jewelry, swords, muskets, cannons.
- NatureRenderer: gold veins (yellow crystals) as separate multimeshes per island via `DepositAt`, same exploration visibility as iron. Minimap: gold markers (gold dot, dark rim). GameText.Survey: "stone and gold" per mountain + "Gold deposits: n". BuildingPanel: "Mining a gold/iron vein" line.
- Verify: client build 0 errors; Godot headless build-solutions OK; smoke test PASSED; chains scenario test PASSED. Reverted editor-touched MainMenu.cs and icon.svg.import.
- Left: meshes not checked visually (no windowed screenshot run); SmokeTest unchanged (gold not exercised in client tests; WP-4 scenario can cover it).

### WP-4 Chains scenario, docs [x]
Depends on: WP-3
Agent: task-worker (+ orchestrator for matrix/DD)
Do: extend chains dev scenario with all new chains (vineyard + cotton + cocoa colonies as fertility allows, hunter, tailor, weapons, gold mine + goldsmith); ChainsScenarioTests + client ScenarioTest lists; GettingStarted unlock rows.
Check: full verify incl. chains scenario test.
Result (feature matrix left to the orchestrator):
- Four Isles (archipelago_01.json): + grapes on sugar_isle (north), + cotton, cocoa on timber_isle (south), climate-consistent; MapTests.Map_HasRequiredIslands updated. Content hash changes.
- ScenarioCatalog.Chains, both players: 6 citizen houses per home (150 citizens for provisional unlocks); home + hunting_lodge, tailor near weaver, swordsmith/gunsmith/cannon_foundry near the iron mine mouth, 30 iron seeded; sugar colony + vineyard + grape fields; spice colony + marketplace, cotton_plantation + weaver + cotton fields, cocoa_plantation + fields; new `GoldChain` (marketplace near gold deposit, gold_mine, goldsmith at mine mouth) runs after both colonies exist (p2 first, then p1); both players get a mine on the single Cane Key gold mountain. Description updated.
- Tests: ChainsScenarioTests HomeBuildings/EndGoods (+10 DD-044 outputs), colony building checks, grapes/cotton/cocoa fields per player, ≥150 citizens per player. ScenarioTest.cs EndGoods + RequiredBuildings.
- docs/GettingStarted.md: hunter (start), vineyard/cotton (40 settlers), swordsmith (50 citizens), 150 citizens provisional row, climate sentence, scenario 9 row.
- Verify: dotnet test 802/802; client build 0 errors; Godot headless build-solutions OK, smoke test PASSED, chains scenario test PASSED (40 producer kinds, AI 0 rejected). Reverted editor-touched MainMenu.cs and icon.svg.import.
- Left: iron for weapons comes mostly from the seeded stock (one smelter); AI does not use the new chains.

## Decisions

- 2026-12-18: Missing chains follow Anno 1602 1:1 where known (cotton → wool, vineyard → alcohol directly, goldsmith 1 gold → 2 jewelry, Anno costs) — user: "soll einfach mal gleich funktionieren wie bei Anno 1602". Recorded as DD-044.
- 2026-12-18: No generator prefix bump (g5 stays) for gold markers — content hash already rejects old saves; host and guests run the same build.

## Open questions

- Consumers for cocoa, clothes, jewelry (tiers 4–5) and weapons (military) don't exist yet; goods are only tradeable.
- AI doesn't use the new chains.
- New meshes, fields and gold veins not yet checked in a windowed run.
- Four Isles has a single gold mountain (Cane Key) shared by both players.
