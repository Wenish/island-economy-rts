# Militär-Restpunkte: Minimap, Schiffsangriff, Triumphbogen

Status: active
Created: 2026-12-21 · Updated: 2026-12-21
Next step: WP-1 (Schiffsangriff) ausführen.

## Goal

Drei offene Punkte aus dem Handoff `2026-12-21-land-military.md` schließen:
- Rechtsklick auf die Minimap befehligt auch Einheiten.
- Rechtsklick-Angriff von Einheiten auf feindliche Schiffe.
- Triumphbogen.

Plan (Nutzer bestätigt): `C:/Users/Jonas/.cursor/plans/milit_r_restpunkte_07af91ca.plan.md`. Regeln: DD-077 in `docs/DesignDecisions.md`.

## Acceptance criteria

- [ ] `attackShipUnits`: Musketiere und Kanoniere greifen per Rechtsklick ein feindliches Schiff an, laufen zum Ufer in Reichweite und folgen dem Schiff; Tests für Erfolg, Ablehnung und Save-Fortsetzung.
- [ ] Minimap- und große-Karte-Rechtsklick befehligen Einheiten, Schiffe und das Ausladen wie ein Bodenklick in der Welt.
- [ ] Triumphbogen: Anspruch pro besiegtem Gegner (bei eigener Eroberung), Baulimit, +100 Punkte, Meldung, Baumenü-Tooltip, Modell; Tests.
- [ ] Save 16, Protokoll 20; alle Tests grün, Client baut, Smoke und Szenario „military“ (erweitert) grün; Doku und Feature-Matrix aktuell.

## Constraints

- Wie im Handoff `2026-12-21-land-military.md` (Abschnitte Constraints und Windows-Godot-Befehle). Subagents committen nicht.
- `client/icon.svg.import` nicht committen, sondern zurücksetzen.

## Context pointers

- `client/scripts/Game/SelectionTool.cs`: `RightClick` Z. 130, `RightClickShips` Z. 188, `ResolveUnitTarget` Z. 254.
- `client/scripts/UI/Minimap.cs` Z. 40 und 564 (`OrderShips`); `client/scripts/UI/Hud.cs` Z. 268.
- `src/IslandEconomyRTS.Simulation/Systems/Land/LandCombatSystem.cs` (Chase, `AttackTargetShipId` Z. 219, 274, 326); `Commands/UnitCommands.cs`.
- `src/IslandEconomyRTS.Simulation/Systems/Land/ConquestSystem.cs` Z. 205 (`ConqueredSettlements++`), Z. 218 (Niederlage); `Systems/ScoreRules.cs` Z. 56; `Systems/MonumentRules.cs` (`CountForPlayer`, `MaxPerPlayer`-Muster); `docs/research/Anno1602.md` Z. 153.
- `tests/IslandEconomyRTS.Tests/Construction/PlacementTests.cs` Z. 192 nutzt `triumphal_arch` als unbekannte ID.

## Work packages

### WP-1 Schiffsangriff per Rechtsklick [ ]
Agent: task-worker
Files: `UnitCommands.cs`, `LandCombatSystem.cs` (Ufer-Chase), `SelectionTool.cs` (`UnitOrder.AttackShip`, Cursor, Marker), `UiActions.cs`, `SaveGameSerializer.cs` (16), `Messages.cs` (20), Tests in `Military/LandCombatTests.cs`.
Check: Tests grün, Client baut.
Result:

### WP-2 Triumphbogen [ ]
Depends on: WP-1
Agent: task-worker
Files: `buildings.json`, `PlayerState.cs` (`TriumphalArchCredits`, `ConqueredFrom`), `ConquestSystem.cs`, `ConstructionRules`/`MonumentRules`, `ScoreRules.cs`, `SimEvent.cs`, Validator, Baumenü-Tooltip und Modell im Client, Hud-Toast; Tests.
Check: Tests grün, Client baut.
Result:

### WP-3 Minimap, Szenario, Doku [ ]
Depends on: WP-2
Agent: task-worker
Files: `Minimap.cs`, `Hud.cs`, große Karte, `SelectionTool.OrderAtWorld`, `MilitaryScenarioTest.cs` (Minimap-Befehl und Schiffsangriff), `docs/design/MilitarySystem.md`, Feature-Matrix §16, `docs/GettingStarted.md`, GDD §11.12/§17.5/§18.3 und §35.
Check: vollständiges verify mit Smoke und Szenario „military“.
Result:

## Decisions

- 2026-12-21: DD-077 legt die Regeln fest (Werte im Sinne von Anno 1602 delegiert).
