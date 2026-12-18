---
name: game-content
description: Add or change data-driven game content and balancing values, such as goods/resources, population tiers and needs, buildings, production recipes, fertility, island templates, ships, military units, construction and operating costs, tax rates, trade prices, and AI difficulty parameters. Use when the user asks for a new building/good/ship/unit, a production chain, or balancing changes (GDD §5, §7, §8, §11, §13, §28.8).
---

# Game content and balancing

The GDD requires content to be data-driven (§28.8), so that balancing and new content don't need
changes to the gameplay systems.

## Where content lives

- Definitions live in `src/IslandEconomyRTS.Simulation` as immutable tables keyed by an enum/ID
  (e.g. `BuildingDefinitions`, `ResourceDefinitions`, `ProductionRecipes`, `PopulationTierDefinitions`,
  `ShipDefinitions`, `UnitDefinitions`).
- Check what exists with `grep -rn "enum \|Definitions" src/IslandEconomyRTS.Simulation`. If a
  definition kind is missing, create it like the existing ones: a record with an immutable static
  table keyed by kind. Keep it Godot-free.

## Adding content

1. Check the GDD first. Resource categories are in §7.2, chains in §8.1–8.16, buildings in §11,
   tiers and needs in §5.3–5.4, fertility and natural resources in §3.3–3.4, ships in §13.2–13.3,
   land units in §17.2. Use English IDs (e.g. `Lumberjack`, `Bricks`, `TradingShip`).
2. Add the enum value **at the end** of the enum. Enum numbers go into network snapshots and save
   games, so reordering them breaks the protocol and old saves (see `netcode`).
3. Add the definition entry with all fields set. Don't rely on silent defaults.
4. A production chain needs these parts: input goods, output goods, production time, operating
   cost, unlock tier/population requirement, and island requirements (fertility for plantations,
   natural resource for mines, coast for fishers) where they apply.
5. Test: one test per new chain that runs the sim until one output unit lands in the island
   inventory. Add a "missing input → building idles" test and a "wrong fertility → placement
   rejected" test where it applies.
6. Update the matching row(s) in `docs/research/Anno1602-FeatureMatrix.md` (new good, building,
   chain, ship, tier or need). Mark content that deliberately differs from Anno 1602 as
   `bewusst anders` with the reason. Content Anno 1602 doesn't have goes into the table "Neu im Rework".

## Balancing

- Keep all balancing values in the definitions. In tests, assert behaviour, not exact numbers,
  unless the number is the point of the test.
- Give times in seconds in the data and convert to ticks in one place (`FixedDeltaSeconds`).
- Many values are still open in GDD §33 (consumption rates, costs, durations, capacities, prices,
  taxes). Don't settle them silently: use a clearly marked provisional value and note it in the
  handoff's Decisions or ask the user. Confirmed values go through `design-decision`.
- Note changed values and the reason in a `docs/design/Balancing.md` changelog if one exists.
