# Freie Landnavigation (DD-074)

## Ziel und Grundprinzipien

Landeinheiten und der Marktwagen bewegen sich frei und weich über die Insel, statt Feld für Feld in Treppen zu springen. Die Steuerung soll sich wie in Age of Empires II anfühlen: Befehle werden sofort angenommen, Gruppen laufen geordnet und niemand bleibt an einer Hausecke hängen. Gleichzeitig bleibt die Simulation einfach und deterministisch.

- **Raster für die Suche, freie Position für die Bewegung.**
  - Die Wegsuche läuft auf dem vorhandenen Kachelraster (8 Nachbarn).
  - Gelaufen wird auf kontinuierlichen Positionen (`double`), entlang geglätteter Wegpunkte.
- **Jede Einheit hat einen Radius.** Er bestimmt, durch welche Lücken sie passt, und wie dicht Einheiten nebeneinander stehen.
- **Gleiche Regeln für alle.** Mensch, KI und Marktwagen nutzen dieselbe `LandNavigation`.
- **Host-autoritativ und deterministisch.** Kein Zufall, keine Wanduhr, Iteration in aufsteigender ID-Reihenfolge. `double` ist erlaubt, weil der Host rechnet (wie bei Schiffen, DD-003).
- **Abgeleiteter Zustand.** Begehbarkeit, Komponenten und Wegcache werden nicht gespeichert, sondern aus Karte und Gebäuden neu aufgebaut.

## GDD-Bezug

- §18.5 Movement and Navigation, §28.10 Navigation Systems („Land Navigation“).
- DD-058 (Wegtempo), DD-062 (Marktwagen), DD-016 (Flüsse und Brücken), DD-071 (Einheiten und Radien), DD-072 (Verladestellen).
- Vorbild im Code: `World/WaterNavigation.cs` (8-Nachbar-A*, Glättung, `LineOfSight`, Komponenten, Cache über `For(sim)`).

## Regeln

### Begehbarkeit

1. Ein Feld ist begehbar, wenn es in der Karte liegt und
   - begehbares Gelände ist (Gras, Strand, Wald; dieselbe Menge wie `TerrainInfo.IsBuildable`), **oder**
   - einen Weg trägt (Feldweg, Pflaster, Platz oder Brücke; Brücken machen Flussfelder begehbar),
   - und kein Gebäude darauf steht. Wege zählen nicht als Gebäude.
2. Wasser, Fels und Gebirge, Flüsse ohne Brücke und Seen sind nie begehbar.
3. Gebäude sperren ihr ganzes Footprint, auch Baustellen und Ruinen. Ausnahmen sind Tore (Regel 4) und die Ruinen von Mauern, Toren und Palisaden (`ruinPassable`): Sie sind eine Bresche und für alle begehbar (DD-159).
4. **Tore** (`BuildingDefinition.Gate = true`: `gate`, `city_gate`, `wooden_gate`):
   - offen (Standard): begehbar für den Besitzer, seine Verbündeten (Zustand `Alliance` oder gleiches Team) und den Marktwagen eines dieser Spieler; für alle anderen wie eine Mauer;
   - geschlossen (`setGateOpen false`): für alle gesperrt, auch für den Besitzer.
   - Durchgang ist nur die mittlere Spalte entlang der Tiefe (`Footprint.IsPassage`). Beim Stadttor (3×2) sperren die beiden Seiten wie eine Mauer; Tore mit Breite 1 sind ganz begehbar (DD-161).
   - Unter dem Durchgang darf ein eigener Weg liegen, sein Tempo gilt auch im Tor. Karren, Träger und Arbeiter nutzen dieselbe Regel über `GridIndex.BlocksWalker` (DD-161).
   - Die Abfrage lautet deshalb `IsPassable(tile, ownerId)`; ohne Tor ist das Ergebnis für alle Besitzer gleich.
5. Mauern und Palisaden sperren für alle, auch für den Besitzer.
6. Begehbarkeit hängt nicht vom Territorium ab. Einheiten dürfen fremdes Gebiet betreten (Krieg und Eroberung brauchen das); der Marktwagen bleibt nach DD-062 auf seiner Insel.

### Kosten und Tempo

7. Ein gerader Schritt kostet 1, ein diagonaler √2, jeweils geteilt durch den Tempofaktor des Feldes.
8. Tempofaktor:
   - auf einem Weg: `RoadSpeedPercent / 100` (Feldweg 1,0, Pflaster 1,5, Plätze 2,0; DD-058);
   - auf Wald mit stehenden Bäumen: 0,75 für Einheiten;
   - sonst 1,0.
   - Der Marktwagen behält seinen eigenen Faktor abseits der Wege (`OffRoadSpeedFactor`, DD-062).
   - Zwischen zwei Feldern zählt der langsamere Faktor (wie DD-058).
9. Diagonalen schneiden keine Ecken: Ein diagonaler Schritt ist nur erlaubt, wenn beide angrenzenden geraden Nachbarn begehbar sind.

### Wegsuche und Glättung

10. `FindPath(from, to, ownerId, radius)` sucht mit A* (8 Nachbarn, Heuristik Oktil-Distanz, Gleichstand → kleinerer Feldindex) und liefert eine Liste von Wegpunkten als `double`-Koordinaten (Feldmitten, Start und Ziel exakt) oder `null`, wenn das Ziel nicht erreichbar ist.
11. Liegt `to` nicht begehbar, wird zuerst `NearestPassable(to, 4, ownerId)` gesucht; gibt es keins, ist das Ergebnis `null`.
12. **Radius:** Ein Feld ist für eine Einheit mit Radius r > 0,5 nur nutzbar, wenn auch die Nachbarfelder innerhalb von r begehbar sind. Praktisch: Radius ≤ 0,5 passt durch jede einfeldige Lücke; die Werte aus DD-071 (0,3 und 0,4) passen durch jede Lücke, die ein Fußgänger nutzen kann, aber nicht diagonal zwischen zwei Gebäudeecken hindurch (Regel 9).
13. **String-Pulling:** Nach der Suche werden Zwischenpunkte entfernt, solange `LineOfSight(a, b, radius)` gilt: Die Strecke von a nach b, verbreitert um den Radius, berührt kein gesperrtes Feld. Ergebnis: gerade Linien in jede Richtung, auch schräg über offenes Gelände, ohne Treppenstufen.
14. Die Wegsuche ist deterministisch: gleiche Karte, gleiche Gebäude, gleicher Start und gleiches Ziel ergeben dieselben Wegpunkte.
15. Pfadanfragen haben ein Budget pro Tick (wie `ShipMovementSystem.ServePathRequests`). Wartende Einheiten bleiben bis zur Antwort stehen bzw. laufen ihren alten Weg weiter.

### Komponenten

16. Jede Insel wird in zusammenhängende Landkomponenten zerlegt (8 Nachbarn mit Regel 9). Tore zählen dabei als begehbar, Mauern nicht. Komponenten ändern sich nur, wenn sich das Gebäude- oder Weglayout ändert (`Grid.LayoutVersion`).
17. Liegen Start und Ziel in verschiedenen Komponenten, ist das Ziel ohne Schiff unerreichbar. Der Truppentransport (DD-072) nutzt die Komponente, um Verladestellen zu finden.
18. `NearestPassable(p, maxRadius, ownerId)` sucht in Ringen um p das nächste begehbare Feld (Gleichstand → kleinerer Feldindex).

### Cache

19. `LandNavigation.For(sim)` liefert eine pro Simulation zwischengespeicherte Instanz. Ändert sich `Grid.LayoutVersion` (Bau, Abriss, Ruine, Weg, Tor), liest sie nur die geänderten Felder sowie Tore und Breschen neu und bestimmt die Komponenten nur auf Inseln, deren Begehbarkeit sich geändert hat. Das Ergebnis ist dasselbe wie bei einem vollständigen Neuaufbau (`MatchesFullRebuild` im Test). Der Torzustand (offen/geschlossen) wird bei jeder Abfrage frisch gelesen und braucht keinen Neuaufbau.
20. Ein Spielstand speichert keine Navigationsdaten. Nach dem Laden entsteht der Cache neu und liefert dieselben Wege.

### Bewegung (Steering)

21. Jede Einheit folgt ihren Wegpunkten mit konstantem Tempo (Felder/s, DD-071) mal Tempofaktor des aktuellen Feldes. Sie dreht sich mit begrenzter Wendegeschwindigkeit in Laufrichtung (`Rotation` in Grad).
22. **Separation:** Überlappen sich zwei Einheiten (Abstand der Mittelpunkte < Summe der Radien), werden beide auseinandergeschoben, höchstens bis auf begehbare Positionen. Reihenfolge nach aufsteigender ID.
23. **Gruppen:** Eine gemeinsam befohlene Gruppe läuft mit dem Tempo der langsamsten Einheit. Jede Einheit bekommt einen eigenen Zielpunkt aus der Formation (DD-071: `block` oder `line`, Abstand 0,9 Felder, Nahkampf vorne, Fernkampf hinten). Formationspunkte auf gesperrten Feldern werden mit `NearestPassable` ersetzt.
24. **Ankunft:** Eine Einheit ist angekommen, wenn sie höchstens 0,15 Felder von ihrem Zielpunkt entfernt ist oder 2 s lang nicht vorankommt, weil ihr Zielpunkt besetzt ist. Nach der Ankunft stehen keine zwei Einheiten auf demselben Punkt (Separation).
25. **Neu planen:** Ändert sich `LayoutVersion` und liegt ein gesperrtes Feld auf dem restlichen Weg, oder kommt eine Einheit 3 s lang nicht voran, plant sie neu. Gibt es keinen Weg mehr, bleibt sie stehen (Meldung an den Besitzer nur bei Einzelbefehlen).
26. Steht eine Einheit nach einem Bau auf einem gesperrten Feld, wird sie auf `NearestPassable` versetzt.

### Marktwagen

27. Der Marktwagen nutzt dieselbe Navigation mit Radius 0,4, nur auf seiner Insel, und bevorzugt Wege über die Kosten aus Regel 8.
28. Er fährt mit kontinuierlicher Position, `Rotation` und Wendetempo. Alles andere aus DD-062 (Laden, Handeln, Heimschicken, Verlust mit dem Heimatgebäude) bleibt gleich.
29. Alte Spielstände mit Feld-Pfad: Pfad verwerfen, Position übernehmen, Wagen im Leerlauf.

### Darstellung (Client)

30. Der Client interpoliert Position und Drehung zwischen zwei Ticks und dreht weich (Slerp).
31. Die Höhe kommt bilinear aus den Geländehöhen (`TerrainHeights.HeightAt(x, z)` auf Basis von `TileTop`). Einheiten, Wagen, Auswahlringe, Zielmarker und Formationsvorschau sitzen auf dieser Höhe.
32. Picking (Klick auf Gelände) trifft die echte Geländeoberfläche (`CameraRig.TerrainPoint`), auch an Hängen, nicht nur die Ebene y = 0.

## Daten

| Feld | Ort | Bedeutung |
|---|---|---|
| `radius` | `units.json` | Radius der Einheit in Feldern (0,3 oder 0,4) |
| `speed` | `units.json` | Tempo in Feldern pro Sekunde |
| `forestSpeedFactor` | `units.json` (global) | 0,75 |
| `gate` | `buildings.json` / `BuildingDefinition.Gate` | Gebäude ist ein Tor (Standard false) |
| `GateClosed` | `BuildingState` | Tor geschlossen (Standard false = offen) |
| `Position`, `Rotation`, Wegpunkte | `UnitState`, `MarketCartState` | kontinuierliche Position (`double`), Drehung in Grad, restliche Wegpunkte |

## Grenzfälle

- Ein Gebäude wird auf eine stehende Einheit gesetzt: Die Einheit rückt auf das nächste begehbare Feld (Regel 26). Die Bauprüfung blockiert nicht wegen Einheiten.
- Ein Tor schließt, während eigene Einheiten darin stehen: Sie werden wie in Regel 26 versetzt.
- Ziel auf einer anderen Insel ohne Schiff: Ablehnung des Befehls (`UnreachableTarget`), außer der Befehl geht über einen Transporter (DD-072).
- Sehr große Gruppen (64 Einheiten, Obergrenze pro Befehl): Ein Pfad für den Gruppenmittelpunkt, Einzelwege nur für die letzten Meter zur Formationsposition, damit das Pfadbudget reicht.

## Testfälle

- Gebäude blockieren; Fels und Fluss blockieren; Brücke ist begehbar.
- Diagonaler Weg über freies Gras ist eine gerade Linie ohne Treppen (nach Glättung zwei Wegpunkte).
- Ein Radius von 0,4 passt nicht diagonal zwischen zwei Gebäudeecken.
- Gleiche Eingaben ergeben gleiche Wege (Determinismus), auch nach Speichern und Laden.
- Unerreichbares Ziel liefert `null`.
- Offenes eigenes Tor ist für den Besitzer begehbar, für einen Feind nicht; geschlossenes Tor für niemanden.
- Pflaster wird gegenüber gleich langem Gras bevorzugt; Wald verlangsamt Einheiten auf 75 %.
- Nach der Ankunft einer Gruppe stehen keine zwei Einheiten auf demselben Punkt.
