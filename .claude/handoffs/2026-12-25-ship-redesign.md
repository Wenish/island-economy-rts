# Ship redesign: seven individually designed ships

Status: done
Created: 2026-12-25 · Updated: 2026-12-25
Next step: none, finished 2026-12-25

## Goal

All seven ships get their own model after the user's concept art, in the painted miniature style (DD-088), recognisable by outline at
zoom 26. Cargo, guns and troops show on deck. Rules, saves and protocol stay as they are.

## Acceptance criteria

- [x] Seven own silhouettes, checked as monochrome pictures (pairs: small trader/pirate settler, small warship/pirate, large trader/large warship, transport/small trader)
- [x] Deck shows cargo (empty, partly, full), mounted guns, soldiers for all players
- [x] Shots leave the guns on the target's side with smoke, sunk ships heel and go down in about 3 s
- [x] F8 section "Ships" with preview ships outside of the match state
- [x] Lab scenes `--art-lab=ships...`, new smoke checks, `docs/art-direction/ships.md`
- [x] `dotnet test IslandEconomyRTS.slnx`, client build, smoke, chains, pirates, military and network smoke green
- [x] `lategame --bench` at most 10 % slower per section, fleets of 10/25/50/100 compared with the old models

## Constraints

- No change in `src/`. Colours only from `ArtStyle`. Judge everything in pictures (`tools/build/art-shots.sh`)
- Do not commit `client/icon.svg.import` (was changed before this task). Packages one after another

## Design targets

Relative to the small trader (start: 1.9 tiles long, tune at the harbour). Length / width / height:
large trader 1.55/1.35/1.45, small warship 1.30/0.90/1.15, large warship 1.85/1.45/1.75, transport 1.25/1.10/1.10, pirate 1.40/0.85/1.15,
pirate settler 1.20/1.15/1.15.

| Ship | Model | Look |
|---|---|---|
| `ship_small_trading` | coaster | round, one big square sail, short bowsprit, low stern, coloured strake, thin sail band |
| `ship_large_trading` | fluyt | deep and full, two square masts and a small triangular one, hatches, cargo, cabin |
| `ship_small_warship` | armed pinnace | long, narrow, low, long bowsprit, square main mast, small lateen, red gun strake, diagonal band |
| `ship_large_warship` | galleon | three square masts in tiers, spritsail, high sterncastle with rows of windows, lion, crow's nests |
| `ship_troop_transport` | caravel | two lateen sails, open middle deck, banner, no guns, no ramp, no shields |
| `ship_pirate` | corsair | very long and low, one huge dark lateen sail with skull, red foresail, red pennant |
| `ship_pirate_settler` | captured merchant | broad, patched dark square sail with skull, small lateen, repairs, supplies |

## Context pointers

- `client/scripts/World/Art/ShipModels.cs` – old models · `client/scripts/World/ShipRenderer.cs` – nodes, bobbing, owner, lantern, picking
- `client/scripts/World/MeshKit.cs`, `MeshKit.Lod.cs` – primitives and level of detail · `client/assets/shaders/painted_body.gdshaderinc`
- `client/scripts/World/ProjectileRenderer.cs`, `WakeRenderer.cs`, `SelectionRenderer.cs`, `client/scripts/UI/HealthBars.cs` – use size of ships
- `client/scripts/Game/ArtLab.cs`, `client/scripts/UI/DebugPanel.cs`, `client/scripts/UI/AtmospherePanel.cs` – lab scenes, F8 panel pattern
- Ships must use a material with `placed = 0`, `Materials.Painted` flickers on moving bodies

## Work packages

### WP-1 Lab scenes for ships and baseline with the old models [x]
Agent: inline
Result: `client/scripts/Game/ArtLab.Ships.cs`, `Benchmark` measures only fleets with `--art-lab=ships:fleet<n>`.
Style analysis: ortho camera at 52 degrees shortens heights to 62 %, so sails are large and ropes at least 0.018 thick. Houses read by big
plain shapes, warm wood and one saturated accent. Old ships shared one outline, only the number of masts differed.
Baseline (RTX 4070 Ti, 1600x900, high, zoom 13/26/45): 10 ships 998/1010/1017 FPS, 25 ships 912/962/941, 50 ships 823/845/923, 100 ships
806/797/791, at most 180 draws and 0.28 M triangles. `lategame --bench`: battle 222, town 292, town_wide 208, forest 282, mountain 263,
coast 315, harbour 296, zoom 220, far 207, widest 132 FPS.
### WP-2 Kit and prototypes: small trader, large warship, pirate [x]
Agent: inline
Result: `client/scripts/World/Art/Ships/` (`ShipHull`, `ShipKit*`, `ShipModels*`), `MeshKit.Sheet.cs`, `painted_ship.gdshader`. Four rounds.
Yards turn in the shader (`trim`) so that sails always show a face, triangular sails change sides. Vertex alpha = x of the mast.
### WP-3 Large trader, small warship, transport, pirate settler [x]
Agent: inline
Result: all seven models, first round seen at zoom 7/17/26, four headings, silhouettes, harbour. Tuning continues in WP-7.
### WP-4 `ShipFigure`: decks, colours, motion, picking, docking [x]
Agent: inline
Result: `ShipFigure`, `ShipLoad`, `ShipRenderer` (berths, picking along hull and sails), sizes read from `ShipModels.Model`.
### WP-5 Shots from the guns, smoke, sinking [x]
Agent: inline
Result: `ProjectileRenderer` (up to four balls per hit), `ShipFigure.Sink`, picture tool `BattleShots`.
### WP-6 F8 preview section, smoke checks [x]
Agent: inline
Result: `ShipPreview`, `ShipArtPanel`, spawn list with ship types, `SmokeTest.CheckShips`.
### WP-7 Visual QA in all views, moods and scenarios [x]

Seen: sheet at zoom 7/13/26/85, outlines, four headings from both sides, loads, second owner, harbour and shipyard, golden hour, sunset, night, rain, fog, storm, and harbours in the chains, pirates and military matches.
Fixed: crow's nests looked like gold gears (now wood), the pirate settler's hull was as fresh as a merchant's (now grey driftwood).
Left as is: two ships at one berth overlap, because the rules let them share the tile (same before the redesign).
Agent: inline
### WP-8 Performance against the baseline [x]
Agent: inline
Late game, old version (commit 4062508) and new version alternating, optimised builds, RTX 4070 Ti, 1600x900, High.
Two rounds of two runs each. Round 1 (old first): CPU -3 to +7 %, p95 frame time -4 to +7 %, mountain p95 +12 %.
Round 2 (new first): CPU -3 to +4 %, p95 -5 to +4 %. So the outliers follow the run order and not the ships.
The ship script itself takes 0.01 to 0.04 ms more per frame. A single comparison with an old result file showed +16 %: do not trust one run.
Fleet in open sea, FPS at zoom 13/26/45, old to new (one run each): 10 ships 998/1010/1017 to 916/958/845, 25 ships 912/962/941 to 816/900/937,
50 ships 823/845/923 to 799/824/874, 100 ships 806/797/791 to 743/639/713. 100 ships: up to 293 draws and 0.49 M triangles (old 180 and 0.28 M), 0 hitches.
### WP-9 `ships.md`, guides, references, matrix, old code removed [x]
Agent: inline

## Decisions

- 2026-12-25 (user): merchants cream sails with strake, pennants and a thin band on the main sail; warships a wide diagonal band.
- 2026-12-25 (user): cargo, guns and troops on deck are visible to everyone.
- 2026-12-25 (user): small combat effects (guns, smoke, sinking), no damage states or wreckage.

## Open questions

- none
