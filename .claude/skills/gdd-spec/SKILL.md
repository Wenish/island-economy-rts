---
name: gdd-spec
description: Write or update a detailed design/technical specification derived from the Game Design Document, e.g. LogisticsSystem.md, TradeRouteSystem.md, PopulationNeeds.md, MaritimeNavigation.md, listed in GDD §34. Also use to answer "what does the GDD say about X", to resolve "wird separat spezifiziert" gaps, or to track open design decisions (§33).
argument-hint: "[spec name, e.g. TradeRouteSystem]"
---

# GDD → spec documents

The GDD (`docs/GameDesignDocument.md`, German, ~3,500 lines) is the umbrella document. §34 lists the
detail specs, which belong in:

- `docs/gameplay/`: EconomySystem, ResourceDefinitions, ProductionChains, BuildingDefinitions,
  ConstructionSystem, RoadSystem, LogisticsSystem, StorageSystem, PopulationSystem, PopulationNeeds,
  PopulationProgression, FinancialSystem, TaxSystem, IslandSystem, FertilitySystem, TerritorySystem,
  ShipSystem, ShipDefinitions, TradeSystem, TradeRouteSystem, DiplomacySystem, MilitarySystem,
  UnitControlSystem, CombatSystem, EventSystem, ArtificialIntelligence
- `docs/game-modes/`: ContinuousGame, Skirmish, CooperativeMultiplayer, MatchConfiguration,
  VictoryConditions
- `docs/technical/`: Architecture, Simulation, EntityManagement, CommandSystem, Networking,
  SteamIntegration, SaveGameSystem, PlatformSupport, RoadNavigation, LandNavigation,
  MaritimeNavigation, Performance, Testing
- `docs/design/`: ArtDirection, BuildingDesign, PopulationTierDesign, CharacterDesign, ShipDesign,
  WorldDesign, IslandDesign, UserInterface, AudioDesign

## Reading the GDD cheaply

```bash
grep -n "^#" docs/GameDesignDocument.md          # table of contents with line numbers
grep -n -i "<keyword>" docs/GameDesignDocument.md # find mentions
```

Then `Read` with offset/limit for those sections only. §33 lists open design decisions,
§30 the initial release scope, §31 the roadmap phases.

## Writing a spec

1. Collect the relevant GDD sections, `docs/DesignDecisions.md`, and the current implementation
   (`grep` in `src/`). Note where the code and the GDD differ.
2. Structure: Purpose · GDD references (§ numbers) · Rules (numbered, testable) · Data
   (fields, units, defaults) · States and transitions · Edge cases · Open questions · Test cases.
3. Write rules so that each one can become an xUnit test ("When X, then Y within N ticks").
4. Language: German, like the GDD. Keep technical IDs (class, enum, command names) in English.
5. Don't decide open design questions on your own. List them under "Open questions"
   with a recommendation, and ask the user.
6. When the user decides something, record it with the `design-decision` skill (log + GDD/spec).
   Don't change the GDD based on your own assumptions.
7. Commit and push the spec (`docs(spec): add TradeRouteSystem`).
