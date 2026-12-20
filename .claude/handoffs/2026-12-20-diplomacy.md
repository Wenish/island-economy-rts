# Handoff: Diplomacy System (DD-068)

- **Status:** `[done]`
- **Date:** 2026-12-20
- **Goal:** Implement full Anno-1602-style Diplomacy (Peace, Trade Agreement, Alliance, War, transparent opinion breakdown, counteroffers & ultimatums, war reparations peace offers, goods favors, triangle diplomacy & alliance call-to-arms, AI diplomacy, and lobby Peaceful Mode) across Simulation, Protocol/Save, and Godot Client.

## Work Packages
1. `[in-progress]` Simulation Core: `DiplomacyState`, `MatchConfig.PeacefulMode`, `DiplomacyRules`, `DiplomacySystem`, `DiplomacyCommands`.
2. `[pending]` Integration: `NavalCombatSystem`, `TradeOfferRules`, `TradeRouteSystem`, `MarketCartRules`, `FoundSettlementCommand`, `EconomyFinance` (reparations).
3. `[pending]` AI Diplomacy: `MediumAi.Diplomacy.cs` (proposal evaluation, counteroffers, ultimatums, reparations peace, goods favors, war/peace).
4. `[pending]` Protocol & Save: bump `ProtocolVersion` (16 -> 17) and `SaveGameSerializer.CurrentFormatVersion` (12 -> 13).
5. `[pending]` Client UI: `MatchSetupScreen` PeacefulMode toggle, `DiplomacyWindow` HUD panel, `EventLogWindow`, `ForeignTradeWindow`.
6. `[pending]` Tests, Docs & Verify: unit/integration tests, update pre-diplomacy tests, record DD-068, update `Anno1602-FeatureMatrix.md`, run `dotnet test` + client build + Godot smoke test.
