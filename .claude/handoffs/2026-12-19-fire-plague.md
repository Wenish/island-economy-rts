# Fire and fire station, plague and doctor (DD-049), then AI economy catch-up

Status: active
Created: 2026-12-19 · Updated: 2026-12-19
Next step: WP-0 explore, then refine WP-1..WP-6 with concrete file pointers.

## Goal

Implement Anno-1602-style fire (random ignition, spread, burn down to ruin, fire station sends
a cart over roads) and plague (outbreak in a house, spread, resident loss, doctor protects and heals),
with a lobby switch "Katastrophen" (default on). Afterwards: AI economy catch-up (medium AI uses
bread, meat, iron chains and higher tiers, plus fire station and doctor).

## Acceptance criteria

- [ ] Content: `fire_station` (2×2, 150/5/0/3 money/wood/bricks/tools, range 15, unlock 15 settlers) and
      `doctor` (2×2, 450/4/9/4, range 16, unlock 50 citizens) in buildings.json; balance values for fire/plague in data
- [ ] Fire: seeded ignition of eligible buildings (not trading post, roads, bridges, quay, fields),
      spread to neighbours after ~30 s, burn down after ~60 s → ruin (residents and goods lost)
- [ ] Fire station with building in range and road connection dispatches a cart; arrival extinguishes
- [ ] Ruins block tiles; demolishing a ruin is free
- [ ] Plague: seeded outbreak in a residence, spreads to nearby residences, infected houses lose residents
      and satisfaction; doctor range prevents infection and heals; without doctor it ends after a longer time
- [ ] Lobby/match setting `DisastersEnabled` (default true), in save, protocol and lobby UI; dev scenarios off unless testing
- [ ] Snapshot carries burning/ruin/infected state; client shows fire, ruin, plague marker and fire cart
- [ ] Tests: ignition determinism, spread, burn-down → ruin, extinguish via cart, no-road → burns,
      plague spread/heal/protection, disabled switch, save continuation, command rejection (demolish ruin of other player)
- [ ] `dotnet test IslandEconomyRTS.slnx` green, client builds, Godot smoke test green
- [ ] Feature matrix rows Feuer, Pest, Öffentliche Gebäude, Ereignis-Schalter updated to `umgesetzt`
- [ ] Phase 2: medium AI builds bread/meat/iron chains, advances tiers, places fire station and doctor

## Constraints

- Simulation pure C#, no Godot; fixed 20 Hz tick, slow systems may run on intervals; seeded RNG only, stable iteration
- Content data-driven (Content/Data), content hash changes; review save and protocol versions
- GDD §19.1, §19.2, §19.5 (DD-049), §11.8
- Human and AI use the same commands

## Context pointers

(filled by WP-0)

## Work packages

### WP-0 Explore [ ]
Agent: Explore
Do: map building content + public-building range coverage, road transport carts/pathfinding, demolish command
and refund, residence population/satisfaction, match/lobby settings + save/protocol versions, snapshot, client
building visuals/status markers, dev scenarios, MediumAi build order.
Result:

### WP-1 Content + settings [ ]
Fire station, doctor, ruin building, disaster balance data, `DisastersEnabled` setting (sim + save + protocol + lobby).

### WP-2 Fire system [ ]
Depends on: WP-1

### WP-3 Plague system [ ]
Depends on: WP-1

### WP-4 Client presentation [ ]
Depends on: WP-2, WP-3

### WP-5 Docs, matrix, scenarios [ ]

### WP-6 AI economy catch-up [ ]
Separate phase after fire/plague is done.

## Decisions

- 2026-12-19: DD-049 recorded (Anno-near fire with cart, ruin, plague outbreak+heal, lobby switch default on).

## Open questions

- Ruin: separate building type `ruin` with footprint of the burnt building, or a flag on the building? (WP-0 decides)
