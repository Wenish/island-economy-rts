# Anno 1602 building research

Status: done
Created: 2026-12-16 · Updated: 2026-12-16
Next step: No remaining research tasks for the demo comparison.

## Goal
Research building footprints, costs, placement and goods in Anno 1602, especially fisheries, and compare the demo.

## Acceptance criteria
- [x] German reference with sources, uncertainties and demo comparison
- [x] Verify documentation and run repository checks

## Constraints
Research only. No changes to rules or design decisions.

## Context pointers
- src/IslandEconomyRTS.Simulation/Content – demo data

## Work packages
### WP-0 Demo inventory [x]
Explore, read only. Locate building data, costs, footprints, inputs/outputs, placement and fishery behavior. Check against simulation code. Return compact data or extraction pointers.
Result: Content/Data/buildings.json lines 3–144 has 13 entries. World/PlacementCheck.cs and Systems/EconomyProduction.cs distinguish coastal placement from productivity. Confirmed 2×2 fishery in demo.
### WP-1 Historical reference [x]
Inline. Write docs/research/Anno1602.md from web research. Check source coverage and units against demo data.

Result: German reference covers all 13 demo entries. Checked costs, dimensions and relative links. 274 tests passed and client built.

## Decisions
- Record reference values separately from game requirements.

## Open questions
- Mine footprints, church depth and edition-specific rates remain unverified.
