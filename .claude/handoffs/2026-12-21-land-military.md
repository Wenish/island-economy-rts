# Landmilitär, Truppentransport und Kontor-Eroberung

Status: done
Created: 2026-12-21 · Updated: 2026-12-21
Next step: keiner. Offene Kleinigkeiten: Rechtsklick auf die Minimap befehligt nur Schiffe; Einheiten haben keinen Rechtsklick-Angriff auf feindliche Schiffe; die KI baut nur die einfache Burg. Der flackernde Test war `SeaZonesTests` (Zeitmessung unter Parallel-Last) und läuft jetzt in der nicht-parallelen Collection `Timing`.

## Goal

Landmilitär im vollen Umfang mit den 4 Anno-Einheiten, Burg, Großer Burg und Festung, Mauern, Toren und Palisaden, Heilen und Entlassen sowie Eroberung durch Einnahme eines Kontors. Dazu kommen freie Landnavigation, eine moderne Steuerung im Stil von AoE2, ein eigenes Truppentransportschiff mit automatischem Ein- und Ausladen, Lebensbalken und der Marktwagen auf der neuen Navigation. Die KI verteidigt nur. Die Inselhöhe wird bei Picking, Markern und Ringen berücksichtigt.
Plan (Nutzer bestätigt): `C:/Users/Jonas/.cursor/plans/landmilit_r_und_eroberung_2fcd91bc.plan.md`.

## Acceptance criteria

- [ ] Einheiten bewegen sich frei auf kontinuierlichen Positionen, ohne Treppen, mit Radius, Separation und Formation, und werden blockiert durch Gebäude, Fels, Fluss ohne Brücke, Wasser, fremde Mauern und geschlossene Tore.
- [ ] Rechtsklick mit Einheiten auf das eigene Transportschiff: Das Schiff fährt selbst zur nächsten passenden Verladestelle, die Einheiten laufen hin und steigen ein. Rechtsklick auf Land mit gewähltem Transporter: Er fährt zur Anlandestelle, die Einheiten steigen aus und laufen zum Ziel.
- [ ] Kampf mit Konterkreis, Türme schießen auf Einheiten, Kontor-Einnahme mit Fortschritt, Blockierung, Rückgang und Siedlungsübergabe.
- [ ] Burgen bilden mit Waffen aus dem Lager aus; Heilen bei Arzt oder Burg; Entlassen; Mauern und Tore.
- [ ] Lebensbalken für Einheiten, Schiffe und beschädigte Gebäude; Einnahme-Leiste; Auswahlringe, Marker und Picking auf Geländehöhe.
- [ ] Marktwagen fährt frei und weich auf der neuen Navigation.
- [ ] KI baut eine Burg, bildet eine Garnison aus, verteidigt Kontore und heilt Verwundete.
- [ ] `dotnet test IslandEconomyRTS.slnx` grün, Client baut, Godot headless smoke grün, Szenario „military“ grün.
- [ ] DDs, Spezifikationen, GDD und Feature-Matrix aktuell.

## Constraints

- Die Simulation referenziert Godot nicht. Gameplay läuft nur über Befehle (`IGameCommand`, `[GameCommand("id")]`); Besitz und Krieg prüft der Host. Die KI nutzt dieselben Befehle.
- Stabile Iteration in aufsteigender ID-Reihenfolge, keine Wanduhr, kein ungeseedeter Zufall. `double` ist erlaubt (host-autoritativ, wie bei Schiffen).
- Save: `Save/SaveGameSerializer.cs` `CurrentFormatVersion` 14 → 15 (nur einmal hochzählen, im ersten WP, das serialisierten State ändert; danach nur den Changelog-Kommentar ergänzen). Protokoll: `src/IslandEconomyRTS.Networking/Protocol/Messages.cs` `ProtocolVersion` 18 → 19 (ebenfalls einmal). Neue Felder mit `[JsonIgnore(Condition = WhenWritingDefault)]`, damit alte Saves laden.
- Content-Änderungen: Validator (`Content/ContentValidator.cs`) und Tests aktualisieren; Content-Hashes ändern sich.
- **Windows-Umgebung**, PowerShell. Godot: `tools/godot/Godot_v4.8-stable_mono_win64/Godot_v4.8-stable_mono_win64_console.exe`.
  - Headless Build: `<godot> --headless --editor --path client --build-solutions --quit`
  - Smoke: `<godot> --headless --path client -- --smoke-test`
  - Szenario: `<godot> --headless --path client -- --scenario military --scenario-test`
  - Godot immer mit Timeout starten; hängt ein Prozess, `Stop-Process -Name Godot* -Force`. Keine Prozesse zurücklassen.
- Filtere Build- und Test-Ausgaben (Skill `verify`). Subagents committen nicht.
- GDD: §4.5 (Z. 434), §11.10 (Z. 1240), §17 (Z. 1707–1805), §18 (Z. 1807–1884), §28.10 (Z. 2936). Nie die ganze GDD lesen.

## Context pointers

- `src/IslandEconomyRTS.Simulation/World/WaterNavigation.cs`: Vorbild für LandNavigation (8-Nachbar-A*, `Smooth` Z. 333, `LineOfSight` Z. 356, Komponenten, Cache, `For(sim)` Z. 78).
- `src/IslandEconomyRTS.Simulation/Systems/Maritime/ShipMovementSystem.cs`: Steering, Pfadanfragen mit Budget (`ServePathRequests` Z. 39), `Step` Z. 80, `CompleteOrder` Z. 226.
- `src/IslandEconomyRTS.Simulation/Commands/ShipCommands.cs`: Muster für Gruppenbefehle (`CheckShips` Z. 65, Formation `MaritimeRules.FormationOffset` Z. 269).
- `src/IslandEconomyRTS.Simulation/Systems/Maritime/NavalCombatSystem.cs`: Zielwahl `AcquireTarget` Z. 151, `FireAtShip` Z. 131, `DestroyShip` Z. 227.
- `src/IslandEconomyRTS.Simulation/Systems/Maritime/BuildingCombatRules.cs`: Gebäude-HP, Ruine, Reparatur. `Content/Definitions.cs` `DefenseDefinition` Z. 220–235, `ShipDefinition` Z. 321–353.
- `src/IslandEconomyRTS.Simulation/Systems/DiplomacyRules.cs`: `AreHostile` Z. 89.
- `src/IslandEconomyRTS.Simulation/Systems/MarketCartRules.cs`: Marktwagen heute (`IsPassable` Z. 56, `FindPath` Z. 78, `MarketCartSystem` Z. 285); `State/MarketCartState.cs`; Tests `tests/IslandEconomyRTS.Tests/Economy/MarketCartTests.cs`.
- `src/IslandEconomyRTS.Simulation/World/GridIndex.cs`: `BuildingAt` Z. 95, `IsWalkableGround` Z. 103, `RoadSpeedPercent` Z. 112, `TerrainAt` Z. 136, `LayoutVersion`.
- `src/IslandEconomyRTS.Simulation/Systems/SystemPipeline.cs` Z. 20–51: Reihenfolge der Systeme.
- `src/IslandEconomyRTS.Simulation/State/GameState.cs`: `Ships` Z. 59, `MarketCarts` Z. 81, `AllocateEntityId` Z. 88.
- `src/IslandEconomyRTS.Simulation/Commands/CommandSerializer.cs`, `CommandProcessor.cs`: Registrierung und Prüfung.
- Client: `client/scripts/Sim/Selection.cs`, `client/scripts/Game/SelectionTool.cs` (RightClick Z. 82, BoxSelect Z. 174, ClickSelect Z. 204), `client/scripts/UI/UiActions.cs`, `client/scripts/World/ShipRenderer.cs`, `client/scripts/World/MarketCartRenderer.cs`, `client/scripts/World/SelectionRenderer.cs` (`ShowMoveMarker` Z. 73), `client/scripts/Input/CameraRig.cs` (`GroundPoint` Z. 182), `client/scripts/World/TerrainHeights.cs` (`TileTop` Z. 97), `client/scripts/Game/GameRoot.cs` Z. 80–107, `client/scripts/UI/Hud.cs`.
- Szenarien: `src/IslandEconomyRTS.Simulation/Scenarios/ScenarioCatalog.cs`.

## Festgelegte Werte und Regeln (Grundlage für alle WPs)

Die Nutzerentscheidungen stehen unter Decisions. Die Zahlen hier sind Startwerte, die ich im Sinne von Anno 1602 festgelegt habe; der Nutzer hat diese Wahl delegiert.

**Einheiten** (`Content/Data/units.json`):

| id | HP | Schaden | Cooldown s | Reichweite | Tempo Felder/s | Radius | Kosten | Unterhalt/min | Freischaltung | Plätze | Multiplikatoren |
|---|---|---|---|---|---|---|---|---|---|---|---|
| infantry | 100 | 10 | 1.0 | 1.2 | 1.6 | 0.3 | 3 swords, 40 Taler | 5 | 200 Siedler | 1 | vs Gebäude 0.5 |
| cavalry | 90 | 12 | 1.0 | 1.2 | 2.6 | 0.4 | 3 swords, 80 Taler | 8 | 200 Siedler | 2 | vs cannoneer 2.0, vs Gebäude 0.5 |
| musketeer | 70 | 14 | 2.0 | 4.0 | 1.5 | 0.3 | 4 muskets, 60 Taler | 10 | 400 Kaufleute | 1 | vs cavalry 1.75, vs Gebäude 0.5 |
| cannoneer | 60 | 30 | 4.5 | 7.0 | 1.1 | 0.4 | 2 cannons, 100 Taler | 14 | 300 Kaufleute | 2 | vs Einheiten 0.4, vs Gebäude 3.0 |

- Sichtweite für Auto-Ziel: 6 Felder (Fernkämpfer: max(6, Reichweite + 1)). Höchstens 99 Landeinheiten pro Spieler; laufende Ausbildung zählt mit.
- Formation: `block` (Standard) und `line`, Abstand 0,9 Felder; Nahkampf vorne, Fernkampf hinten. Die Gruppe läuft mit dem Tempo der langsamsten Einheit. Separation über die Summe der Radien.
- Wald bremst auf 75 % des Tempos; Wege nutzen ihr Tempo (DD-058).

**Gebäude** (`buildings.json`, Kosten wie Anno):
- Burg `castle`: 3×3, 600 Taler, 3 Holz, 10 Ziegel, 4 Werkzeug, Unterhalt 55, ab 200 Siedlern, bis 3 Einheiten pro Auftrag, 60 s pro Einheit, 600 HP, schießt nicht (wie Anno).
- Große Burg `large_castle`: 4×4, 1300 Taler, 5 Holz, 18 Ziegel, 8 Werkzeug, Unterhalt 90, ab 400 Kaufleuten, bis 5 pro Auftrag, 45 s pro Einheit, 900 HP.
- Festung `fortress`: 5×5, 2500 Taler, 8 Holz, 25 Ziegel, 12 Werkzeug, Unterhalt 130, ab 600 Aristokraten, bis 8 pro Auftrag, 30 s pro Einheit, 1400 HP.
- Mauer `wall`: 1×1, 18 Taler, 2 Ziegel, ab 200 Siedlern, 200 HP. Tor `gate`: 1×1, 15 Taler, 3 Ziegel, 250 HP. Stadttor `city_gate`: 2×2, 25 Taler, 4 Ziegel, 400 HP.
- Palisade `palisade`: 1×1, 10 Taler, 2 Holz, ab 30 Siedlern, 80 HP. Holztor `wooden_gate`: 1×1, 12 Taler, 2 Holz, 80 HP.
- Tore lassen eigene und verbündete Einheiten (und den Marktwagen) durch, sind für Feinde Mauer und können mit `setGateOpen` (Standard offen für Eigene) geschlossen werden: geschlossen heißt für alle zu.
- Der Spieler-Wachturm (DD-069) schießt künftig auch auf feindliche Landeinheiten und darf auch im Inland stehen (vorher nur küstennah), damit er Land verteidigt. Zielwahl für Türme: zuerst die Einheit, die zuletzt das eigene Gebiet angegriffen hat, sonst die nächste Bedrohung; Gleichstand → niedrigere ID.
- Turm-Spam: Ab dem 9. eigenen Wachturm kostet jeder weitere Turm +10 % Unterhalt auf alle Türme (multiplikativ addiert pro Turm über 8).

**Truppentransport**:
- Neues Schiff `troop_transport`: kleine Werft, ab 200 Siedlern, 1 Laderaum × 50 t (für Waffen- und Bauladung), 12 Truppenplätze, HP wie das kleine Handelsschiff, Tempo zwischen kleinem Handels- und kleinem Kriegsschiff, Kosten etwa wie das kleine Handelsschiff plus 2 Stoffe. `unitCapacity`: kleines Kriegsschiff 4, großes Kriegsschiff 8, Handelsschiffe 0, Piratenschiffe 0.
- Verladestelle: ein schiffbares Wasserfeld, dessen Nachbar begehbares Land in der Landkomponente der Einheiten ist. Bevorzugt: eigener Kai oder Kontor-Steg (Kosten −30 %), sonst Strand oder Küste. Bewertung = Fahrzeit des Schiffs + größte Laufzeit der Einheiten. Gesucht wird im Umkreis von 40 Feldern um den Schwerpunkt der Einheiten.
- Einsteigen: Liegt das Schiff innerhalb von 2,5 Feldern um die Verladestelle und die Einheit innerhalb von 1,5 Feldern um das Schiff, steigt sie ein (bis zu 4 Einheiten pro Sekunde). Ist das Schiff voll, bleiben die übrigen Einheiten mit Meldung `EmbarkShipFull` stehen.
- Ausladen: Ziel ist ein Landfeld. Das Schiff fährt zur Anlandestelle, die dem Ziel am nächsten liegt, und die Einheiten steigen auf das Landfeld daneben aus. Danach laufen sie in Formation zum Ziel. Ist das Ziel unerreichbar, gibt es eine Ablehnung.
- Sinkt ein Schiff mit Truppen an Bord, gehen die Truppen verloren.

**Kampf**: Schaden = Grundschaden × Multiplikator. Einheiten können feindliche Einheiten angreifen, außerdem angreifbare Gebäude (mit `Defense`: Türme, Burgen, Mauern, Tore, Piratengebäude mit `Defense`) und feindliche Schiffe in Reichweite (nur Musketiere und Kanoniere). Schiffe mit Kanonen beschießen Einheiten in Reichweite. Feindschaft über `DiplomacyRules.AreHostile`. Piratenkontore und -gebäude sind wie bisher nur zerstörbar, nicht einnehmbar.

**Heilen**: Einheiten betreten einen eigenen Arzt oder eine eigene Burg (unsichtbar, Unterhalt ruht) und heilen 4 % der maximalen HP pro Sekunde. Bei voller Gesundheit treten sie am Gebäude wieder aus. Pro Gebäude höchstens 8 Einheiten.

**Entlassen**: Die Einheit verschwindet. Steht sie im Gebiet einer eigenen Siedlung, gehen 50 % der Waffen (abgerundet) zurück ins Lager dieser Insel.

**Eroberung** (`ConquestSystem`):
- Nur zwischen Spielern im Krieg, nicht im Friedensmodus, nicht bei Piraten.
- Fortschritt 0–100 pro fremdem Kontor. Eigene Landeinheiten im Umkreis von 4 Feldern um das Kontor-Footprint füllen ihn mit (1,0 + 0,5 × (n − 1)) pro Sekunde, höchstens 4 pro Sekunde.
- Blockiert, solange feindliche (verteidigende) Landeinheiten im Umkreis von 6 Feldern stehen oder ein intakter feindlicher Wachturm, eine Burg oder Festung innerhalb von 12 Feldern um das Kontor steht. Blockiert ohne Angreifer fällt der Fortschritt um 2 pro Sekunde.
- Bei 100 % wechselt die ganze Siedlung den Besitzer: alle Gebäude mit dieser `SettlementId`, Bewohner, Insellager, Marktplätze, Marktwagen und Handelsangebote. Feindliche Einheiten auf der Insel bleiben bestehen. Ereignisse: `SettlementConquered` und `SettlementLost`.
- Niederlage: Ein Spieler ohne Siedlung, Schiff und Landeinheit ist besiegt (Victory-Logik prüfen bzw. ergänzen).
- Punktzahl: +50 pro eroberter Siedlung (`ScoreRules`, eigene Komponente „Siege“). Den Triumphbogen gibt es noch nicht; die Feature-Matrix bleibt `offen`.

**Finanzen**: Militärunterhalt (Einheiten, Burgen, Türme, Militärschiffe-Anteil bleibt bei Schiffen) bekommt eine eigene Zeile `Military` in der Finanzübersicht.

**KI (nur Verteidigung)**: Bei Krieg oder Bedrohung (feindliche Einheiten oder Truppenschiffe nahe der eigenen Inseln) und vorhandenen Waffen baut die mittlere KI eine Burg auf der Heimatinsel, bildet eine Garnison aus (Ziel: 4 + 1 je 150 Einwohner, max. 16) und kauft Schwerter beim Händler, wenn es keine eigene Produktion gibt. Sie schickt die Garnison gegen Belagerer an Kontoren und Verwundete unter 40 % zum Heilen. Sie greift selbst nicht an.

## Work packages

### WP-1 Docs: DDs, Spezifikationen, GDD [x]
Agent: task-worker
Files: `docs/DesignDecisions.md`, `docs/design/MilitarySystem.md` (neu), `docs/design/LandNavigation.md` (neu), `docs/GameDesignDocument.md` (§4.5, §11.10, §17, §18, §28.10, Version und §35), `docs/research/Anno1602-FeatureMatrix.md` (nur Status `geplant` bzw. `bewusst anders` für beschlossene Abweichungen; `umgesetzt` erst in WP-13)
Do:
- DD-071 Landmilitär-Umfang und Einheiten mit Konterkreis
- DD-072 Truppentransporter und automatisches Verladen
- DD-073 Eroberung durch Kontor-Einnahme
- DD-074 Freie Landnavigation (auch für den Marktwagen)
- DD-075 KI verteidigt nur
- DD-076 Wachturm schießt auf Einheiten und darf ins Inland, Turm-Unterhalt-Staffel

Inhalte aus „Festgelegte Werte und Regeln“. Die Specs beschreiben die Regeln vollständig auf Deutsch, technische IDs auf Englisch.
Check: Markdown-Links stimmen, keine Widersprüche zu DD-069 (Wachturm-Eintrag dort als teilweise ersetzt markieren).
Result:
- DD-071..076 oben in `docs/DesignDecisions.md`; DD-069 Status „teilweise ersetzt durch DD-076“, DD-062 „Bewegung ersetzt durch DD-074“.
- Neu: `docs/design/MilitarySystem.md` (Einheiten, Burgen/Mauern, Ausbildung, Heilen, Entlassen, Kampf, Transport, Eroberung, Finanzen, KI, Steuerung, Technik, Tests), `docs/design/LandNavigation.md` (32 nummerierte Regeln, Daten, Tests).
- GDD 0.30 → 0.31: §4.5, §11.10, §17.2/17.3/17.5/17.6, §18.3/18.5, §28.10, §33 (Capture Rules und Combat Formulas „Decided“), §35.
- Feature-Matrix: Territorium/Insel erobern und Transport per Schiff `bewusst anders` (noch ohne Code), Landeinheiten/Ausbildung/Heilen `geplant`, Notizen bei Waffen, Ausgaben, Marktwagen, Militärbauten, Punktzahl; 4 Zeilen „Neu im Rework“ `geplant`. Kein neues `umgesetzt`.
- Selbst festgelegt (delegiert): Transporter 100 HP, Tempo 3,15, Unterhalt 15, 1200 Taler/25 Holz/10 Werkzeug/7 Stoffe, 60 s, ohne Kanonen; Schiffe gegen Einheiten ×0,5; Warteschlange max. 5 Aufträge, Abbruch erstattet voll; Leerlauf-Verfolgung 8 Felder; KI-Bedrohung 20 Felder; nur Spieler mit den meisten Einheiten füllt die Einnahme; Spieler-Kontore/Wohnhäuser/Betriebe nicht angreifbar.
- Check: alle relativen Links in den 5 Dateien geprüft (Skript), keine kaputten.
- Offen: `docs/design/PirateSystem.md` („Wachturm für Spieler: küstennah“) nicht im WP-Umfang; bei WP-5/WP-13 einen Verweis auf DD-076 ergänzen.

### WP-2 LandNavigation [x]
Agent: task-worker
Files: `src/IslandEconomyRTS.Simulation/World/LandNavigation.cs` (neu), Tests `tests/IslandEconomyRTS.Tests/World/LandNavigationTests.cs` (neu)
Do:
- Abgeleiteter Cache wie `WaterNavigation` mit `For(sim)`, Neuaufbau bei `Grid.LayoutVersion`.
- Begehbarkeit pro Feld, auch für einen bestimmten Spieler (Tore), über einen Owner/Team-Parameter und eine Abfrage `IsPassable(tile, ownerId)`.
- 8-Nachbar-A* ohne Ecken-Abschneiden, Wegkosten über `RoadSpeedPercent`, Wald 1/0,75.
- String-Pulling mit Radius (`LineOfSight(a, b, radius)`).
- Komponenten pro Insel (statisch für Terrain+Gebäude ohne Tore; Tore als passierbar gezählt), `NearestPassable(p, r, owner)`, `FindPath(from, to, owner, radius)` mit Ergebnis-Liste von double-Wegpunkten.
- Erstmal ohne Unit-Code; Mauern und Tore gibt es noch nicht als Gebäude. Daher eine Erweiterungsstelle vorsehen: eine Methode, die über `BuildingDefinition` prüft, ob ein Gebäude ein Tor ist (Feld `gate`-Flag in `BuildingDefinition`, Standard false).
Check: neue Tests (Gebäude blockieren, Fels/Fluss blockiert, Brücke passierbar, diagonale gerade Linie ohne Treppen, Radius verhindert enge Lücke, deterministisch gleiche Wege, unerreichbar → null); `dotnet test` grün.
Result: [x] `World/LandNavigation.cs` neu: `For(sim)` (Neuaufbau bei `Grid.LayoutVersion`), `IsPassable(tile, owner)`, `IslandComponentOf`, `StepCostFactor(tile | x,y)` (Weg = RoadSpeedPercent/100, Wald 0,75, sonst 1), `NearestPassable(x, y, r, owner, island?, component)`, `FindPath(fromX, fromY, toX, toY, owner, radius, offRoadFactor = 1)` → geglättete Wegpunkte ohne Start, letzter = Ziel (blockiertes Ziel snappt ≤4 Felder, blockierter Start ≤2), `null` bei unerreichbar oder > 20000 Expansionen; `LineOfSight(ax, ay, bx, by, owner, radius)`, `IsGateOpenFor(BuildingState, owner)` (Eigentümer/Allianz; owner 0 → zu).
- A* 8-Nachbarn ohne Ecken-Abschneiden, Kosten = Länge / mittlerer Faktor, `offRoadFactor` für den Marktwagen (WP-3). Radius > 0,5 erzwingt Abstand zu blockierten Feldern. Glättung nur, wenn die Abkürzung nicht langsamer ist.
- Cache (512, FIFO) pro (Start, Ziel, Owner, Radius, offRoad); Suchen, die ein Tor geprüft haben, werden nicht gecacht (Diplomatie).
- `BuildingDefinition.Gate` (Standard false) ergänzt.
- Tests `tests/.../World/LandNavigationTests.cs` (9). `dotnet test`: 1271/1271 grün.
- Offen: Neuaufbau ist O(Kartenfelder) bei jeder Layout-Änderung (lazy beim nächsten Zugriff); bei Bedarf in WP-4 inkrementell machen. `GateClosed` hängt WP-5 in `IsGateOpenFor` ein.

### WP-3 Marktwagen auf LandNavigation [x]
Depends on: WP-2
Agent: task-worker
Files: `Systems/MarketCartRules.cs`, `State/MarketCartState.cs`, `Commands/MarketCartCommands.cs`, `client/scripts/World/MarketCartRenderer.cs`, Tests `MarketCartTests.cs`, `Save/SaveGameSerializer.cs` (Version 14→15 + Changelog), `Networking/Protocol/Messages.cs` (18→19)
Do: Der Wagen nutzt `LandNavigation` (Radius 0,4, eigene Insel, bevorzugt Straßen) und Steering mit kontinuierlicher Position, `Rotation` und Wendetempo statt Feld-Stepping. Alte Saves: Pfadfelder verwerfen, Position übernehmen, Idle. Im Client weiche Drehung (Slerp) und bilineare Höhe aus `TileTop` (Hilfsfunktion in `TerrainHeights`, z. B. `HeightAt(float x, float z)`, wird später von Einheiten wiederverwendet).
Check: alle MarketCart-Tests grün (anpassen, wo sie Feld-Stepping erwarten, Verhalten bleibt gleich: Straßen bevorzugt, Snap, Stop, Replan, Laden, Handeln, Save-Fortsetzung); Client baut.
Result: [x]
- `MarketCartState`: `X/Y`, `Rotation` (Grad, 0 = +X), `Waypoints` (`LandPoint`, Start + Wegpunkte), `WaypointIndex`; `Tile` = Feld unter der Position (JsonIgnore), `CheckedLayoutVersion` abgeleitet. `Tile/Target/Path/PathIndex/Progress` entfernt.
- `MarketCartRules`: `FindPath` über `LandNavigation` (Radius 0,4, offRoadFactor aus Balance), `SpeedFactor` (Weg DD-058, sonst ×0,6, Wald ×0,75), Wenden 360°/s (>90° wartet, >45° halbe Fahrt), Abbremsen in 0,5 Feldern, Stop = Bremsen über ≤0,3 Felder. System prüft bei `LayoutVersion`-Wechsel die restlichen Segmente per `LineOfSight`, plant sonst neu oder hält an. Handelsreichweite über Feld unter der Position. `SnapTarget`/`StepPercent` weg (Snap macht `LandNavigation`).
- Save 14→15 mit Changelog und `Migrate` (alte fahrende Wagen → Idle an ihrer Position), Protokoll 18→19.
- Client: `TerrainHeights.HeightAt(x, z)` (bilinear aus `TileTop`), `MarketCartRenderer` weiche Drehung (`LerpAngle`) aus `Rotation` und bilineare Höhe.
- Tests: MarketCart 16 (neu: weiches Wenden/gerade Diagonale, eingeschlossener Wagen hält an, Format-14-Migration). Außerhalb des WP: `BuildingCombatTests` prüfte `CurrentFormatVersion == 14` → `>= 14`.
- `dotnet test`: 1274/1274 grün; Client baut. Godot-Smoke nicht gelaufen (WP-9/13).

### WP-4 Einheiten-Kern [x]
Depends on: WP-2, WP-3
Agent: task-worker
Files: `Content/Data/units.json` (neu), `Content/Definitions.cs`, Content-Loader und Validator, `State/UnitState.cs` (neu), `State/GameState.cs`, `Systems/Land/UnitMovementSystem.cs` (neu), `Systems/SystemPipeline.cs`, `Commands/UnitCommands.cs` (neu), `GameSimulation.cs` (`CreateUnit`), Tests `tests/.../Military/UnitMovementTests.cs`, `UnitCommandTests.cs`; Dev-Befehl `dev.spawnUnits` für Tests und Szenarien.
Do: Daten, State, Bewegung (Steering, Separation, Formation `block`/`line`, gemeinsames Tempo, Replan, Pfadbudget pro Tick), Befehle `moveUnits`, `queueUnits`, `attackMoveUnits` (Bewegung, Zielwahl folgt in WP-6; hier Flag speichern), `stopUnits`, `holdUnits`, `patrolUnits`, `setFormation`. Ownership, max. 64 IDs pro Befehl, max. 16 Orders. Save/Protokoll: bereits in WP-3 hochgezählt, nur Changelog ergänzen.
Check: Tests für Erfolg, Ablehnung, Save-Fortsetzung, Formation, Separation (keine zwei Einheiten auf demselben Punkt nach Ankunft), Blockierung; `dotnet test` grün.
Result: [x]
- Content: `units.json` (Objekt: `maxUnitsPerPlayer` 99, `formationSpacing` 0.9, `turnRateDegreesPerSecond` 540, `units[]` mit allen 4 Typen inkl. `role`, `sight`, `transportSlots`, `vsUnits`/`vsUnitType`/`vsBuilding`/`vsShip`, `canAttackShips`). `UnitDefinition`, `MilitaryDefinition`, `UnitRole` in `Definitions.cs`; `ContentDatabase.Military/Units/FindUnit/GetUnit` (nicht required); Loader + Validator (Radius ≤ 0,5, Sicht ≥ Reichweite, Spacing ≥ 2×Radius, Multiplikatoren, Freischaltung).
- State: `State/UnitState.cs` (Position, Rotation in Grad, HP, `Formation`, `Stance`, `Orders` mit `Kind` Move/AttackMove/Patrol, `MaxSpeed` Gruppentempo, `NotifyUnreachable`; Wegpunkte, Pfadanfrage, Stuck/Replan; vorbereitet: `EmbarkedShipId`, `HealingAtId`, `AttackTarget*`, `AttackCooldownTicks`, `LastAttackedByOwnerId/Tick`). `GameState.Units`, `GameSimulation.CreateUnit`.
- `Systems/Land/UnitRules.cs` (Limits, Orders, `FormationSlots`), `Systems/Land/UnitMovementSystem.cs` (Pipeline 7a nach NavalCombat): Regel 26 nach Layoutwechsel, Pfadbudget 16 Anfragen/40000 Expansionen pro Tick (älteste zuerst), Steering wie Marktwagen, Layout-Check per `LineOfSight`, Separation über Tile-Buckets (ID-Reihenfolge, max. 0,06/Tick, nie auf gesperrte Felder/andere Insel), Fortschritt über Restweglänge (2 s nahe Ziel = angekommen, 3 s sonst Replan, max. 3).
- `Commands/UnitCommands.cs`: `moveUnits`, `queueUnits`, `attackMoveUnits` (`Queue`), `patrolUnits`, `stopUnits`, `holdUnits`, `setFormation`, `dev.spawnUnits(ownerId, defId, count, x, y)`. Planer: Anführer = nächste Einheit zum Schwerpunkt, ein Pfad für ihn (Blickrichtung aus letztem Segment oder `DirX/DirY`), `Width`, Nahkampf vorne, Slots per `NearestPassable`, Einheiten anderer Landkomponenten werden ausgelassen.
- Save 15/Protokoll 19 nur Changelog ergänzt. `DevCommandTests` erwartet jetzt 6 Dev-Befehle.
- Tests: `Military/UnitMovementTests.cs` (11), `Military/UnitCommandTests.cs` (10 inkl. Content/Validator). `dotnet test`: 1295/1295 grün; Client baut.
- Offen: Gemischte Reihen bei Block (Nahkampf-Rest teilt Reihe mit Fernkampf); Ankunftsrichtung der Formation wird nicht gespeichert; Separation O(n) über Buckets, Benchmark mit 99×8 Einheiten noch nicht gelaufen.

### WP-5 Burgen, Mauern, Ausbildung, Heilen, Entlassen, Finanzen [x]
Depends on: WP-4
Agent: task-worker
Files: `buildings.json` (castle, large_castle, fortress, wall, gate, city_gate, palisade, wooden_gate; Wachturm im Inland), Definitions (`TrainsUnits`, `UnitsPerOrder`, `TrainSecondsPerUnit`, `Gate`, `Heals`), `State/BuildingState.cs` (Ausbildungs-Warteschlange, `GateClosed`), `Systems/Land/TrainingSystem.cs`, `Systems/Land/HealingRules.cs`, Befehle `trainUnits`, `cancelTraining`, `healUnits`, `dismissUnits`, `setGateOpen`, `EconomyFinance` (Zeile Military, Unterhalt der Einheiten außer beim Heilen, Turm-Staffel), LandNavigation-Integration für Mauern und Tore; Tests.
Check: Tests für Ausbildung (Waffen werden abgezogen, Ablehnung ohne Waffen, Freischaltung, 99-Limit), Heilen, Entlassen mit 50 % Rückgabe, Tor für Feind zu und für Eigene offen, Unterhalt; `dotnet test` grün.
Result: [x]
- Content: `BuildingCategory.Military` (angehängt); 8 Militärbauten in `buildings.json` (Burgen ohne Straße, `defense` nur HP); Wachturm ohne `requiresCoast`; Arzt `heals`. `BuildingDefinition.TrainsUnits/UnitsPerOrder/TrainSecondsPerUnit/Heals`; `units.json`/`MilitaryDefinition`: `trainingQueueMax` 5, `healPercentPerSecond` 4, `healCapacityPerBuilding` 8, `healEnterDistance` 2,5, `dismissWeaponRefundFraction` 0,5, Turm-Staffel (`towerBuildingId`, 8, 0,1). Validator erweitert.
- State: `BuildingState.Training` (`UnitTrainingOrder`, Kosten pro Einheit), `GateClosed`; `UnitState.HealTargetId` (jede neue Order löscht es über `ClearMovement`). `SimEventType.UnitTrained` angehängt. Save 15/Protokoll 19 nur Changelog.
- Systeme (Pipeline nach `UnitMovementSystem`): `Land/TrainingSystem.cs` (Spawn per `UnitRules.GroundNextTo`, wartet ohne freies Feld), `Land/HealingRules.cs` + `HealingSystem` (Eintritt idle ≤ 2,5 Felder, sonst erneut hinlaufen; voll → warten; Heilen 1×/s gerundet; Gebäude weg/Ruine/fremd → sofort raus). `IsGateOpenFor` beachtet `GateClosed`.
- Befehle `Commands/MilitaryCommands.cs`: `trainUnits` (Kosten sofort, Training-Coins unter Construction gebucht), `cancelTraining(buildingId, queueIndex)` (volle Erstattung Rest), `healUnits` (nur Verwundete), `dismissUnits`, `setGateOpen` (Einheiten im Tor treten heraus). `dev.spawnUnits` zählt Warteschlange mit.
- Finanzen: `FinanceCategory.MilitaryUpkeep`, `FinanceTotals.MilitaryUpkeep`, `FinanceRates.MilitaryUpkeep`; `IsMilitaryBuilding` (Kategorie Military oder Spieler-`Defense`), `MilitaryUpkeepPerMinute` (Einheiten außer Heilende + Militärbauten, Turmfaktor), aus `BuildingUpkeep` herausgenommen. Client: Zeile „Military upkeep“ im FinanceWindow, Baumenü-Kategorie Military in `Hud.cs`.
- Docs: `PirateSystem.md` Wachturm-Verweis auf DD-076. Tests: `Military/MilitaryBuildingTests.cs` (15); angepasst `ContentTests`, `BuildingCombatTests` (Wachturm Inland), `PlacementTests` (unbekannte ID jetzt `triumphal_arch`).
- `dotnet test`: 1311 grün + 1 danach behobener Test (PlacementTests einzeln grün); Client baut (nur alte Warnung CS0108). Godot-Smoke nicht gelaufen.
- Offen: Mauer/Tor-Ziehen und Burgfenster (WP-11); Ausbildungsaufträge verfallen bei Eroberung (WP-8); Feature-Matrix-Status in WP-13.

### WP-6 Landkampf [x]
Depends on: WP-5
Agent: task-worker
Files: `Systems/Land/LandCombatSystem.cs` (neu), `NavalCombatSystem.cs` (Türme und Schiffe zielen auf Einheiten, Turm-Zielwahl), `UnitCommands.cs` (`attackUnit`, `attackBuilding` für Einheiten), Pipeline, Events (`UnitAttacked`, `UnitKilled`), Tests.
Check: Konter-Tests (Kavallerie schlägt Kanoniere, Musketiere schlagen Kavallerie), Kanoniere zerstören Turm schneller als Infanterie, Turm tötet Einheiten, Schiff trifft Einheit am Strand, Attack-Move greift unterwegs an, Halten bleibt stehen, Frieden: kein Kampf; `dotnet test` grün.
Result: [x]
- `Systems/Land/LandCombatSystem.cs` neu: `LandCombatRules` (Schaden rund ab 0,5 min. 1, Reichweite Mitte→Rand + Nahkampf-Eigenradius, `DamageUnit`/`KillUnit`/`DropTarget`) und `LandCombatSystem` **vor** `UnitMovementSystem` (setzt `UnitState.Engaged` jeden Tick, Bewegung überspringt kämpfende Einheiten; daher kein Save-Feld nötig). Zielwahl: Angreifer-Besitzer (5 s) → Einheiten → Schiffe in Reichweite → Gebäude, Kanoniere Gebäude in Reichweite zuerst; Suche alle 5 Ticks (ID-versetzt) über 8×8-Zellen. Verfolgen über neue `UnitOrderKind.Chase` (vorne eingefügt, Neuplanung bei > 1,5 Feldern, unerreichbar → Ziel fallen lassen); Leerlauf-Leine 8 Felder mit Rückkehr. Move ignoriert Feinde, Hold nur Reichweite. Tote/Ruinen/Schiffe nach allen Schüssen.
- `NavalCombatSystem`: Schiffe ohne Schiffsziel treffen die nächste feindliche Einheit (×0,5) vor Gebäuden; Türme schießen auf Einheiten (zuletzt-angreifende Einheit via `UnitState.LastHitOwnerId/Tick`, sonst nächstes Schiff/Einheit, Gleichstand kleinere ID). `DestroyShip` internal; `BuildingCombatRules.ApplyDamage(owner, attackerId)`-Überladung, `Destroy` löscht Einheitenziele.
- Befehle `attackUnit`, `attackBuildingUnits` (ID `attackBuilding` gehört den Schiffen); `moveUnits`/`patrolUnits` löschen Angriffsziele. Events `UnitAttacked`, `UnitKilled` angehängt. `units.json`: `idleChaseDistance` 8, `shipVsUnitMultiplier` 0,5 (+Validator). `UnitState`: `AttackTargetAuto`, `LastHit*`, `Engaged`; `UnitOrder`: `Leash`, `ReturnX/Y`. Save 15/Protokoll 19 nur Changelog.
- Tests `Military/LandCombatTests.cs` (16): Konter, Turm schneller mit Kanonieren, Turm tötet + Priorität, Schiff am Strand, Attack-Move, Move ignoriert, Hold, Leine, Frieden, Verfolgen, Ablehnungen, Save-Fortsetzung. `dotnet test` 1327/1327 grün; Client baut.
- Offen: Projektile/Trefferverzögerung (sofortiger Schaden); Schiffe als „letzter Angreifer“ für Türme nicht erfasst (nur nächstes Ziel); Pipeline-Reihenfolge in MilitarySystem.md (§ Technik) bei WP-13 auf „LandCombat vor UnitMovement“ korrigieren.

### WP-7 Truppentransport [x]
Depends on: WP-6
Agent: task-worker
Files: `ships.json` (`troop_transport`, `unitCapacity`), `ShipDefinition`, `ShipState.EmbarkedUnitIds`, `Systems/Land/EmbarkPlanner.cs`, `Systems/Land/EmbarkSystem.cs`, Befehle `embarkUnits`, `disembarkUnits`, Schiffsuntergang tötet Passagiere; Tests.
Check: Schiff nicht am Ufer → fährt selbst zur Verladestelle, Einheiten steigen ein; Voll → Meldung; Ausladen auf anderer Insel → Einheiten am Ziel; Ablehnung bei fremdem Schiff oder Handelsschiff; Save-Fortsetzung mitten im Einsteigen; `dotnet test` grün.
Result: [x]
- Content: `troop_transport` (Werte aus WP-1, kleine + große Werft, `unlock` 200 Siedler, `buildShip` prüft `NotUnlocked`), `ShipDefinition.UnitCapacity`/`Unlock`, `unitCapacity` 4/8 bei Kriegsschiffen; Validator (≥ 0, Fraktionsschiffe 0, Unlock-Stufe). `FleetTests` Werftliste angepasst.
- State: `ShipState.EmbarkedUnitIds`, `EmbarkPoint/EmbarkLand`, `DisembarkPoint/DisembarkLand/DisembarkTargetX/Y/DisembarkUnitIds`; `UnitState.BoardShipId` (von `ClearMovement` gelöscht). `MaritimeRules.IssueOrder` (ersetzend) und `StopShip` löschen den Transportplan (`ClearTransportPlan`) → wartende Einheiten bleiben stehen. Verkauf nur ohne Passagiere.
- `Systems/Land/EmbarkPlanner.cs`: Verladestelle (Wasserfeld der Schiffskomponente mit begehbarem 8-Nachbarn in der Landkomponente der Gruppe, Radius 40, Fahrzeit + max. Laufzeit, eigener Kontor-Steg ×0,7, Schiff ≤ 2,5 Felder → nächste Stelle), Anlandestelle (Landfeld am nächsten zum Ziel, Wasserziel snappt ≤ 8 = „hier ausladen“).
- `Systems/Land/EmbarkSystem.cs` (Pipeline nach Healing): Passagiere folgen dem Schiff; Ausladen bei Ankunft (Block-Slots um das Landfeld, dann Formationsmarsch via `UnitOrderPlanner`); Einsteigen 1 Einheit/Schiff alle 5 Ticks (4/s), ≤ 1,5 Felder oder idle ≤ 4; Voll → stoppen + `EmbarkShipFull` (angehängt); Schiff ohne Auftrag fern der Stelle vergisst den Plan. `EmbarkRules.KillPassengers` in `DestroyShip` (je `UnitKilled`).
- Befehle `Commands/TransportCommands.cs`: `embarkUnits(unitIds, shipId)`, `disembarkUnits(shipId, x, y, unitIds?)`. Save 15/Protokoll 19 nur Changelog.
- Tests `Military/TroopTransportTests.cs` (11). `dotnet test` 1338/1338 grün; Client baut.
- Offen: Einheiten auf anderen Inseln werden mit Meldung ausgelassen (keine Planung pro Insel); Laufzeit-Schätzung ist Luftlinie; `MilitarySystem.md` (Kapazitätsabzug ×0,7, Board-Abstand idle 4) bei WP-13 nachziehen.

### WP-8 Eroberung [x]
Depends on: WP-7
Agent: task-worker
Files: `Systems/Land/ConquestSystem.cs`, `SettlementTransfer`-Regeln, `State` (Fortschritt pro Kontor), Victory/Niederlage, `ScoreRules`, Events; Tests.
Check: Einnahme klappt im Krieg; blockiert durch Verteidiger oder Turm; Rückgang; Frieden und Friedensmodus verhindern; Übergabe aller Siedlungsgebäude, Lager und Bewohner; Niederlage; `dotnet test` grün.
Result: [x]
- `Systems/Land/ConquestSystem.cs` neu: `ConquestRules.Status(sim, kontorId)` → `CaptureStatus` (Fortschritt, Fortschritts-Spieler, Capturer, Angreifer, Rate, `CaptureBlock` None/NotAtWar/PeacefulMode/DefendersNearby/DefenseBuildingNearby/NoAttackers/NotCapturable), `ConquestSystem` (Pipeline nach `EmbarkSystem`, 1×/s, Siedlungen in ID-Reihenfolge), `SettlementTransfer.Transfer`, `DefeatRules.Check`. Verteidiger = Besitzer oder Allianz; Abwehrbau = `TrainsUnits` oder `towerBuildingId`, intakt; blockiert/ohne Angreifer −2/s; neuer Capturer → 0.
- Übergabe: Gebäude der `SettlementId` (inkl. Baustellen/Ruinen), Straßen (SettlementId oder alter Besitzer im Gebiet), Felder/Bäume des alten Besitzers im Gebiet, Karren, Marktwagen; Angebote, Baumaterial-Sperre, `PickupBlocked`, Ausbildung und Werft-Warteschlangen ohne Erstattung gelöscht; Heilende des alten Besitzers treten aus; Gefallen (Favor) dieser Siedlung verfällt; Insel erkundet; `Grid.Rebuild()` + `BuildingStateChanged()`. Events `SettlementConquered`/`SettlementLost`/`PlayerDefeated` angehängt.
- State: `BuildingState.CaptureProgress/CaptureOwnerId`, `PlayerState.ConqueredSettlements`; Tuning in `units.json`/`MilitaryDefinition` (`capture*`) + Validator. Save 15/Protokoll 19 nur Changelog.
- `VictorySystem`: `DefeatRules` in jedem Modus; in Modi mit Sieger gewinnt der letzte Unbesiegte. `ScoreRules`: `PlayerScore.Siege` (+50 je Eroberung), Hud-Tooltip zeigt „siege“.
- Tests `Military/ConquestTests.cs` (9: Übergabe inkl. Bauen danach + 3 min Wirtschaft, Verteidiger, Turm, Rückgang, Krieg/Friedensmodus, Status, Niederlage, Save-Fortsetzung). `dotnet test` 1347/1347 grün; Client baut.
- Offen: keine eigene Siegbedingung „Military Victory“ in `victory_conditions` (Endlosspiel endet nie); Spawn-/Rückgabe von Schiffen im Hafen des alten Besitzers unverändert; Feature-Matrix in WP-13.

### WP-9 Gelände-Picking und Höhe im Client [x]
Depends on: WP-3
Agent: task-worker
Files: `client/scripts/Input/CameraRig.cs` (`TerrainPoint`), `client/scripts/World/TerrainHeights.cs`, `client/scripts/World/SelectionRenderer.cs` (Marker und Ringe auf Höhe), `client/scripts/Game/SelectionTool.cs` (Marktwagen-Befehl über `TerrainPoint`)
Check: Client baut, Godot-Smoke grün.
Result: [x]
- `TerrainHeights`: `SurfaceAt(x, z)` (bilinear über die Ecken ≈ Terrain-Mesh, nie unter Wasser) fürs Picking, `MarkerHeight(x, z)` (= max(`HeightAt`, Wasser)), `MaxHeight`.
- `CameraRig.Heights` + `TerrainPoint(screen)`: Strahl ab `MaxHeight` in 0,2er-Schritten gegen `SurfaceAt`, 8× Bisektion, Rückfall Wasserebene. Genutzt für Marktwagen-Befehl, Gebäude-/Kontor-/Harbour-Picking, Klickauswahl und alle Einheitenbefehle; Schiff-Picking bleibt auf der Wasserebene.
- `SelectionRenderer`: Marker auf `MarkerHeight + 0,05` (auch Schiffs-Marker), roter Angriffsmarker, Einheitenringe an interpolierter Position auf `HeightAt`, an den Hang gekippt, ohne Tiefentest; Ring unter dem gewählten Marktwagen; Formations-Geister (`ShowFormationPreview`) auf Geländehöhe.
- Smoke: neuer Check `CheckTerrainPicking` (Schritt 20): Kamera aufs Kontor, Mitte eines Grasfelds projiziert → `TerrainPoint` trifft genau dieses Feld.
- Check: Client baut (nur alte Warnung), Godot headless build, Smoke `SMOKE TEST PASSED`.

### WP-10 Client-Steuerung [x]
Depends on: WP-8, WP-9
Agent: task-worker
Files: `Selection.cs` (Einheiten, gemischt mit Schiffen, Kontrollgruppen), `SelectionTool.cs` (Rahmen mit Höhe, Doppelklick gleicher Typ, Kontext-Rechtsklick, A/S/H/F, Alt, Shift, Rechtsklick-Ziehen für Formation, Cursor), `UiActions.cs`, Marker und Formationsvorschau auf Geländehöhe.
Check: Client baut, Godot-Smoke grün.
Result: [x]
- `Selection`: `Units` neben `Ships` (gemischt), `SelectUnits/SelectGroup/ToggleUnit/IsUnitSelected`, Kontrollgruppen speichern Schiffe + Einheiten (`UnitGroup`), `Prune(..., unitExists)` (Hud übergibt `Units.ContainsKey`).
- `World/UnitRenderer.cs` (neu, Platzhalter für WP-11): Figur in Spielerfarbe je Typ, Interpolation, weiche Drehung, `HeightAt`; unsichtbar an Bord/beim Heilen; `GetPosition`, `PickScreen`, `InScreenRect` (projizieren den Körper mit Höhe). GameRoot verdrahtet ihn (auch `cam_focus` auf Einheiten).
- `SelectionTool`: Klick wählt Einheit zuerst (Bildschirm-Picking), Rahmen wählt Einheiten + Schiffe, Doppelklick/Strg+Klick = alle eigenen gleichen Typs im Bild (auch Schiffe), Shift toggelt. Rechtsklick-Kontext: feindliche Einheit → `attackUnit`; angreifbares feindliches Gebäude → `attackBuildingUnits` (+ Schiffe `attackBuilding`); eigenes Schiff mit `unitCapacity > 0` → `embarkUnits`; eigener Arzt/Burg mit Verwundeten → `healUnits` (nur Verwundete); feindliches Spieler-Kontor im Krieg → `moveUnits` dorthin; Boden → `moveUnits`/`queueUnits` (Shift); Alt → `patrolUnits`. Beladene Transporter + Land → `disembarkUnits`; gemischt: Wasserklick = Schiffsbefehl, Landklick = Einheiten + Ausladen. Rechtsklick-Ziehen: gezogene Linie = Frontreihe (`Width`, `DirX/DirY` weg von der Gruppe, Ziel um halbe Tiefe zurück), Geister-Vorschau; Sim hatte die Parameter schon → keine Sim-Änderung.
- Tasten (neue InputMap-Aktionen in `project.godot`): **V** Angriffsbewegung + Klick (L/R, Shift bleibt im Modus, Esc bricht ab), **U** Stopp (auch Schiffe), **H** Halten, **O** Formation block/line. A/S/F gehören Kamera (WASD) und Fokus, Z/Y kollidiert auf QWERTZ mit Diplomatie (Y) → freie Tasten gewählt.
- Cursor per `Input.SetDefaultCursorShape`: Angriff Cross, Einsteigen CanDrop, Einnehmen PointingHand, Heilen Help, sonst Arrow (nur bei untätigem Bauwerkzeug, nicht über UI).
- `UiActions`: Wrapper für alle Einheitenbefehle (move/queue/attackMove/patrol/stop/hold/setFormation/attackUnit/attackBuildingUnits/embark/disembark/heal/dismiss/train/cancelTraining/setGateOpen).
- Check: Client baut, Godot-Smoke `SMOKE TEST PASSED`. Sim unverändert (keine Tests nötig).
- Offen: `MilitarySystem.md` (Steuerung) nennt A/S/H/F und „Alt = ohne Formation“ → bei WP-13 auf V/U/H/O und Alt = Patrouille angleichen; Minimap-Rechtsklick befiehlt nur Schiffe; Einheiten-Rechtsklick auf feindliche Schiffe (Musketiere/Kanoniere) hat keinen Befehl (Auto-Ziel); Klick-Tests im Spiel/Szenario (WP-13).

### WP-11 Client-Darstellung [x]
Depends on: WP-10
Agent: task-worker
Files: `client/scripts/World/UnitRenderer.cs`, Lebensbalken (Einheiten, Schiffe, beschädigte Gebäude), Einnahme-Leiste, Projektile, `UnitPanel`, `CastlePanel` (Ausbildung), `ShipPanel` (Truppenplätze, „Alle ausladen“), Baumenü-Einträge Militär, Mauer- und Tor-Drag, Minimap-Punkte, Event-Toasts.
Check: Client baut, Godot-Smoke grün.
Result:
- `UnitRenderer` (Picking-API unverändert): eigene Low-Poly-Figuren je Typ in Spielerfarbe (Pikenier mit Schild/Helm, Reiter auf Pferd mit Lanze, Musketier mit Hut/Muskete, Kanonier mit Kanone auf Lafette), Lauf-Wippen, Nahkampf-Ausfall bzw. Rückstoß (aus `UnitAttacked`/`ShipAttacked`/`BuildingAttacked`), Treffer-Wackeln, Einblenden (Skalierung) beim Erscheinen/Aussteigen, Umfallen + Einsinken beim Tod; neu `TryGetHead`, `TryGetMuzzle`.
- Neu `UI/HealthBars.cs`: Overlay im UI-Layer unter dem HUD (Panels verdecken es), Balken über Kopf/Deck/Gebäude per Projektion der 3D-Position mit Geländehöhe; grün→gelb→rot, Rahmen in Besitzerfarbe; sichtbar bei Auswahl, Schaden, Hover (Einheiten) oder gehaltener Alt-Taste. Einnahme-Leiste über Kontoren (Fortschritt in Capturer-Farbe, Fähnchen, Blockgrund bei Hover/Auswahl). Gebäude-/Einnahme-Listen 2–4×/s, sonst keine Allokationen.
- Neu `World/ProjectileRenderer.cs`: gepoolte Leuchtspur (Musketier) und Kanonenkugel im Bogen (Kanonier, Schiff, Turm) aus `UnitAttacked`/`ShipAttacked`/`BuildingFired`/`BuildingAttacked`.
- Neu `UI/Panels/UnitPanel.cs`: Anzahl und HP je Typ, Einzelliste bis 10, Gesamt-HP-Balken, Formation, Stopp, Halten, Heilen (nächster eigener Arzt/Burg, der den Befehl annimmt), Entlassen mit `ConfirmationDialog`. `BuildingPanel`: Ausbildung (Einheiten mit Kosten, +1/+N, Ablehnungs-/Freischalt-Tooltips, Waffenbestand, Einheitenzahl, Warteschlange mit Fortschritt + Abbrechen), Tor öffnen/schließen, Heil-Belegung, Einnahme-Status. `ShipPanel`: Truppen x/y Plätze, Liste je Typ, „Unload all“ (nächstes freies Landfeld ≤ 8).
- Baumenü Military zeigt alle 8 Bauten plus Wachturm (auch in Maritime); Tooltips (HP, Ausbildung, Tor, Ziehen). Mauer/Palisade/1×1-Tore per L-Linie ziehen (`BuildTool`, `PlaceBuildingsCommand`). Minimap: Einheitenpunkte. Toasts/Event-Log: UnitTrained, UnitKilled, EmbarkShipFull, SettlementConquered/Lost, PlayerDefeated (auch fremde). Hilfezeile um Einheitentasten ergänzt.
- Texte englisch wie alle bestehenden Panels (die UI ist durchgehend englisch, nicht deutsch).
- Check: Client baut (nur alte Warnung CS0108), Godot headless build, Smoke `SMOKE TEST PASSED`. Sim unverändert.
- Offen: Smoke deckt Einheiten nicht ab (Szenario `military` in WP-13 soll Panels/Balken anfassen); Projektile in Mehrspieler nur für Ereignisse, die der Client erhält; `icon.svg.import` war schon vor dem WP geändert.

### WP-12 KI-Verteidigung [x]
Depends on: WP-8
Agent: task-worker
Files: `Ai/MediumAi.Military.cs` (neu), MediumAi-Hook, Tests.
Check: KI-Test baut Burg und Garnison im Krieg, schickt sie gegen Belagerer; bestehende KI-Tests grün.
Result: [x]
- `Ai/MediumAi.Military.cs` neu: `ManageMilitary(home)` läuft pro KI-Entscheidung (10 s) in `Develop` nach `ManagePirates`, vor `ManageMainShip`; nichts im Friedensmodus. Alarm (`milAlert` in `AiState.Memory`, hält 180 s): Krieg (nur Lesen von `State.Diplomacy`), feindliche Landeinheiten auf eigener Insel / ≤ 20 Felder ums Kontor, feindliche Schiffe mit Truppen ≤ 20 Felder, fremder Einnahme-Fortschritt.
- Bei Alarm: Burg auf der Heimatinsel (`TryBuild`, Freischaltung/Münzen mit Log), Garnison 4 + 1/150 Einwohner (max. 16), ein `trainUnits`-Auftrag zur Zeit, Musketiere abwechselnd mit Infanterie sobald frei und bewaffnet. Ohne eigene Schwertproduktion kauft das Hauptschiff Schwerter (`SwordsToBuy`, bis 5 Einheiten je Fahrt) über den bestehenden `TaskBuy` (Hook in `ManageMainShip`/`ContinueBuy`).
- Immer, wenn Einheiten da sind: < 40 % HP → `healUnits` zum nächsten eigenen Arzt/Burg der Insel; Garnison der bedrohten Insel → `attackMoveUnits` zur feindlichen Einheit nächst dem Kontor (nicht erneut, wenn schon unterwegs/kämpfend); untätige Einheiten ohne Bedrohung > 6 Felder von der Burg → `moveUnits` neben die Burg. Keine Angriffe auf andere Inseln, kein Einschiffen.
- Tests `Ai/AiMilitaryTests.cs` (5): Burg + Ausbildung mit Schwertern + Schwert-Bedarf, eigene Schwertschmiede → kein Kauf, Garnison gegen Belagerer, Heilen + Rückkehr, Frieden/Friedensmodus ohne Aktion. `dotnet test` 1352/1352 grün; Client baut.
- Offen: Schwertkauf-Fahrt nur indirekt getestet (`SwordsToBuy`); keine Große Burg/Festung; Feature-Matrix/MilitarySystem.md in WP-13.

### WP-13 Szenario, Verifikation, Feature-Matrix [x]
Depends on: alle
Agent: task-worker
Files: `Scenarios/ScenarioCatalog.cs` (Szenario `military`), Client-Szenariotest (Einsteigen, Ausladen, Hangklick, Einnahme), Feature-Matrix, README/technische Docs bei Bedarf.
Check: vollständiges `verify`, Godot-Smoke, Szenario-Test, `tools/build/network-smoke.sh` bzw. Windows-Äquivalent, wenn vorhanden.
Result:
- Szenario 13 `military` (Burg, Arzt, Waffen, 9 Einheiten, Transporter vor der Küste, KI-Kontor mit Turm + 3 Infanterie im Krieg) + `MilitaryScenarioTests` (Einsteigen → Landung → Verteidiger → Turm → Einnahme nach 99 s, Save-Fortsetzung). Client-`MilitaryScenarioTest` (`--scenario military --scenario-test`): Hangklick (Marker auf Geländehöhe, Ankunft), Einsteigen/Ausladen per Rechtsklick, Kampf, Einnahme, Balken + UnitPanel → PASSED in ~50 s real (145 Spiel-s). Client-Hooks: `SelectionTool.ReleaseRight`, `SelectionRenderer.MarkerPosition`, `HealthBars.DefenseBuildings/CaptureBars`.
- Tests: 1356/1356 grün; Flaky-Suche: 4 volle Läufe (trx) ohne einen Fehlschlag → nicht reproduzierbar, keine Ursache gefunden.
- Godot: Headless-Build ok, Smoke PASSED, `chains`-Szenariotest PASSED, `military` PASSED. Client-Build 0 Warnungen.
- Netzwerk: `network-smoke.sh` über Git Bash (WSL-`bash` ungeeignet) PASSED (Host Tick 80, Gast Tick 55). Neu: `MessageCodecTests.Snapshot_round_trips_land_units_and_embarked_troops` (halb verladen, Units/EmbarkedShipId/EmbarkedUnitIds identisch).
- Perf: `Benchmark --bigmap proc_isles_g5_rand_ns_8_1_80_lh --ais 8 --units 50` (neue Option, 400 Infanterie marschieren alle 30 s quer über die Heimatinsel, 6000 Ticks): Tick avg 1,19 ms (ohne Einheiten 0,31), p95 8,8, p99 14,6, max 95 ms (Tick 841; die drei >50-ms-Ticks gibt es auch ohne Einheiten = KI). `Units` avg 0,93 ms, max 27,6 ms beim Befehlsburst. Keine Optimierung nötig.
- Docs: MilitarySystem.md (Steuerung V/U/H/O, Alt = Patrouille, Kampf vor Bewegung, Board-Abstand 4, Kai-Bonus ×0,7, NotCapturable, KI-Details); Feature-Matrix §3/5/6/7/8/11/16, Übersicht, „Neu im Rework“ auf `umgesetzt`; GettingStarted (Steuerung, Szenarien 12+13), README „thirteen scenarios“. LandNavigation.md unverändert.
- Offen: Minimap-Rechtsklick nur Schiffe; Rechtsklick Einheit → feindliches Schiff ohne Befehl; Triumphbogen weiter offen.

## Decisions

- 2026-12-21 (Nutzer): Eigenes Truppentransportschiff; Kriegsschiffe tragen wenige Einheiten, Handelsschiffe keine.
- 2026-12-21 (Nutzer): Eroberung durch Einnehmen des Kontors (Einnahme-Leiste) statt Bau auf der Ruine.
- 2026-12-21 (Nutzer): Voller Umfang: 4 Einheiten, Burg, Große Burg, Festung, Mauern, Tore, Palisaden, Heilen, Eroberung.
- 2026-12-21 (Nutzer): Die KI verteidigt in diesem Paket nur.
- 2026-12-21 (Nutzer): Freie Bewegung mit Einheiten-Radius; Inselhöhe für Marker, Ringe und Picking; der Marktwagen bekommt dieselbe Navigation.
- 2026-12-21 (Nutzer, delegiert): Alle weiteren Fragen werden im Sinne von Anno 1602 und des Spielspaßes entschieden. Die Werte oben sind meine Festlegungen.
- 2026-12-21: Burgen schießen nicht (wie Anno); Türme verteidigen. Grund: klare Rollen, kein Burgen-Spam.

## Open questions

- keine
