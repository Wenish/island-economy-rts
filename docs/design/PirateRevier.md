# Natürliche Piratenreviere und sichere Nestplatzwahl (DD-070)

**Status: umgesetzt** (2026-12-21). Endgültige Werte stehen in `pirates.json` und in diesem Dokument; Messwerte im Abschnitt [Balancing](#balancing-dd-070). Code: `World/SeaZones.cs`, `Systems/Pirates/PirateRevier.cs`, `PirateNestRules.cs`, `PirateRaidRules.cs`, `PirateShipSystem.cs`; Client: `Core/PirateView.cs`, `UI/Minimap.cs`, `World/PirateZoneRenderer.cs`.

## Ausgangslage vor DD-070

- **Starres Revier:** Es ist ein Kreis mit 60 Feldern um das Nest (`revierRadius` in [pirates.json](../../src/IslandEconomyRTS.Simulation/Content/Data/pirates.json)). Er schneidet Inseln mitten durch, deckt viel leeres Meer ab und ist für große Karten zu klein.
- **Weitere Crews finden kein Nest:** In [PirateNestRules.cs](../../src/IslandEconomyRTS.Simulation/Systems/Pirates/PirateNestRules.cs) (`RankSites`, `DistanceToOtherReviers`) gelten mehrere Einschränkungen zusammen:
  - Abstand zu anderen Nestern als Kreisabstand (1,6 × 60 = 96 Felder),
  - nur unbesiedelte Inseln,
  - die Annahme in [PirateWaveSystem.cs](../../src/IslandEconomyRTS.Simulation/Systems/Pirates/PirateWaveSystem.cs) verlangt einen Spawnpunkt am Kartenrand im selben Gewässer (`EdgeSpawn`).
  - Scheitert das, versucht die Crew es still alle 60 Sekunden erneut. Weder Spieler noch Tests sehen einen Grund.

## Idee: Inselgewässer („Seezonen“)

```mermaid
flowchart LR
    Karte[TileMap statisch] -->|"einmal beim Laden, Multi-Source-BFS"| Zonen["SeaZones: jedes Wasserfeld gehoert zur naechsten Insel"]
    Zonen --> Nachbarn["Insel-Nachbarschaft: Zonen beruehren sich"]
    Nachbarn --> Revier["Revier = Nestinsel-Zone + Nachbarzonen bis Groessenbudget"]
    Revier --> Abfragen["O(1) Abfrage: IsInRevier(tile)"]
```

1. **Seezonen (einmal pro Karte, nicht gespeichert):**
   - Eine Multi-Source-Breitensuche läuft von allen Küstenfeldern aller Inseln gleichzeitig über schiffbares Wasser.
   - Jedes Wasserfeld bekommt die Nummer der nächsten Insel und seinen Abstand zu ihr.
   - Gleichstände gehen an den kleineren Inselindex, damit das Ergebnis deterministisch ist.
   - **Offene See:** Wasser weiter als `zoneMaxDistance` (30 Felder, 8-Nachbar-Schritte) von jeder Insel gehört zu keiner Zone. So folgen Reviere den Inselgruppen statt sich über leere Ozeane zu legen.
   - Gespeichert als `ushort[]` pro Feld (bei 1000 × 1000 Feldern etwa 2 MB).
   - Die Rechnung ist linear in der Feldzahl und kostet einmalig wenige Dutzend Millisekunden. Zwischengespeichert wird sie wie `WaterNavigation.For(sim)`.
   - Inselfelder selbst zählen zur eigenen Zone, damit Kontore auf Revierinseln im Revier liegen.
2. **Nachbarschaft der Inseln:** Zwei Inseln sind Nachbarn, wenn sich ihre Zonen berühren. Diese Liste entsteht im selben Durchlauf.
3. **Revier einer Crew:**
   - Es ist eine Liste von Inselindizes: zuerst die Nestinsel, dann über die Zonengrenze angrenzende Inseln, jeweils die nächste Inselmitte zuerst (Gleichstand: Inselindex).
   - Es wächst, solange das Zonenwasser im Budget bleibt (`waterBudget` 36.000 Wasserfelder × Stufenfaktor; eine zu große Insel wird übersprungen, kleinere dürfen folgen) und die nächste Inselmitte innerhalb von `maxReach` liegt (sonst endet das Wachstum). Die Nestinsel zählt immer.
   - Damit entsteht genau dein Beispiel: alles Wasser um die Nestinsel und die Inseln drumherum.
   - Die Liste ist klein und wird pro Crew gespeichert (`RevierIslands`). Die Zugehörigkeit eines Feldes prüft man so: Zone des Feldes nachschlagen, dann eine Bitmenge abfragen (O(1)).
4. **Wachstum mit der Kontor-Stufe:**
   - Wächst das Piratenkontor eine Stufe (Stufe I Lager → Stufe II Versteck → Stufe III Festung), wächst das Revier spürbar mit: sowohl das Wasserbudget (100 % / 140 % / 185 %) als auch die maximale Reichweite (`stageMaxReach`: 110 / 140 / 175 Felder) steigen mit jeder Stufe.
   - Das Revier wird genau beim Kontor-Ausbau deterministisch neu berechnet (`RevierIslands` erweitert sich um weitere Nachbarinseln).
   - Für Spieler, die das Nest bereits kennen, aktualisiert sich die Revier-Anzeige sofort (inkl. kurzer Meldung im Ereignislog, dass die Crew ihr Revier ausgeweitet hat).
5. **Überschneidungen und umkämpfte Gewässer:**
   - **Reviere dürfen sich frei überschneiden.** Es gibt keine Sperrzonen für Nachbarinseln fremder Crews.
   - Nur die fremde **Nestinsel selbst** wird nicht als eigener Nestplatz gewählt (zwei Crews bauen nicht auf derselben Insel).
   - Alle Wasserfelder, die in zwei oder mehr Revieren liegen, sind „umkämpfte Gewässer“ – genau dort treffen die Crews aufeinander und bekämpfen sich.

## Robuste Nestplatzwahl

- **Abstand zu anderen Crews:**
  - Zwei Crews siedeln nicht auf derselben Insel.
  - Für eine gute Verteilung über die Karte werden Inseln außerhalb bestehender Reviere bevorzugt, aber Überschneidungen sind ausdrücklich erlaubt.
- **Abstufung bei Platzmangel**, ohne still zu blockieren:
  1. Bevorzugt: Abstand zu Heimatinseln ≥ 60, nicht im fremden Revier, hoher Bedrohungswert.
  2. Überschneidung mit fremden Revieren erlaubt (Abstand zu Heimatinseln ≥ 60).
  3. Der Abstand zu Heimatinseln wird schrittweise gelockert (45, 30 Felder).
  4. Letzte Stufe: jede freie, bebaubare Insel im erreichbaren Meer.
- **Spawnpunkt:**
  - Gibt es keinen Kartenrand im selben Gewässer, startet die Welle an der dem Nest nächsten Stelle offener See innerhalb dieser Wasserfläche. So werden auch Binnenmeere und geschlossene Lagunen erreichbar.
  - Bevorzugt wird weiterhin der Kartenrand, wie in Anno: Die Piraten kommen von außen.
- **Diagnose:**
  - Findet eine Crew keinen Platz, bekommt der Host ein Ereignis `PirateNoNestSite` mit Grundcode (`NoFreeIsland`, `NoValidSite`, `NoReachableWater`; „alles in fremden Revieren“ blockiert seit der Überschneidungsregel nicht mehr). Die Crew wartet und versucht es erneut; der Client loggt den Grund einmal pro Crew und Grund.
  - Das Debug-Menü (F8) zeigt den Grund in der Statuszeile der Crew.
- **Test vorab:**
  - Erst wird das Problem nachgestellt: große generierte Karte, 3 bis 4 Crews per Debug-Spawn.
  - Prüfung: Alle Crews gründen ein Nest, gegebenenfalls über eine der Abstufungen.
  - Der Test protokolliert, an welcher Regel es heute scheitert, damit die Ursache belegt ist.

## Anpassungen der Verhaltenslogik (Simulation)

- **Neue Regeln** in `PirateRevier.cs`: `IsInRevier(crew, tile)`, `RevierWaterTiles(crew)`, `RandomPatrolTile(crew, rng)` (zieht zufällig aus den Wasserfeldern der Revierzonen) und `IsContested(tile)`.
- **[PirateShipSystem.cs](../../src/IslandEconomyRTS.Simulation/Systems/Pirates/PirateShipSystem.cs):**
  - Patrouillenziele kommen aus `RandomPatrolTile`.
  - Die Leine greift, sobald ein Schiff weiter als `leashMargin` (8 Felder) vom nächsten Revierfeld entfernt ist. Im Revier kostet die Prüfung O(1); erst außerhalb wird eine Kreisscheibe mit diesem Radius nach Revierfeldern abgesucht.
- **Weitere Umstellungen auf `IsInRevier`:**
  - die Zielwahl für Überfälle in `PirateRaidRules`:
    - Nebeninseln im Revier bleiben erste Wahl.
    - **Heimatinsel bei Rohstoffbedarf:** Braucht die Crew Rohstoffe (für ihr nächstes Bauvorhaben, ein Schiff oder Nahrung/Rum) und gibt es keine ungeschützte Nebeninsel im Revier, darf sie auch eine Heimatinsel im Revier überfallen – allerdings mit deutlich höherem Cooldown pro Spieler (`raid.homeRaidCooldownSeconds`, Vorschlag 720 s / 12 min statt 240 s), damit es fair bleibt. Vorwarnung, Schutz durch Wachturm/Kriegsschiff und Schutzgeld gelten unverändert.
  - die Bewertung der Bedrohung bei der Nestwahl (Kontore auf Revierinseln, Seewege werden alle 4 Felder abgetastet),
  - der Übergang zu „bekanntes Revier“ in `PirateIntelRules`,
  - die KI-Prüfungen in `MediumAi.Pirates.cs`.
- **Gerücht:** Es bleibt ein bewusst ungenauer weicher Kreis um die Begrenzungsbox des Reviers. Erst „bekannt“ zeigt die echte Form.
- **Altes Feld:** `revierRadius` bleibt nur als Rückfall für alte Spielstände ohne `RevierIslands`. Beim Laden wird das Revier aus der Nestinsel neu berechnet.

## Client (Darstellung)

- **Feine Ränder:**
  - `PirateView` liefert pro Crew eine Maske, ob ein Feld im Revier liegt, abgeleitet aus Seezonen und `RevierIslands`.
  - Minimap und große Karte (M) färben Wasserfelder in der Crewfarbe und ziehen eine Randlinie entlang der Zonengrenze. Der Rand folgt Küsten und Inseln, weil die Zonen auf Feldebene berechnet sind.
  - Die Maske wird nur neu erzeugt, wenn sich das Revier ändert (Gründung, Stufenaufstieg, Rückkehr), nicht in jedem Bild.
- **Umkämpfte Gewässer:** Felder, die in zwei Revieren liegen, werden zweifarbig schraffiert.
- **Welt-Overlay:** `PirateZoneRenderer` baut sein Netz aus der Randlinie statt aus einem Kreis.
- **Handelsrouten-Editor:** Die Warnung tastet die Strecke über `IsInRevier` ab.

## Inhalte und Versionen

- **Neuer Block in `pirates.json`:**
  - `revier.zoneMaxDistance` (30)
  - `revier.waterBudget` (36000; Entwurf 25000)
  - `revier.stageBudgetFactors` ([1.0, 1.4, 1.85]; Entwurf [1.0, 1.35, 1.75])
  - `revier.stageMaxReach` ([110, 140, 175]; Entwurf [95, 120, 150])
  - `raid.homeRaidCooldownSeconds` (720)
  - `nestSite.relaxedHomeDistances` ([45, 30]); `minNestDistanceFactor` entfällt.
  - `crewCounts`: Kartenseite 0 → 1, 400 → 2, 520 → 3 Crews.
  - Alle Werte werden in der Inhaltsprüfung kontrolliert.
- **Spielstand:** `PirateCrewState.RevierIslands` kommt als optionales Feld dazu. Das Format bleibt 14, alte Spielstände rechnen das Revier beim Laden neu. Protokoll bleibt 18, weil Snapshots den Zustand mitsenden.
- **Dokumentation:**
  - DD-070 in [DesignDecisions.md](../DesignDecisions.md),
  - [PirateSystem.md](../design/PirateSystem.md) Abschnitte Revier und Nestplatz,
  - GDD §19.4,
  - Zeile „Sichtbares Revier“ in der Feature-Matrix.

## Kosten und Determinismus

- **Einmalig:** BFS über alle Felder beim Kartenladen. Auf einer 1000×1000-Karte soll sie unter 100 ms bleiben; ein Test misst das.
- **Laufend:**
  - Feldabfragen kosten O(1).
  - Die Revierbildung ist eine Breitensuche auf dem Inselgraph mit höchstens etwa 80 Inseln. Sie läuft nur bei Gründung, Stufenaufstieg und Rückkehr.
- **Determinismus:** Es gibt keinen Zufall bei Zonen und Revieren. Die Reihenfolge ist fest (Inselindex, Abstand).

## Tests

- **Seezonen:**
  - Jedes schiffbare Wasserfeld innerhalb von `zoneMaxDistance` gehört zur nächsten Insel.
  - Die Zuordnung ist bei gleichem Seed identisch.
  - Die Laufzeit bleibt innerhalb der Grenze.
- **Revier:**
  - Es enthält die Nestinsel und deren Nachbarn.
  - Es respektiert Wasserbudget und Reichweite.
  - Es wächst mit der Neststufe.
  - Überschneidungen mit anderen Crews werden korrekt als umkämpfte Gewässer erkannt.
- **Nestplatz:** Auf großen Karten finden alle Crews (3 bis 4) ein Nest. Die Abstufungen werden getestet, das Diagnoseereignis kommt bei unmöglicher Karte.
- **Verhalten:** Leine, Patrouillenziele und Überfallziele verwenden die neue Form.
- **Bestehende Tests & Balancing:** Balancing- und Langzeittests über mehrere Seeds messen (z. B. 3–5 Seeds auf großen Karten). Falls weiterhin zu selten Inseln überfallen werden, `zoneMaxDistance`, `waterBudget`, `stageBudgetFactors`, `stageMaxReach` und die Überfall-Cooldowns sinnvoll nachjustieren – spürbare Bedrohung, aber fair (keine KI geht pleite, Heimatinsel-Cooldown schützt vor Dauerüberfällen). Spielstände laden und laufen identisch weiter, auch alte ohne `RevierIslands`.
- **Client:** Smoke-Test und Szenario `pirates` bestehen.

## Balancing (DD-070)

Messung mit `PirateBalanceTests.Pirate_balance_over_large_maps` (nur mit `ISLAND_PIRATE_BALANCE=1`, Release, etwa 2 min): Karten `proc_isles_g5_rand_ns_4_<seed>_a_lh` (528², 22 Inseln, 3 Crews) mit Seeds 7, 11, 23, 42, 99, 4 mittlere KIs, Piraten „Normal“, natürliche Aktivierung (erste Welle bei Minute 55–71, weitere Crews je 20 min später). Die schnelle Fassung im normalen Testlauf ist `Pirates_are_a_felt_but_fair_threat_within_an_hour_of_the_first_wave`.

| Wert (15 Crews, 60 min nach der ersten Welle) | Entwurf (25.000 / 95–150) | Endstand (36.000 / 110–175) |
|---|---|---|
| Inselüberfälle (Versuche) | 43 (47) | 64 (77) |
| Crews ohne einen einzigen Überfallversuch | 7 | 2 |
| Revier Stufe I: Inseln / Anteil am Kartenwasser | 2–3 / 6,0–10,4 % | 2–5 / 8,4–14,9 % |
| Revier Stufe II: Anteil am Kartenwasser | 10,1–14,1 % | 13,1–19,3 % |
| Umkämpftes Wasser | 0–10,4 % | 0–10,2 % |
| Kleinster KI-Kassenstand während des Laufs | 3–67 | 0–51 |

- Endstand mit 75 min Messfenster: 94 Inselüberfälle (108 Versuche), davon 3 auf Heimatinseln (nur bei Bedarf); Median 8,3 Spielminuten pro Überfallversuch und Crew ab Gründung (Spanne 3,8–26,7). Jede Crew gründet ihr Nest (alle 15 innerhalb von 2 min nach Ankunft) und überfällt oder entert mindestens einmal; eine Crew fand nur verteidigte Ziele (Wachturm oder Kriegsschiff am Kontor) und enterte stattdessen Schiffe.
- Keine KI ist ausgelöscht oder pleite. Der niedrige Mindestkassenstand ist normal: Ohne Piraten sinkt er auf denselben Karten auf 0–53 Taler, weil die mittlere KI ihr Geld ausgibt.
- Unverändert: `zoneMaxDistance` 30 (größere Zonen füllen das Budget mit weniger Inseln), Überfall-Cooldown 240 s, Heimatinsel-Cooldown 720 s.