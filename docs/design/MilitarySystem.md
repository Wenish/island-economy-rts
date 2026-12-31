# Landmilitär, Truppentransport und Eroberung (DD-071 bis DD-077)

## Ziel und Grundprinzipien

Das Landmilitär soll sich wie in Anno 1602 anfühlen: vier Einheiten, Burgen, die mit Waffen aus dem Lager ausbilden, Mauern und Tore, Heilen beim Arzt und Eroberung fremder Inseln. Die Steuerung ist dagegen modern und orientiert sich an Age of Empires II. Fünf Regeln gelten für alles, was folgt:

- **Militär kommt aus der Wirtschaft.**
  - Jede Einheit kostet Waffen aus dem Insellager (Schwerter, Musketen, Kanonen) und Taler.
  - Einheiten, Burgen und Türme kosten laufend Unterhalt, sichtbar in der eigenen Finanzzeile `Military`.
- **Klare Rollen (Konterkreis).**
  - Kavallerie schlägt Kanoniere, Musketiere schlagen Kavallerie, Kanoniere brechen Gebäude, Infanterie ist der günstige Allrounder.
  - Burgen bilden aus und heilen, schießen aber nicht (wie Anno). Türme verteidigen.
- **Erobern statt Ruinen bauen.**
  - Eine fremde Siedlung wechselt den Besitzer, wenn der Angreifer ihr Kontor ungestört einnimmt (Einnahme-Leiste). Verteidiger und Türme blockieren die Einnahme.
- **Bequemer Transport.**
  - Ein eigenes Truppentransportschiff. Rechtsklick genügt: Schiff und Truppen finden die Verladestelle selbst, Ausladen geht genauso.
- **Gleiche Regeln, berechenbar.**
  - Alles läuft über Befehle (`IGameCommand`) auf dem Host. Die KI nutzt dieselben Befehle.
  - Kein Zufall im Kampf: Schaden ist fest, Zielwahl nach festen Regeln, Gleichstand → kleinere ID.

## GDD-Bezug

- §4.5 Territory Conflict, §11.10 Military Buildings, §17 Military System, §18 Unit Control System, §20.7 Victory Conditions, §21.4 Military AI, §28.10 Navigation.
- Bewegung und Wegsuche: [LandNavigation.md](LandNavigation.md) (DD-074).
- Spieler-Wachturm und Gebäudekampf: [PirateSystem.md](PirateSystem.md) (DD-069), für den Turm teilweise ersetzt durch DD-076.
- Diplomatie: Feindschaft nur im Zustand `War` und gegen Piraten (DD-068, `DiplomacyRules.AreHostile`).

## Was Anno 1602 hatte und was wir übernehmen oder ändern

- **Übernommen:**
  - Infanterie, Kavallerie, Musketiere und Kanoniere mit Waffen als Ausbildungskosten.
  - Burg, Große Burg und Festung als Ausbildungsgebäude; Mauern, Tore und Palisaden.
  - Heilen beim Arzt; Truppen per Schiff transportieren und auf anderen Inseln anlanden.
  - Eroberung einer Insel mit allen Gebäuden.
  - Baukosten der Burgen und Mauern nach Anno-Vorbild.
- **Geändert:**
  - Eroberung durch Einnahme des Kontors mit Fortschrittsleiste statt „Kontor zerstören und eigenes auf die Ruine setzen“ (DD-073). Grund: verständlich, mit klarer Rückmeldung, und der Verteidiger kann eingreifen.
  - Eigenes Truppentransportschiff mit automatischem Verladen statt Ein- und Ausladen nur über Handelsschiffe (DD-072).
  - Freie Bewegung mit Radius, Formationen und AoE2-Steuerung (DD-074).
  - Wachturm auch im Inland und gegen Landeinheiten, mit Unterhaltsstaffel gegen Turm-Spam (DD-076).
  - Die KI verteidigt sich und greift ab Mittel im Krieg an (DD-133).

## Spielregeln (Startwerte, alle in `units.json` und `buildings.json`)

### Einheiten (DD-071)

| ID | Name | HP | Schaden | Abklingzeit s | Reichweite | Tempo Felder/s | Radius | Kosten | Unterhalt/min | Freischaltung | Plätze | Multiplikatoren |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| `infantry` | Infanterie | 100 | 10 | 1,0 | 1,2 | 1,6 | 0,2 | 3 Schwerter, 40 Taler | 5 | 200 Siedler | 1 | gegen Gebäude 0,5 |
| `cavalry` | Kavallerie | 90 | 12 | 1,0 | 1,2 | 2,6 | 0,28 | 3 Schwerter, 80 Taler | 8 | 200 Siedler | 2 | gegen Kanoniere 2,0, gegen Gebäude 0,5 |
| `musketeer` | Musketiere | 70 | 14 | 2,0 | 4,0 | 1,5 | 0,2 | 4 Musketen, 60 Taler | 10 | 400 Kaufleute | 1 | gegen Kavallerie 1,75, gegen Gebäude 0,5 |
| `cannoneer` | Kanoniere | 60 | 30 | 4,5 | 7,0 | 1,1 | 0,28 | 2 Kanonen, 100 Taler | 14 | 300 Kaufleute | 2 | gegen Einheiten 0,4, gegen Gebäude 3,0 |

- **Schaden** = Grundschaden × Multiplikator des Ziels (ohne Eintrag 1,0). Kein Zufall, keine Rüstung.
- **Reichweite** wird vom Mittelpunkt des Angreifers bis zum Rand des Ziels gemessen (Einheit: Mittelpunkt minus Radius; Gebäude: nächster Punkt des Footprints; Schiff: Mittelpunkt minus 0,5).
- **Sichtweite** für die automatische Zielwahl: 6 Felder, für Fernkämpfer max(6, Reichweite + 1).
- **Plätze** zählen auf Schiffen (Kavallerie und Kanoniere brauchen 2).
- **Obergrenze:** höchstens 99 Landeinheiten pro Spieler; Einheiten in Ausbildung und an Bord zählen mit.
- **Freischaltung** wie bei Gebäuden über Bewohner der jeweiligen Stufe (`unlock.tierId`, `unlock.minResidents`).
- Einheiten regenerieren nicht von selbst; geheilt wird nur beim Arzt oder in einer Burg.

### Darstellung (DD-152)

- Infanterie: Schwert und Helm, kein Schild. Kavallerie: Schwert, linke Hand am Zügel. Musketiere: Muskete. Kanoniere: Kanone mit Ladestock. Eingeborenen-Krieger: Speer und Schild.
- Beine, Hufe und Räder folgen der gelaufenen Strecke, der Standfuss bleibt am Boden. Pferd und Kanone neigen sich mit dem Hang.
- Der Angriff folgt der Abklingzeit: Der Hieb trifft mit dem Schaden, danach wird geladen oder neu ausgeholt. Das stimmt in der Pause, bei jedem Tempo und nach dem Laden.
- Reine Darstellung, ohne Wirkung auf Werte, Spielstand und Protokoll.

### Formation und Bewegung

- Formationen `block` (Standard) und `line`, Abstand 0,6 Felder. Nahkämpfer (Infanterie, Kavallerie) stehen vorne, Fernkämpfer (Musketiere, Kanoniere) hinten.
- Die Gruppe läuft mit dem Tempo der langsamsten Einheit. Separation über die Summe der Radien.
- Wald bremst auf 75 %, Wege nutzen ihr Tempo (DD-058). Details: [LandNavigation.md](LandNavigation.md).

### Burgen und Mauern

| ID | Name | Größe | Kosten | Unterhalt/min | Freischaltung | Einheiten pro Auftrag | s pro Einheit | HP |
|---|---|---|---|---|---|---|---|---|
| `castle` | Burg | 3×3 | 600 Taler, 3 Holz, 10 Ziegel, 4 Werkzeug | 55 | 200 Siedler | 3 | 60 | 600 |
| `large_castle` | Große Burg | 4×4 | 1300 Taler, 5 Holz, 18 Ziegel, 8 Werkzeug | 90 | 400 Kaufleute | 5 | 45 | 900 |
| `fortress` | Festung | 5×5 | 2500 Taler, 8 Holz, 25 Ziegel, 12 Werkzeug | 130 | 600 Aristokraten | 8 | 30 | 1400 |
| `wall` | Mauer | 1×1 | 18 Taler, 2 Ziegel | 0 | 200 Siedler | – | – | 200 |
| `gate` | Tor | 1×1 | 15 Taler, 3 Ziegel | 0 | 200 Siedler | – | – | 250 |
| `city_gate` | Stadttor | 3×2 | 25 Taler, 4 Ziegel | 0 | 200 Siedler | – | – | 400 |
| `palisade` | Palisade | 1×1 | 10 Taler, 2 Holz | 0 | 30 Siedler | – | – | 80 |
| `wooden_gate` | Holztor | 1×1 | 12 Taler, 2 Holz | 0 | 30 Siedler | – | – | 80 |

- Alle Burgen bilden alle freigeschalteten Einheiten aus; sie unterscheiden sich in Auftragsgröße, Tempo und Lebenspunkten.
- Burgen schießen nicht (wie Anno). Sie heilen (siehe Heilen) und sind angreifbar.
- Mauern, Tore und Palisaden brauchen keine Straße, werden im eigenen Gebiet gebaut und lassen sich wie Wege in einer Linie ziehen.
- **Am Ufer:** Mauern, Tore, Palisaden und der Wachturm dürfen auch auf Strandkacheln stehen (`beachAllowed`, DD-158), Burgen nicht. Am Inselrand stehen sie auf einem gemauerten Sockel bis zum Meeresgrund, Palisade und Holztor auf Holzpfählen (DD-159). Eine Mauer am Ufer verhindert, dass dort Truppen landen; ein offenes Tor lässt eigene und verbündete Truppen von Bord.
- **Rundum ummauerte Insel:** Schiffe, Kanoniere und andere Truppen schiessen eine Bresche: Die Ruine von Mauer, Tor und Palisade ist für alle begehbar ([LandNavigation.md](LandNavigation.md), Regel 3), auch Landungen sind dort möglich. Der Besitzer kann die Ruine abreissen und die Lücke neu zubauen (DD-159).
- **Tore:** offen (Standard) für Besitzer, Verbündete und deren Marktwagen; für Feinde wie Mauer. `setGateOpen` schließt das Tor für alle, auch für den Besitzer.
- **Tore über Wegen (DD-161):** Ein Tor darf auf eigenen Wegen stehen (Feldweg, Pflaster, Platz, Kai; keine Brücken, keine fremden Wege), und Wege dürfen durch eigene Tore gezogen, dort ersetzt und entfernt werden. Weg und Tor teilen sich das Feld, der Weg bleibt nach Abriss oder Zerstörung liegen. Karren, Träger und Arbeiter gehen durch offene Tore; ein geschlossenes Tor gehört zu keinem Wegenetz und sperrt auch sie. Beim Stadttor ist nur die mittlere Spalte der Durchgang (`Footprint.IsPassage`), die Seiten sind massiv und dürfen nicht auf Wegen stehen. Tore brauchen deshalb eine ungerade Breite, das prüft `ContentValidator`.
- Alle Militärbauten haben `Defense` (Lebenspunkte), sind reparierbar (`repairBuilding`, Taler und Ziegel bzw. Holz für Palisaden) und werden zerstört zur Ruine (wie DD-069).

### Wachturm (DD-076, ersetzt die Platzierung aus DD-069)

- Werte wie DD-069 (2×2, 600 Taler, 8 Holz, 12 Ziegel, 4 Werkzeug, 2 Kanonen, 300 HP, Reichweite 9, Schaden 16, Abklingzeit 2,5 s, ab 100 Siedlern).
- **In der Mauer:** Der Turm steht auf einer 2×2-Bastion in Mauerhöhe, an die Mauern von jeder Seite anschliessen (DD-158).
- **Neu:** Er darf auch im Inland stehen (nicht mehr nur küstennah) und schießt auch auf feindliche Landeinheiten.
- **Zielwahl:** zuerst die feindliche Einheit oder das Schiff, das zuletzt ein eigenes Gebäude oder eine eigene Einheit im eigenen Gebiet angegriffen hat und in Reichweite ist, sonst das nächste feindliche Ziel; Gleichstand → kleinere ID.
- **Unterhaltsstaffel gegen Turm-Spam:** Bis 8 eigene Wachtürme gilt der normale Unterhalt. Jeder weitere Turm erhöht den Unterhalt **aller** eigenen Türme um 10 % (Faktor 1 + 0,1 × (Anzahl − 8)). Baustellen und Ruinen zählen nicht.

### Ausbildung

- Befehl `trainUnits(buildingId, unitTypeId, count)`: nur an eigener, fertiger Burg; `count` 1 bis „Einheiten pro Auftrag“ des Gebäudes.
- Geprüft wird: Einheit freigeschaltet, 99er-Grenze (inklusive Warteschlange), Waffen im Lager der Insel der Burg und Taler für **alle** Einheiten des Auftrags. Die Kosten werden beim Annehmen sofort abgezogen.
- Jede Burg hat eine Warteschlange mit höchstens 5 Aufträgen; abgearbeitet wird der Reihe nach, Einheit für Einheit mit der Ausbildungszeit des Gebäudes.
- Eine fertige Einheit erscheint auf dem nächsten begehbaren Feld vor der Burg (Ereignis `UnitTrained`).
- `cancelTraining(buildingId, queueIndex)` bricht einen Auftrag ab und erstattet Waffen und Taler der noch nicht fertigen Einheiten vollständig (Waffen nur, soweit Platz im Lager ist).
- Geht die Burg verloren (zerstört, erobert), verfallen die Aufträge ohne Erstattung.

### Heilen

- Befehl `healUnits(unitIds, buildingId)`: Einheiten laufen zu einem eigenen, fertigen Arzt (`doctor`) oder einer eigenen Burg und betreten ihn. Rechtsklick auf das Gebäude mit verwundeten Einheiten löst ihn ebenfalls aus.
- Im Gebäude sind die Einheiten unsichtbar, nicht angreifbar und ihr Unterhalt ruht.
- Sie heilen 4 % ihrer maximalen HP pro Sekunde und treten bei voller Gesundheit am Gebäude wieder aus.
- Höchstens 8 Einheiten pro Gebäude; weitere warten davor.
- Wird das Gebäude zerstört oder erobert, treten die Einheiten sofort aus (beim Verlust an einen Feind bleiben sie im Besitz ihres Spielers).

### Entlassen

- Befehl `dismissUnits(unitIds)`: Die Einheiten verschwinden sofort.
- Steht eine Einheit im Gebiet einer eigenen Siedlung, gehen 50 % ihrer Waffenkosten (abgerundet) ins Lager dieser Insel zurück, soweit Platz ist. Taler gibt es nicht zurück.

### Kampf

- **Feindschaft:** `DiplomacyRules.AreHostile` (Krieg zwischen Spielern; Piraten gegen Spieler). Im Frieden, mit Handelspakt, im Bündnis und im Friedensmodus gibt es keinen Kampf zwischen Spielern.
- **Ziele für Einheiten:**
  - feindliche Landeinheiten,
  - angreifbare Gebäude: alle mit `Defense` (Wachtürme, Burgen, Mauern, Tore, Palisaden, Piratenkontor und Piratentürme). Spieler-Kontore, Wohnhäuser und Betriebe sind nicht angreifbar; eine Siedlung wird über die Einnahme gewonnen;
  - feindliche Schiffe in Reichweite, nur durch Musketiere und Kanoniere.
- **Schiffsangriff per Befehl (DD-077):** `attackShipUnits(unitIds, shipId)`, im Client Rechtsklick auf ein feindliches Schiff. Abgelehnt, wenn das Schiff fehlt oder gesunken ist (`NotFound`), nicht feindlich ist (`DiplomacyRules.CanAttackShip`) oder keine gewählte Einheit `canAttackShips` hat (`InvalidTarget`).
  - Musketiere und Kanoniere laufen zum **Uferpunkt** (`LandCombatRules.ShorePoint`: nächstes begehbares Feld ihrer Landfläche zum Schiff, Suchradius 24 Felder) und folgen dem Schiff entlang der Küste: Neuplanung, sobald es sich mehr als 1,5 Felder bewegt hat; wartende Einheiten prüfen alle 5 Ticks. Ist kein Uferpunkt in Reichweite, warten sie an der nächsten Küstenstelle.
  - Das befohlene Ziel bleibt auch außer Reichweite bestehen (nur automatische Schiffsziele fallen dann weg); versenkt oder nicht mehr feindlich → Befehl endet.
  - Nahkämpfer in der Auswahl laufen zum Uferpunkt mit, feuern aber nicht. Gewählte eigene Schiffe greifen dasselbe Ziel an (`attackShip`).
- **Schiffe und Türme gegen Einheiten:** Bewaffnete Schiffe beschießen feindliche Einheiten in Reichweite (Schaden pro Salve wie gegen Schiffe × `shipVsUnitMultiplier` 0,5, weil Breitseiten an Land schlecht treffen). Wachtürme treffen Einheiten mit vollem Schaden.
- **Kanonenkugeln (DD-156, `CannonballRules`, `CannonballSystem`):** Kanoniere, Schiffe, Wachtürme und Piratentürme machen den Schaden erst, wo die Kugel einschlägt. Musketen und Nahkampf treffen sofort. Werte in `units.json`, Block `cannonball`.
  - **Flug:** 10 Felder pro Sekunde, mindestens 0,25 s. Der Einschlagpunkt steht beim Abfeuern fest.
  - **Vorhalten:** Der Schütze zielt dorthin, wo das Ziel bei gleicher Richtung und gleichem Tempo sein wird. Wegpunkte und Befehle kennt er nicht. Wer abdreht oder anhält, kann ausweichen.
  - **Flächenschaden:** bis 0,1 Felder vom Rand des Ziels voll, dann linear weniger bis 15 % bei 0,5 Feldern, dahinter nichts. Mindestens 1 Schaden. Er trifft nur Feinde.
  - **Schiffe** werden an ihrem Rumpf getroffen (`hullLength`, `hullBeam` in `ships.json`), nicht an einem Kreis um die Mitte.
  - **Salve:** Kugeln = halbe Kanonenzahl, aufgerundet, höchstens 4. Sie teilen sich den Schaden der Salve, starten je 2 Ticks versetzt und streuen fest um höchstens 0,35 Felder, ohne Zufall.
  - **Gebäude** nehmen nur beim direkten Treffer Schaden. Feinde daneben bekommen Splitter ab.
  - **Feindschaft** zählt beim Einschlag: Nach Friedensschluss oder weisser Flagge richtet die Kugel nichts mehr an. Stirbt der Schütze, fliegt sie weiter.
  - **Balance** (300 Taler je Seite, 20 s): 3 Kanoniere gegen 5 Musketiere machen 606 zu 630 Schaden an einem dichten Infanterieblock, 276 zu 630 an lockerer Infanterie und 485 zu 1125 an Kavallerie.
- **Verhalten nach Befehl:**
  - **Bewegen** (`moveUnits`): läuft zum Ziel und ignoriert Feinde unterwegs (AoE2), in jeder Haltung.
  - **Angriffsbewegung** (`attackMoveUnits`): greift unterwegs an, was in Sichtweite kommt, und läuft danach weiter.
  - **Angreifen** (`attackUnit`, `attackBuilding`): verfolgt das Ziel in jeder Haltung, bis es fällt oder unerreichbar wird.
  - **Halten** (`holdUnits`): bricht alles ab und wechselt auf „Stand ground“.
  - **Patrouille** (`patrolUnits`): pendelt zwischen den Punkten mit Angriffsbewegung.
  - **Stopp** (`stopUnits`): bricht alles ab, die Haltung bleibt.
- **Haltungen (DD-154, `setUnitStance`)** gelten im Leerlauf, bei Angriffsbewegung und Patrouille und bleiben bei jedem anderen Befehl bestehen:
  - **Aggressive** (`Normal`, Standard): greift an, was sie sieht, verfolgt in Sichtweite und bleibt stehen, wo der Kampf endet.
  - **Defensive:** wie Aggressive, im Leerlauf aber höchstens `idleChaseDistance` (8 Felder) vom Posten. Sie kehrt zurück, wenn kein Ziel mehr da ist, und kämpft auch auf dem Rückweg (`UnitOrderKind.Return`). Eingeborenen-Krieger haben diese Haltung.
  - **Stand ground** (`Hold`): kämpft nur in Reichweite und verfolgt nie.
  - **No attack** (`Passive`): greift nur auf Befehl an.
- **Automatische Zielwahl (DD-154):**
  - Einheiten vor Schiffen vor Gebäuden. Kanoniere bevorzugen Gebäude in Reichweite.
  - Unter Einheiten zählt der Abstand: 1 Feld Vorteil für den, der mich zuletzt traf, für Nahkämpfer 0,5 Felder Nachteil je Nahkämpfer, der das Ziel schon angreift. Gleichstand → kleinere ID.
  - Fällt das Ziel, wählt die Einheit im selben Tick das nächste. Sonst sucht sie alle 5 Ticks.
  - Ein automatisches Ziel ausser Reichweite wechselt, wenn ein anderes in Reichweite ist, mindestens 1,5 Felder besser liegt oder die Einheit 0,5 s feststeckt. Wer ein Gebäude angreift, wendet sich auftauchenden Einheiten zu.
  - Ohne Ziel in Sicht geht sie gegen den, der sie oder einen Kameraden in 5 Feldern Umkreis in den letzten 5 s traf.
  - Ziele ausser Reichweite müssen auf derselben Landfläche stehen. Ein Ziel ohne Weg bleibt 3 s aussen vor, dann kommt z. B. die Mauer davor dran.
  - Mauern, Tore und Palisaden greift sonst niemand von selbst an, nur auf Befehl (DD-159).
- Kämpfende Einheiten werden von laufenden nicht weggeschoben.
- **Schiffe (DD-155, `ShipPursuitRules`):**
  - Kriegsschiffe mit Kanonen verfolgen feindliche Schiffe in Sicht (`sight`, 12 Felder) von selbst: im Leerlauf, auf Patrouille und bei der **Angriffsbewegung** (`attackMoveShips`). Danach geht der Befehl samt Warteschlange weiter. Bei „Bewegen“ feuern sie nur im Vorbeifahren.
  - **Haltungen** (`setShipStance`): Kriegsschiffe haben alle vier und starten auf „Defensive“, im Leerlauf also höchstens `idleChaseDistance` (16 Felder) vom Posten und danach zurück. Auf Patrouille und Angriffsbewegung gilt die Grenze nicht, wie an Land. Bewaffnete Handelsschiffe haben nur „Stand ground“ (Standard) und „No attack“.
  - **No attack** feuert nur auf das Ziel eines laufenden Angriffsbefehls.
  - **Zielwahl:** das nächste Schiff. Ein Ziel ausser Reichweite wechselt, wenn ein anderes mindestens 1,5 Felder näher liegt. Sinkt es, kommt im selben Tick das nächste dran.
  - **Hilfe:** Eigene Schiffe in 8 Feldern Umkreis, die ein Schiff in den letzten 5 s traf, werden auch ausserhalb der Sicht verteidigt.
  - **Nie von selbst verfolgen:** Handelsschiffe, Schiffe auf einer Handelsroute, angelegte Schiffe, Schiffe mit Truppen an Bord oder beim Ein- und Ausladen und solche, die auf eine Reparatur warten.
  - Gebäude und Landeinheiten beschiessen Schiffe nur in Reichweite, sie steuern sie nie von selbst an.
- Bei 0 HP stirbt die Einheit (Ereignis `UnitKilled`); Gebäude werden zur Ruine (DD-069).
- Piratengebäude bleiben nur zerstörbar, nicht einnehmbar.

### Truppentransport (DD-072)

- **Neues Schiff `troop_transport`** (Truppentransporter): kleine Werft, ab 200 Siedlern, 1 Laderaum × 50 t, 12 Truppenplätze, 100 HP, Tempo 3,15, keine Kanonen, Unterhalt 15, Bau 1200 Taler, 25 Holz, 10 Werkzeug, 7 Stoffe, 60 s.
- **Truppenplätze** (`unitCapacity`): Truppentransporter 12, kleines Kriegsschiff 4, großes Kriegsschiff 8, Handelsschiffe und Piratenschiffe 0.
- **Einsteigen** (`embarkUnits(unitIds, shipId)`, auch Rechtsklick mit Einheiten auf das eigene Schiff):
  - Gesucht wird eine **Verladestelle**: ein schiffbares Wasserfeld, dessen Nachbar begehbares Land in der Landkomponente der Einheiten ist, im Umkreis von 40 Feldern um den Schwerpunkt der Einheiten.
  - Bewertung = Fahrzeit des Schiffs + größte Laufzeit der Einheiten (Luftlinie); eine Stelle höchstens 2 Felder vom Steg eines eigenen Kontors bekommt −30 % (Faktor 0,7, `EmbarkPlanner.OwnHarbourFactor`). Gleichstand → kleinerer Feldindex. Liegt das Schiff schon innerhalb von 2,5 Feldern um eine Verladestelle, bleibt es dort.
  - Das Schiff fährt selbst hin, die Einheiten laufen zum Landfeld daneben.
  - Liegt das Schiff innerhalb von 2,5 Feldern um die Verladestelle, steigt eine Einheit ein, die innerhalb von 1,5 Feldern um das Schiff läuft oder ihren Sammelplatz erreicht hat und höchstens **4 Felder** vom Schiff steht (größere Gruppen verteilen sich über mehrere Felder). Bis zu 4 Einheiten pro Sekunde, nach aufsteigender ID.
  - Einheiten auf einer anderen Insel als die Gruppe werden mit einer Meldung ausgelassen.
  - Ist das Schiff voll, bleiben die übrigen Einheiten mit der Meldung `EmbarkShipFull` stehen.
  - Ablehnung: fremdes Schiff, Schiff ohne Truppenplätze, keine Verladestelle erreichbar.
- **Ausladen** (`disembarkUnits(shipId, target, unitIds?)`, auch Rechtsklick auf Land mit gewähltem Transporter):
  - Ziel ist ein Landfeld. Das Schiff fährt zur Anlandestelle, die dem Ziel am nächsten liegt (dieselbe Definition wie Verladestelle, Komponente des Ziels).
  - Die Einheiten steigen auf das Landfeld daneben aus und laufen dann in Formation zum Ziel.
  - Ohne `unitIds` steigen alle aus („Alle ausladen“). Unerreichbares Ziel → Ablehnung.
- An Bord sind Einheiten unsichtbar und nicht angreifbar; ihr Unterhalt läuft weiter.
- **Sinkt ein Schiff mit Truppen an Bord, gehen die Truppen verloren** (je Einheit `UnitKilled`).

### Eroberung (DD-073)

- Nur zwischen Spielern im Zustand `War`, nicht im Friedensmodus, nie bei Piraten.
- **Fortschritt** 0–100 pro fremdem Kontor (`ConquestSystem`).
- **Füllen:** Eigene Landeinheiten im Umkreis von 4 Feldern um das Kontor-Footprint füllen den Fortschritt um (1,0 + 0,5 × (n − 1)) pro Sekunde, höchstens 4 pro Sekunde. Mehrere Angreifer verschiedener Spieler: Es zählt nur der Spieler mit den meisten Einheiten im Umkreis (Gleichstand → kleinere Spieler-ID); wechselt er, beginnt der Fortschritt bei 0.
- **Blockiert**, solange
  - eine Landeinheit des Verteidigers oder eines Verbündeten im Umkreis von 6 Feldern steht, oder
  - ein intakter Wachturm, eine Burg oder Festung des Verteidigers innerhalb von 12 Feldern um das Kontor steht.
- Blockiert oder ohne Angreifer fällt der Fortschritt um 2 pro Sekunde.
- **Status** (`ConquestRules.Status` → `CaptureBlock`, im Client als Text an der Einnahme-Leiste): `None` (füllt), `NotAtWar`, `PeacefulMode`, `DefendersNearby`, `DefenseBuildingNearby`, `NoAttackers` und `NotCapturable` (Piratenkontore und Kontore ohne Spieler-Besitzer: nur zerstörbar, nie einnehmbar).
- **Bei 100:** Die ganze Siedlung wechselt den Besitzer: alle Gebäude mit dieser `SettlementId` (auch Baustellen und Ruinen), Bewohner, Insellager, Marktplätze, Marktwagen und Handelsangebote. Laufende Ausbildungsaufträge verfallen. Feindliche Einheiten auf der Insel bleiben bestehen und im Besitz ihres Spielers. Ereignisse `SettlementConquered` (Eroberer) und `SettlementLost` (Verlierer).
- **Niederlage:** Ein Spieler ohne Siedlung, ohne Schiff und ohne Landeinheit ist besiegt (`PlayerDefeated`). Die Siegbedingung „Military Victory“ (§20.7) gilt, wenn alle Gegner besiegt sind.
- **Punktzahl:** +50 Punkte pro eroberter Siedlung (Komponente „Siege“ in `ScoreRules`).

### Triumphbogen (DD-077)

- `triumphal_arch`: 1×3, 1000 Taler, 20 Ziegel, 5 Werkzeug, kein Unterhalt, keine Arbeiter; Baumenü-Kategorie wie das Denkmal. Datengetrieben über `requiresTriumphCredit` und `siegePoints` (100) in `buildings.json`.
- **Anspruch:** Jede Eroberung zählt in `PlayerState.ConqueredFrom` (Opfer → Anzahl). Wird ein Spieler besiegt (`PlayerDefeated`), erhält jeder Spieler, der mindestens eine Siedlung von ihm erobert hat, +1 `TriumphalArchCredits` und die Meldung `TriumphalArchUnlocked`.
- **Limit:** Besitz (fertige Bögen, Baustellen, Bögen im selben Bau-Batch) darf die Ansprüche nicht übersteigen; ohne Anspruch `NotUnlocked`, sonst `LimitReached`. Ein abgerissener Bogen darf neu gebaut werden. Das Baumenü zeigt „Defeat an opponent to unlock (x/y)“.
- **Wirkung:** +100 Punkte je fertigem Bogen in der Komponente „Siege“, sonst Zierde.

### Finanzen

- Neue Zeile `Military` in der Finanzübersicht: Unterhalt der Landeinheiten (außer beim Heilen), der Burgen und der Wachtürme inklusive Staffel. Der Unterhalt der Kriegsschiffe bleibt in der Schiffszeile.

### KI (DD-133, Verteidigung und Angriff)

- Auslöser: Krieg oder Bedrohung (feindliche Einheiten oder Truppentransporter innerhalb von 20 Feldern um eigene Inseln) **und** vorhandene Waffen oder Geld, um Schwerter zu kaufen.
- Die mittlere KI baut dann eine Burg auf der Heimatinsel, bildet eine Garnison aus (Ziel: 4 + 1 je 150 Einwohner, höchstens 16) und kauft Schwerter beim Händler, wenn sie keine eigene Produktion hat.
- Sie schickt die Garnison gegen Belagerer an ihren Kontoren und Verwundete unter 40 % HP zum Heilen.
- Ab Mittel greift sie im Krieg selbst an (`Ai/MediumAi.Offense.cs`). Die Werte je Stufe stehen in `ai_difficulties.json`.
  - **Phasen:** Sammeln, Einschiffen, Landen, Belagern, Rückzug. Der Zustand liegt in `AiState.Memory`.
  - **Ziel:** ein gegnerisches Kontor nach Entfernung und Verteidigung. Die Heimatinsel eines Gegners greifen nur Schwer und Unschlagbar an.
  - **Truppe:** 6 / 9 / 12 Einheiten zusätzlich zur Garnison. Unschlagbar wählt die Einheiten nach dem Konterkreis.
  - **Weg:** über Land auf derselben Insel, sonst mit einem `troop_transport`.
  - **Belagerung:** zuerst blockierende Türme und Burgen, dann das Kontor.
  - **Rückzug:** unter 40 % der Truppe, nach 6 Minuten Belagerung, bei Frieden oder nach der Eroberung.
  - **Warnung:** `AiInvasionLaunched` meldet dem Angegriffenen den Aufbruch.
  - **Kriegsschiffe:** Schwer eines, Unschlagbar zwei. Sie begleiten den Transporter, greifen feindliche Schiffe an und patrouillieren sonst vor der Heimat.
  - **Krieg um Land:** Schwer und Unschlagbar ab 60 Spielminuten bei voller Heimatinsel, ohne freie Insel in Reichweite und mit mindestens 1,3-facher Stärke. Menschen bekommen zuerst ein Ultimatum.
- Umsetzung (`Ai/MediumAi.Military.cs`, `ManageMilitary` bei jeder KI-Entscheidung, alle 10 s, im Friedensmodus nie):
  - **Alarm** hält 180 s nach dem letzten Auslöser: Krieg mit irgendeinem Spieler, feindliche Landeinheiten auf einer eigenen Insel oder höchstens 20 Felder um ein eigenes Kontor, feindliche Schiffe mit Truppen an Bord in diesem Umkreis, fremder Einnahme-Fortschritt an einem eigenen Kontor.
  - Bei Alarm: Burg über den normalen Bauweg (Freischaltung und Geld vorausgesetzt), immer nur ein `trainUnits`-Auftrag gleichzeitig, Infanterie und – sobald freigeschaltet und bewaffnet – abwechselnd Musketiere. Fehlen Schwerter und eine eigene Schwertschmiede, kauft das Hauptschiff bis zu 5 Einheiten Schwerter je Fahrt beim Händler.
  - Immer, wenn Einheiten da sind: Verwundete unter 40 % → `healUnits` zum nächsten eigenen Arzt oder zur Burg der Insel; die Garnison der bedrohten Insel → `attackMoveUnits` zum Feind, der dem Kontor am nächsten steht (nicht erneut, solange sie schon unterwegs ist oder kämpft); untätige Einheiten ohne Bedrohung, die mehr als 6 Felder von der Burg entfernt stehen, kehren neben die Burg zurück.
  - Große Burg und Festung baut die KI noch nicht.
- **Bresche (DD-159):** Gibt es keinen Landeplatz, wartet der Transporter, und die Kriegsschiffe zerstören der Reihe nach die Mauerstücke auf dem Weg mit den wenigsten Mauern zum Kontor. Türme in der Nähe zählen dabei als Nachteil. Ohne bewaffnetes Kriegsschiff wird das Ziel gemieden oder der Angriff abgebrochen, das betrifft Mittel, weil diese Stufe keine Kriegsschiffe hat. An Land bricht die KI ein sperrendes Tor auf. Grenze: Ringmauern im Inselinneren, die Schiffe nicht erreichen, umgeht sie nicht.

## Steuerung (Client, AoE2-Stil)

- Linksklick wählt aus, Rahmen wählt mehrere (Einheiten und Schiffe gemischt), Doppelklick wählt alle sichtbaren Einheiten gleichen Typs, Shift ergänzt, Strg + Zahl legt Kontrollgruppen an.
- **Kontext-Rechtsklick:** Boden → Bewegen; feindliche Einheit → `attackUnit`; feindliches Schiff (Auswahl mit Musketieren oder Kanonieren) → `attackShipUnits`; angreifbares feindliches Gebäude → `attackBuildingUnits` (gewählte Schiffe beschießen es mit); eigener Transporter oder Kriegsschiff → Einsteigen; eigener Arzt oder eigene Burg mit Verwundeten → Heilen (nur die Verwundeten); feindliches Spieler-Kontor im Krieg → hinlaufen und einnehmen; mit gewähltem beladenem Transporter auf Land → Ausladen. Gemischte Auswahl: Wasserklick = Schiffsbefehl, Landklick = Einheiten laufen, beladene Transporter laden aus. Shift hängt den Befehl an (höchstens 16 Befehle).
- **Tasten:** **V** Angriffsbewegung (danach Links- oder Rechtsklick aufs Ziel; Shift bleibt im Modus, Esc bricht ab), **U** Stopp, **H** anhalten und „Stand ground“, alle drei auch für Schiffe, **O** Formation wechseln (`block`/`line`). A/S/F gehören zur Kamera (WASD) und zum Fokus, Z/Y kollidiert auf QWERTZ mit der Diplomatie (Y).
- **V bei gemischter Auswahl:** Ein Landklick gilt den Einheiten, ein Wasserklick den Schiffen.
- **Alt + Rechtsklick:** Patrouille zwischen Standort und Ziel.
- **Minimap und große Karte (DD-077):** Rechtsklick befehligt die ganze Auswahl wie ein Bodenklick in der Welt (`SelectionTool.OrderAtWorld`): Einheiten laufen (Angriffsbewegung im V-Modus), Schiffe fahren auf Wasser, beladene Transporter laden auf Land aus; Shift hängt an, Alt patrouilliert.
- **Rechtsklick ziehen:** legt Breite und Blickrichtung der Formation fest (die gezogene Linie ist die vordere Reihe; Vorschau auf Geländehöhe).
- **Anzeige:** Lebensbalken über Einheiten, Schiffen und beschädigten Gebäuden; Einnahme-Leiste über belagerten Kontoren; Auswahlringe und Zielmarker auf Geländehöhe; Cursor zeigt die Rechtsklick-Aktion.
- **Fenster:** Einheitenfenster (Typ, HP, Formation, Haltung, Befehle, Entlassen), Haltung und Angriffsbewegung auch im Schiffsfenster, Burgfenster (Ausbildung mit Warteschlange), Schiffsfenster mit Truppenplätzen und „Alle ausladen“; Baumenü-Kategorie Militär mit Ziehen von Mauern und Toren.

## Technische Umsetzung

- Inhalte: neue Datei `Content/Data/units.json`; `buildings.json` (Burgen, Mauern, Tore, Palisaden, Wachturm ohne `requiresCoast`); `ships.json` (`troop_transport`, `unitCapacity`). Validator und Tests erweitern.
- Definitionen: `UnitDefinition`; `BuildingDefinition.TrainsUnits`, `UnitsPerOrder`, `TrainSecondsPerUnit`, `Gate`, `Heals`; `ShipDefinition.UnitCapacity`.
- Zustand: `GameState.Units` (nach ID sortiert, `UnitState` mit Position, Rotation, HP, Befehlen, Formation, `InsideBuildingId`, `EmbarkedShipId`); `BuildingState` mit Ausbildungs-Warteschlange und `GateClosed`; `ShipState.EmbarkedUnitIds`; Einnahme-Fortschritt pro Kontor.
- Systeme (nach dem Seekampf in `SystemPipeline`, in dieser Reihenfolge): `LandCombatSystem` (**Kampf vor Bewegung**: markiert Einheiten, die ihr Ziel in Reichweite haben, als `Engaged`, sie bleiben stehen und kämpfen), `UnitMovementSystem`, `TrainingSystem`, `HealingSystem`, `EmbarkSystem`, `ConquestSystem` (einmal pro Sekunde).
- Befehle: `moveUnits`, `attackMoveUnits`, `attackUnit`, `attackBuilding` (auch für Einheiten), `stopUnits`, `holdUnits`, `setUnitStance`, `attackMoveShips`, `setShipStance`, `patrolUnits`, `setFormation`, `trainUnits`, `cancelTraining`, `healUnits`, `dismissUnits`, `setGateOpen`, `embarkUnits`, `disembarkUnits`; Entwicklerbefehl `dev.spawnUnits`. Besitz und Krieg prüft der Host, höchstens 64 Einheiten pro Befehl.
- Neue `SimEventType`-Werte nur ans Ende anhängen: `UnitTrained`, `UnitAttacked`, `UnitKilled`, `EmbarkShipFull`, `SettlementConquered`, `SettlementLost`, `PlayerDefeated`.
- Versionen: Spielstand-Format 14 → 15, Protokoll 18 → 19 (einmal für das ganze Paket). Neue Felder mit `JsonIgnore(WhenWritingDefault)`, alte Spielstände laden ohne Einheiten. DD-077: Spielstand-Format 16, Protokoll 20 (`attackShipUnits`, `ConqueredFrom`, `TriumphalArchCredits`, `TriumphalArchUnlocked`). DD-154 und DD-155: Spielstand-Format 21, Protokoll 42 (Haltungen, Posten, letzter Angreifer, neue Befehlsarten; ältere Spielstände laden, ihre Eingeborenen-Krieger werden „Defensive“). DD-156: Spielstand-Format 22, Protokoll 43 (`GameState.Cannonballs`, `UnitState.Speed`, Ereignis `CannonFired`; ältere Spielstände laden ohne fliegende Kugeln).
- Arbeitspakete und Stand: `.claude/handoffs/2026-12-21-land-military.md`.

## Grenzfälle

- Burg wird erobert, während Einheiten darin heilen: Sie treten aus und bleiben beim alten Besitzer.
- Transporter wird während des Einsteigens versenkt: Wer schon an Bord ist, stirbt; die übrigen bleiben an Land stehen.
- Einheiten an Bord eines Schiffs, das verkauft werden soll: Verkauf wird abgelehnt, solange Truppen an Bord sind.
- Spielstand mit Kugeln in der Luft: Sie werden mitgespeichert und schlagen nach dem Laden im selben Tick ein.
- Friedensschluss während einer Einnahme: Der Fortschritt fällt wie bei Blockade.
- Kontor einer Siedlung, deren Spieler gerade besiegt wird: Gebäude gehen an den Eroberer; andere Siedlungen des Besiegten bleiben bestehen, bis auch sie fallen.

## Testfälle

- Konterkreis: Kavallerie schlägt gleich teure Kanoniere, Musketiere schlagen Kavallerie; Kanoniere zerstören einen Turm schneller als Infanterie.
- Wachturm tötet Einheiten; Schiff trifft Einheit am Strand; im Frieden und im Friedensmodus kein Kampf.
- Ausbildung zieht Waffen und Taler ab; Ablehnung ohne Waffen, ohne Freischaltung und über 99 Einheiten; Abbruch erstattet.
- Heilen beim Arzt bis volle HP, Unterhalt ruht; Entlassen gibt 50 % der Waffen zurück.
- Tor offen für Eigene, zu für Feinde; geschlossen für alle.
- Transporter nicht am Ufer fährt selbst zur Verladestelle; voller Transporter meldet `EmbarkShipFull`; Ausladen auf anderer Insel bringt die Truppen zum Ziel; Truppen sterben mit dem Schiff.
- Einnahme klappt im Krieg; blockiert durch Verteidiger oder Turm; Fortschritt fällt; vollständige Übergabe; Niederlage ohne Siedlung, Schiff und Einheit.
- Nach einem Kill nimmt die Einheit sofort das nächste Ziel und bleibt am Ende stehen; „Defensive“ kehrt erst nach dem Kampf zurück; in der Schlacht läuft niemand von sichtbaren Feinden weg.
- Kriegsschiff verfolgt, versenkt, nimmt das nächste Ziel und kehrt zum Posten zurück; Patrouille und Warteschlange bleiben erhalten; Handels-, Routen-, angelegte und beladene Schiffe verfolgen nie.
- Kanonenkugel: kein Schaden vor dem Einschlag, voller Schaden an stehenden und geradeaus laufenden Zielen, Fehlschuss nach dem Abdrehen, Abfall nach aussen, keine Treffer auf Eigene, Verbündete und Neutrale.
- KI baut im Krieg Burg und Garnison und schickt sie gegen Belagerer.
- Fortsetzung nach Speichern und Laden mitten in Ausbildung, Einsteigen und Einnahme.
