# Anno 1602 building research

Status: active
Created: 2026-12-16 · Updated: 2026-12-16
Next step: Compare demo data with historical sources.

## Goal
Research building footprints, costs, placement and goods in Anno 1602, especially fisheries, and compare the demo.

## Acceptance criteria
- [ ] German reference with sources, uncertainties and demo comparison
- [ ] Verify documentation and run repository checks

## Constraints
Research only. No changes to rules or design decisions.

## Context pointers
- src/IslandEconomyRTS.Simulation/Content – demo data

## Work packages
### WP-0 Demo inventory [x]
Explore, read only. Locate building data, costs, footprints, inputs/outputs, placement and fishery behavior. Check against simulation code. Return compact data or extraction pointers.
Result: Content/Data/buildings.json lines 3–144 has 13 entries. World/PlacementCheck.cs and Systems/EconomyProduction.cs distinguish coastal placement from productivity. Confirmed 2×2 fishery in demo.
### WP-1 Historical reference [ ]
Inline. Write docs/research/Anno1602.md from web research. Check source coverage and units against demo data.

## Decisions
- Record reference values separately from game requirements.

## Open questions
- Which dimensions and production rates can be verified?
