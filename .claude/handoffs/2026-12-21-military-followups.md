# Militär-Restpunkte: Minimap, Schiffsangriff, Triumphbogen

Status: done
Created: 2026-12-21 · Updated: 2026-12-21
Next step: –

## Goal

Drei offene Punkte aus dem Handoff `2026-12-21-land-military.md` schließen:
- Rechtsklick auf die Minimap befehligt auch Einheiten.
- Rechtsklick-Angriff von Einheiten auf feindliche Schiffe.
- Triumphbogen.

Plan (Nutzer bestätigt): `C:/Users/Jonas/.cursor/plans/milit_r_restpunkte_07af91ca.plan.md`. Regeln: DD-077 in `docs/DesignDecisions.md`.

## Acceptance criteria

- [x] `attackShipUnits`: Musketiere und Kanoniere greifen per Rechtsklick ein feindliches Schiff an, laufen zum Ufer in Reichweite und folgen dem Schiff; Tests für Erfolg, Ablehnung und Save-Fortsetzung.
- [x] Minimap- und große-Karte-Rechtsklick befehligen Einheiten, Schiffe und das Ausladen wie ein Bodenklick in der Welt.
- [x] Triumphbogen: Anspruch pro besiegtem Gegner (bei eigener Eroberung), Baulimit, +100 Punkte, Meldung, Baumenü-Tooltip, Modell; Tests.
- [x] Save 16, Protokoll 20; alle Tests grün, Client baut, Smoke und Szenario „military“ (erweitert) grün; Doku und Feature-Matrix aktuell.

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

### WP-1 Schiffsangriff per Rechtsklick [x]
Agent: task-worker
Files: `UnitCommands.cs`, `LandCombatSystem.cs` (Ufer-Chase), `SelectionTool.cs` (`UnitOrder.AttackShip`, Cursor, Marker), `UiActions.cs`, `SaveGameSerializer.cs` (16), `Messages.cs` (20), Tests in `Military/LandCombatTests.cs`.
Check: Tests grün, Client baut.
Result:
- Sim: `AttackShipUnitsCommand` ("attackShipUnits"): CheckUnits, Schiff existiert (NotFound)/lebt, `DiplomacyRules.CanAttackShip` (= AreHostile für Spieler), ≥1 Einheit `CanAttackShips` (sonst InvalidTarget). Fernkämpfer: Ziel + `LandCombatSystem.ChaseShip(force)`; Nahkämpfer: Move zum Uferpunkt.
- `LandCombatRules.ShorePoint` = nächstes passierbares Feld der Einheiten-Landfläche zum Schiff (Radius `ShipShoreSearchRadius` 24). `ChaseShip`: Chase-Order merkt Schiffsposition in `ReturnX/Y` (Leash=false), Neuplanung bei >1,5 Feldern; wartende Einheit prüft alle 5 Ticks. `CheckTarget`: nur automatische Schiffsziele fallen außer Reichweite weg; versenkt/nicht feindlich → Drop.
- Save 16, Protokoll 20 (Changelog nennt auch WP-2-Felder, DD-077). Keine neuen State-Felder.
- Client: `UnitOrder.AttackShip` in `ResolveUnitTarget` (feindliches Schiff via `PickShip(water,0)` + CanAttackShip, nur wenn ein gewählter Typ Schiffe angreifen kann), roter Marker, Kreuz-Cursor, gewählte eigene Schiffe `AttackShip`; `UiActions.AttackShipWithUnits`.
- Tests (5 neu in LandCombatTests): Erfolg inkl. Nahkämpfer-Mitlauf, Ablehnungen (nur Infanterie, eigenes Schiff, NotFound, NotOwner, Frieden), Nachlaufen an der Küste, Ziel bleibt außer Reichweite/Drop nach Versenken, Save-Fortsetzung.
- Verify: `dotnet test` 1361/1361 grün; Client-Build ok. Godot-Smoke nicht gelaufen (WP-3).

### WP-2 Triumphbogen [x]
Depends on: WP-1
Agent: task-worker
Files: `buildings.json`, `PlayerState.cs` (`TriumphalArchCredits`, `ConqueredFrom`), `ConquestSystem.cs`, `ConstructionRules`/`MonumentRules`, `ScoreRules.cs`, `SimEvent.cs`, Validator, Baumenü-Tooltip und Modell im Client, Hud-Toast; Tests.
Check: Tests grün, Client baut.
Result:
- Content: `triumphal_arch` (1×3, 1000 Taler, 20 bricks, 5 tools, kein Unterhalt/Arbeiter, Kategorie infrastructure wie Monument, `visualId building_triumphal_arch`). Neue datengetriebene Felder `BuildingDefinition.RequiresTriumphCredit` und `SiegePoints` (100); Validator prüft beide.
- State: `PlayerState.ConqueredFrom` (SortedDictionary victim→count, WhenWritingNull), `TriumphalArchCredits` (WhenWritingDefault); keine Versionsänderung.
- `SettlementTransfer` zählt `ConqueredFrom`; `DefeatRules.Check` gibt nach `PlayerDefeated` jedem Eroberer des Verlierers +1 Anspruch und emittiert `TriumphalArchUnlocked` (PlayerId = Eroberer, EntityId = Besiegter, Value = Ansprüche).
- `PlacementCheck`: Besitz (inkl. Baustellen, Batch) ≥ Ansprüche → `NotUnlocked` (0 Ansprüche) bzw. `LimitReached`, Text „defeat an opponent to unlock (x/y)“. `MonumentRules.FreeTriumphCredits`. `ScoreRules`: SiegePoints fertiger Gebäude in „Siege“.
- Client: Hud-Baumenü abgedunkelt mit Tooltip „Defeat an opponent to unlock (x/y)“, Toast + Log bei `TriumphalArchUnlocked` (EventLocation null), prozedurales Modell in `BuildingMeshFactory`.
- Tests: neu `Military/TriumphalArchTests.cs` (8: Content, nur Eroberer, ohne Eroberung nichts, Limit pro Anspruch, Batch, Neubau nach Abriss, +100 Siege, Save); `ConquestTests` prüft echten Anspruch nach Eroberung; `PlacementTests` nutzt `colossus` als unbekannte ID; `ContentTests`-Liste ergänzt.
- Verify: `dotnet test` 1369/1369 grün; Client-Build ok. Godot-Smoke nicht gelaufen (WP-3). Doku/Feature-Matrix offen für WP-3.

### WP-3 Minimap, Szenario, Doku [x]
Depends on: WP-2
Agent: task-worker
Files: `Minimap.cs`, `Hud.cs`, große Karte, `SelectionTool.OrderAtWorld`, `MilitaryScenarioTest.cs` (Minimap-Befehl und Schiffsangriff), `docs/design/MilitarySystem.md`, Feature-Matrix §16, `docs/GettingStarted.md`, GDD §11.12/§17.5/§18.3 und §35.
Check: vollständiges verify mit Smoke und Szenario „military“.
Result (Code-Teil, Doku offen):
- `SelectionTool.OrderAtWorld(world, shift, alt)`: Bodenbefehl ohne Picking (Marker-Höhe per `HeightAt`). Einheiten: Attack-Move bei V, sonst Move (Shift) bzw. Patrouille (Alt), mit Schiffen in der Auswahl nur auf Land. Schiffe: auf Wasser Move/Patrouille, auf Land Ausladen (DD-072) und ohne Einheiten leere Schiffe dorthin. `RightClick` (Alt auf Land) und `RightClickShips` (Land mit beladenen Transportern, Wasser-Move/Patrouille) rufen es auf; Formations-Drag bleibt eigen.
- `Minimap`: Ereignis `OrderAtWorld(Vector3, shift, alt)` statt `OrderShips`, bei gewählten Einheiten oder Schiffen; gilt über `HandleMapInput` auch für die große Karte. Verdrahtet in `GameRoot` (Hud kennt das SelectionTool nicht), Hud-Zeile entfernt; Tooltip angepasst; `RightClickAt(world)` als Test-Hook.
- `MilitaryScenarioTest`: neue Schritte 4–8: Minimap-Rechtsklick (Marker auf Geländehöhe, Gruppe nähert sich), feindliches KI-Schiff per `dev.spawnShip` (Spieler 2) vor der Küste, Rechtsklick der Schützen darauf, Befehl angenommen (`AttackTargetShipId`) und Rumpf sinkt (`ShipAttacked`-Treffer). Alte Schritte 4–13 → 9–18.
- Verify: `dotnet test` 1369/1369 grün; Client-Build ok; Godot-Build ok; Smoke PASSED; Szenario military PASSED (Rumpf 100 → 86 nach 14 Spiel-s, Capture nach 143 Spiel-s); chains PASSED. `icon.svg.import` zurückgesetzt.
- Doku erledigt: Feature-Matrix (Triumphbogen `umgesetzt`, Landeinheiten, Minimap-Zeilen, Übersicht §16), `MilitarySystem.md` (Schiffsangriff, Abschnitt Triumphbogen, Minimap-Steuerung, Save 16/Protokoll 20), `GettingStarted.md` (Steuerung, Triumphbogen), GDD §11.12/§17.5/§18.3/§35 (Version 0.32), `technical/Multiplayer.md` (Save 16/Protokoll 20).

## Decisions

- 2026-12-21: DD-077 legt die Regeln fest (Werte im Sinne von Anno 1602 delegiert).
