# Anno 1602 – Funktionsumfang und Umsetzungsstand

Diese Übersicht listet alles, was ein Endlosspiel in Anno 1602 bietet, und zeigt für jeden Punkt, ob und wie das Rework ihn umsetzt. Bewusste Abweichungen von Anno 1602 sind als eigener Status festgehalten.

Stand: 24.12.2026, Code mit Wirtschaftspaket DD-055 bis DD-064, Piraten (DD-069, DD-070) und Landmilitär (DD-071 bis DD-076: Einheiten, Burgen, Mauern, Truppentransport, Eroberung, freie Landnavigation), Eingeborene (DD-083: Dörfer mit Wirtschaft, Tauschhandel, Freundschaft, Krieg pro Stamm, Fluch, Umsiedlung, Marktwagen-Routen, Client-Fenster) und neue Client-Oberfläche nach dem Penpot-Entwurf (DD-084 bis DD-087: Menü, Lobby, HUD, Baumenü, Auswahlfenster, Fenster und Overlays). Gebäudekosten und Bauflächen im Detail stehen in [Anno1602.md](Anno1602.md). Die Regeln des Reworks stehen im [GDD](../GameDesignDocument.md) und in den [Design-Entscheidungen](../DesignDecisions.md).

## Lesehilfe

| Status | Bedeutung |
|---|---|
| `umgesetzt` | Im Spiel vorhanden und funktioniert im Kern wie in Anno 1602. |
| `teilweise` | Im Spiel vorhanden, aber Teile fehlen. Die Spalte „So hier“ nennt, was fehlt. |
| `bewusst anders` | Absichtlich anders als in Anno 1602, durch eine Design-Entscheidung (DD) oder ein Projektdokument belegt. „So hier“ nennt den Unterschied und den Grund. |
| `abweichend` | Anders als in Anno 1602, aber noch nicht als Entscheidung festgehalten. Muss geklärt werden: entweder als DD bestätigen (dann `bewusst anders`) oder an Anno 1602 angleichen. |
| `geplant` | Im GDD vorgesehen, aber noch kein Code. |
| `offen` | Weder im GDD vorgesehen noch umgesetzt. Ob es kommt, ist nicht entschieden. |
| `weggelassen` | Bewusst nicht vorgesehen. |

Spalten: **Anno 1602** beschreibt das Original (Basisspiel, Erweiterung „Neue Inseln, neue Abenteuer“ ist mit **[NINA]** markiert). **So hier** beschreibt den aktuellen Stand im Rework. **Verweis** nennt DD, GDD-Abschnitt oder Code.

## Pflege

- Wer ein Feature umsetzt, erweitert oder entfernt, aktualisiert die passende Zeile im selben Commit oder direkt danach: Status, „So hier“ und Verweis. Fehlt die Zeile, wird sie ergänzt.
- Wer eine Design-Entscheidung festhält, die ein Anno-1602-Feature betrifft, prüft die Zeile. Weicht das Rework absichtlich ab, wird sie `bewusst anders` mit einem Satz zum Unterschied, dem Grund und der DD-Nummer.
- Eine Abweichung wird nie stillschweigend als `umgesetzt` geführt.
- „Wie in Anno 1602“ beschlossen, aber noch ohne Code, heißt `geplant`.
- Neue Features, die Anno 1602 gar nicht hat, kommen in die Tabelle [Neu im Rework](#neu-im-rework): beim Beschluss als `geplant`, mit dem Code als `umgesetzt` oder `teilweise`. So bleibt auch für Erweiterungen eine vollständige Übersicht.
- Die Regel steht auch in `CLAUDE.md` und in den Skills `sim-feature`, `game-content`, `godot-client` und `design-decision`.
- Den Zeitstempel oben bei jeder größeren Aktualisierung anpassen.

## Überblick

| Bereich | Stand |
|---|---|
| [1. Spielstart und Endlosspiel](#1-spielstart-und-endlosspiel) | Endlosspiel spielbar, Lobby umfangreicher als in Anno, keine Schwierigkeitsstufen außer „Mittel“; Punktzahl und Bestenliste wie Anno |
| [2. Welt und Inseln](#2-welt-und-inseln) | Generator mit Größen und Formen nach Anno, Flüsse (Wassermühle), endliche Eisenberge und Gold, grüner und brauner Boden, Wild im Wald, Klimamodus Nord/Süd, zufällig oder fair |
| [3. Erkundung, Besiedlung, Territorium](#3-erkundung-besiedlung-territorium) | Kern umgesetzt, Kontor-Ausbau (mit Handelsplätzen) und -Abriss; Eroberung als Kontor-Einnahme mit Landeinheiten (DD-073) |
| [4. Bevölkerung](#4-bevölkerung) | Alle 5 Stufen wie Anno mit Aufstieg, Abstieg, Auswanderung und Verfall, Baumaterial-Sperre, Feuerwehr und Arzt; Galgen fehlt |
| [5. Waren und Produktion](#5-waren-und-produktion) | 23 Waren, alle Produktionsketten von Anno 1602 mit Wassermühle und Erzminen-Ausbau; Pflasterstraßen und Plätze, Ruhekosten, Abholsperre, Auslastung; Waffen bezahlen die Ausbildung der Landeinheiten |
| [6. Finanzen](#6-finanzen) | Umgesetzt mit Ruhekosten, Handel zwischen Spielern und eigener Zeile für Militärunterhalt; Schulden statt Bankrott |
| [7. Schiffe und Handelsrouten](#7-schiffe-und-handelsrouten) | Beide Handelsschiffe, kleine und große Werft, Reparatur, Schiffsverkauf, Flottenlimit über Hafenmeistereien; kleines und großes Kriegsschiff (DD-065); Handelsrouten umfangreicher als in Anno, auch zu fremden Kontoren |
| [8. Handel](#8-handel) | Kontor-Handelsmenü, Handel mit KI und Mitspielern ohne Pakt, Marktwagen; freier Händler als fester Hafen |
| [9. Eingeborene](#9-eingeborene) | Umgesetzt (DD-083): Dörfer mit eigener Wirtschaft, Tauschhandel mit festem Kurs und Guthaben per Schiff, Marktwagen und automatischen Routen, Freundschaft, Krieg nur pro Stamm, Fluch mit Dürre, friedliche Umsiedlung; Dorffenster am Häuptlingshaus; Krieger anwerben fehlt |
| [10. Piraten](#10-piraten) | Umgesetzt (DD-069, DD-070): mehrere Crews mit echter Wirtschaft, Nest-Ausbaustufen, küstenfolgendem, mitwachsendem Revier, Überfällen, Schutzgeld, Auftrag, Hehlerware und weißer Flagge; Waren über Bord werfen fehlt |
| [11. Militär](#11-militär) | Seekampf, Wachturm, vier Landeinheiten mit Konterkreis, Burg, Große Burg, Festung, Mauern und Tore, Heilen, Truppentransport und Kontor-Einnahme umgesetzt (DD-071 bis DD-076); KI verteidigt nur |
| [12. Diplomatie und KI](#12-diplomatie-und-ki) | KI baut Wirtschaft auf; Diplomatie (Verträge, Verhältnis/Tribut, Gegenangebote, Ultimaten, Reparationen, Hilfslieferungen, Bündnispflicht) und Friedensmodus umgesetzt |
| [13. Ereignisse und Katastrophen](#13-ereignisse-und-katastrophen) | Feuer und Pest wie Anno, in der Lobby abschaltbar; Piraten umgesetzt (DD-069, Lobby Aus/Normal/Plage); Dürre, Räuber, Schatzfund fehlen |
| [14. Bedienung und Komfort](#14-bedienung-und-komfort) | Umgesetzt mit neuer Oberfläche (DD-087): Baumenü unten mittig, Wirtschaftsfenster (Waren, Bevölkerung, Finanzen, Statistik), Flottenfenster, Ereignisliste mit Lösungen, Meldungen nach Priorität, Kartenebenen |
| [15. Mehrspieler](#15-mehrspieler) | Umgesetzt und deutlich größer als in Anno (bis 10 Spieler, Steam, TCP) |
| [16. Sonderbauten und Punktzahl](#16-sonderbauten-und-punktzahl) | Denkmal, Schloss, Kathedrale, Plätze und Zierbaum, Punktzahl mit Geld, Fläche und Eroberungen, Bestenliste, Triumphbogen pro besiegtem Gegner |
| [Neu im Rework](#neu-im-rework) | Features ohne Vorbild in Anno 1602, z. B. faire Karten, bis 10 Spieler, Steam, Handelsrouten mit Beständen |

---

## 1. Spielstart und Endlosspiel

| Feature | Anno 1602 | Status | So hier | Verweis |
|---|---|---|---|---|
| Spielmodi | Einführung (5 Tutorials), Endlosspiel, Szenarien | `teilweise` | Endlosspiel und Wirtschafts-Skirmish. Entwickler-Szenarien zum Testen, keine Tutorials, keine Kampagnen | GDD §20.1–20.3, VerticalSlice „Out of scope“ |
| Neue Welt bei jedem Start | Jedes Endlosspiel erzeugt eine neue Inselwelt | `umgesetzt` | Generator mit Seed; dazu die handgemachte Karte „Four Isles“ | DD-018, DD-019, `World/ProceduralIsles.cs` |
| Einstellungen | Nur 4 Schwierigkeitsstufen, Name und Farbe | `bewusst anders` | Lobby mit Karte, Seed, Inselanzahl, kleinster und größter Inselklasse, fair oder zufällig, gemeinsamer Start, Startressourcen, Startgeld, Tempo, Siegbedingung, Spielerslots mit Farbe, Team und KI-Stufe. Grund: große Runden und Solo-Spiele auf riesigen Welten | DD-019, `client/scripts/Menu/MatchSetupScreen.cs` |
| Gegnerzahl | Bis zu 3 KI-Gegner, nicht wählbar; auf freien großen Inseln können neue auftauchen | `bewusst anders` | 1–10 Spieler, Mensch oder KI frei wählbar; keine nachrückenden Gegner | DD-019, `State/MatchConfig.cs` |
| Schwierigkeitsstufen | 4 Stufen; schwerer heißt weniger Startgeld, Piraten, seltenere Fruchtbarkeit und Erze | `teilweise` | Stufen sind pro KI-Spieler wählbar, aber nur „Mittel“ ist umgesetzt. Leicht, Schwer und Unschlagbar laufen als Mittel. Die Welt hängt nicht von der Stufe ab | GDD §21.2, `Content/Data/ai_difficulties.json` |
| Startkapital | 20.000 Taler auf „leicht“, sonst 10.000 (Forum) | `bewusst anders` | Standard 8.000, Reich 20.000, frei überschreibbar; die Wirtschaft ist auf 8.000 abgestimmt | DD-024, `Content/Data/starting_conditions.json` |
| Startschiff | Voll beladenes Schiff auf hoher See (Mengen unbekannt) | `umgesetzt` | Kleines Handelsschiff mit 80 Holz, 30 Werkzeug, 20 Nahrung (Reich: 100/50/40) | `starting_conditions.json` |
| Siegbedingung | Keine im Endlosspiel; nur Punktzahl und Bestenliste | `teilweise` | „Endlos“ ohne Sieger wie Anno. Zusätzlich Wirtschafts-Skirmish: wer zuerst N Siedler hat, gewinnt. Siegbildschirm mit Rangliste; „Keep playing“ (Host) setzt die Partie ohne Ziel fort, das Ergebnis bleibt gespeichert. Weitere Siegarten im GDD geplant | GDD §20.7, `Systems/VictorySystem.cs`, `Commands/ContinueMatchCommand.cs` |
| Punktzahl und Bestenliste | Punktzahl im Spielerstatus, Bestenliste mit 12 Plätzen | `umgesetzt` | Live-Punkteliste im HUD mit Aufschlüsselung; lokale Bestenliste mit 12 Plätzen im Hauptmenü, gespeichert am Partieende | DD-053, DD-063, `client/scripts/Core/Leaderboard.cs` |
| Ereignis-Schalter | Nur im Szenario-Editor [NINA] | `umgesetzt` | In der Lobby statt im Editor: „Disasters“ schaltet Feuer und Pest ab (Standard an), dazu Friedensmodus (DD-068), Piraten (DD-069) und Eingeborene (DD-083) als eigene Optionen; Entwicklerszenarien ohne Katastrophen | DD-049, GDD §19.5, §20.5, `MatchConfig.DisastersEnabled` |

## 2. Welt und Inseln

| Feature | Anno 1602 | Status | So hier | Verweis |
|---|---|---|---|---|
| Inselgrößen | 5 Vorlagen von 30×30 bis 100×90 (größte nur [NINA]) | `umgesetzt` | 5 Klassen Winzig bis Riesig nach Land-Kacheln geschätzt; Lobby wählt kleinste und größte Klasse | DD-019 |
| Inselformen | Handgezeichnete Inseln mit Buchten, Landzungen | `bewusst anders` | Prozedurale Formen nach Anno-Vorbild (Bucht, Halbinseln, Hantel, Sichel, Lagune, Fjord …), immer bebaubar | DD-018, `World/IslandShapes.cs` |
| Weltgröße | Feste Kartengröße, etwa 20 Inseln bei 4 Spielern | `bewusst anders` | Über die Inselanzahl wählbar (Auto oder 6–80), bis 1000×1000 Kacheln | DD-019 |
| Faire Karten | Nicht vorhanden | `bewusst anders` | Faire Karten mit identischen Startinseln, gleichen Abständen und gleich viel Land in der Nähe | DD-016, DD-019 |
| Klimazonen | Nord (Tabak, Wein, Zuckerrohr) und Süd (Kakao, Baumwolle, Gewürze) | `umgesetzt` | Lobby-Klimamodus „Nord/Süd“ (Standard) teilt die Plantagenpflanzen wie Anno nach Kartenhälfte zu; dazu „zufällig“ und „fair“ (siehe Neu im Rework). Alle sechs Plantagenpflanzen haben eine Kette (DD-044) | DD-039, `World/ProceduralIsles.cs` |
| Fruchtbarkeit | Pro Pflanze 0, 50 oder 100 %; bei 50 % verdorrt die Hälfte der Felder | `bewusst anders` | Alle sieben Pflanzen als Fruchtbarkeit, nur ja/nein ohne 50-%-Stufe: der Spieler sieht klar, was auf einer Insel geht | DD-011, DD-041, `Content/Data/fertilities.json` |
| Korn und Viehzucht überall | Korn, Wald, Rinder und Schafe gehen auf jeder Insel | `bewusst anders` | Getreidefarm braucht Getreide-Fruchtbarkeit (Händlerinseln haben keine), damit auch Grundnahrung Inseln unterscheidet. Weiden gehen überall | DD-025, `fertilities.json` |
| Bodenqualität | Brauner Boden wächst langsamer als grüner | `umgesetzt` | Braune Bodenflecken (25–35 % von Gras und Wald, aus der Karte berechnet, faire Startinseln gleich); Felder darauf wachsen 1,5-mal langsamer, Bäume nicht | DD-057, `World/SoilMap.cs`, `Systems/SoilRules.cs` |
| Berge und Eisenerz | Erz nur in markierten Bergen; klein 80 t, groß 240 t, unerschöpflich; tiefe Erzmine danach | `umgesetzt` | Eisenberge mit Mine im Berg; Vorrat pro Berg 80 t (ab 28 Felsfeldern 240 t), geteilt von allen Minen. Ausbau zur großen Erzmine (+50 % Vorrat, einmal pro Berg), nach Erschöpfung zur tiefen Erzmine (unerschöpflich, 1,4 t pro Minute); auf einem erschöpften Berg keine neuen Minen, Meldung „Mine erschöpft“. Die große Erzmine als Zwischenstufe ist eine Nutzerentscheidung | DD-006, DD-007, DD-056, `Systems/MineRules.cs` |
| Hohe Gebirge | Mächtige Massive mit Gipfeln, Minen und Steinbruch in den Fels gebaut | `umgesetzt` | Wuchtige Miniaturberge mit weichen Kanten in sechs Varianten (klein, hoch, Doppelgipfel, Grat, Waldberg, selten mit Schneekappe), große etwa 6 Felder hoch, kleinere niedriger. Eine klare Felsstufe zeigt genau, wo der Berg beginnt, auf den Absätzen wachsen Gras und Büsche. Minen und Steinbruch stehen auf Bodenhöhe und formen den Berg: Der Fels läuft um sie herum und steigt dahinter an, beim Abriss schließt er sich wieder. Bergränder aus geraden Flanken geben jeder Bergseite Bauplätze | DD-090, DD-097, `World/MountainOutline.cs`, `client/scripts/World/Art/MountainModel.cs` |
| Gold | Selten, unerschöpflich, bis 8 Minen an einem Berg | `umgesetzt` | Seltene Goldvorkommen im Berg wie Eisen, unerschöpflich, durch Erkundung sichtbar; faire Karten geben jedem Spieler Gold im gleichen Abstand. Bis zu 8 Goldminen pro Berg | DD-044, DD-056, `World/TileMap.cs`, `World/PlacementCheck.cs` |
| Steinbruch | Am Fuß mittlerer oder großer Berge, an gerader Felskante (1×2) | `umgesetzt` | 2×1-Steinbruch an gerader Bergflanke mit 2 Plätzen und 2 Frontfeldern; Steinmetze (2×2) laufen hin. Er liegt in einer Nische im Fels, die Vorschau rastet an der nächsten passenden Flanke ein | DD-008, DD-082, DD-090, `client/scripts/World/Art/MountainField.cs` |
| Fischgründe | Dunkelblaues Wasser in mittlerer Tiefe; ein Fischer braucht etwa 9 Felder | `umgesetzt` | Fischer braucht 9 Fischfelder im Umkreis 6 | DD-005, `buildings.json` |
| Wild | Hirsche im Mischwald für den Jäger | `teilweise` | Wild als Naturressource auf jeder Baumkachel, auch auf selbst gepflanzten und nachwachsenden Bäumen; keine sichtbaren Tiere | DD-044, DD-105, `Content/Data/natural_resources.json` |
| Flüsse | Mit Holz- oder Steinbrücke querbar, nur auf geraden Stücken | `bewusst anders` | Flüsse mit Quelle am Berg oder See. Holzbrücke (10 Taler, 2 Holz) unter Feldweg und Kai, Steinbrücke (15 Taler, 2 Ziegel) unter Pflaster und Plätzen, auch an Biegungen, beide ebenerdig auf Inselhöhe mit Widerlager. Die Brücke entsteht beim Straßenziehen von selbst statt als eigenes Bauobjekt, das ist einfacher zu bedienen. Wirtschaftlich nutzt Flüsse nur die Wassermühle | DD-016, DD-017, DD-057, DD-093, DD-096, `World/RoadTypes.cs` |
| Seen | Keine eigene Mechanik bekannt | `bewusst anders` | Runde Seen mit Mindestgröße, nicht bebaubar, ohne Nutzen | DD-017, DD-018 |
| Strand | Strand nur für Küstengebäude | `umgesetzt` | Ufer nur für Küstengebäude und Kai, keine Bäume. Dargestellt als Steilküste wie im Original: Meer deutlich tiefer als die Insel | DD-015, DD-020, DD-089 |
| Vorbesiedelte Inseln | Eingeborene und Piraten haben eigene Inseln | `bewusst anders` | Neutrale Händlerinseln vorbesiedelt; Piratennester entstehen erst während der Partie: Eine Piratenwelle gründet ihr Nest deterministisch auf einer unbesiedelten Insel nahe den Spielersiedlungen, möglichst weit weg von Heimatinseln (Abstufung bei Platzmangel), damit niemand neben einem fertigen Nest startet (DD-069, DD-070). Eingeborenendörfer stehen wie in Anno ab Spielbeginn auf eigenen Inseln (DD-083): höchstens ein Stamm pro Insel, nie auf Start- oder Händlerinseln, Anzahl per Lobby-Option nach Kartengröße | DD-069, DD-070, DD-083, [PirateSystem.md](../design/PirateSystem.md), [NativeSystem.md](../design/NativeSystem.md) |
| Meerestiere [NINA] | Wale, Delfine als Dekoration | `offen` | – | – |

## 3. Erkundung, Besiedlung, Territorium

| Feature | Anno 1602 | Status | So hier | Verweis |
|---|---|---|---|---|
| Insel erkunden | Schiff legt an, Kundschafter erkundet eine Weile; zeigt Fruchtbarkeit und Erze | `bewusst anders` | Ein Schiff im Umkreis von 8 Feldern erkundet die Insel sofort; zeigt Fruchtbarkeit und Vorkommen pro Spieler. Nachschauen per Klick auf die Insel oder beim Überfahren auf der großen Karte | DD-006, DD-115, DD-116, `Systems/ExplorationRules.cs`, `client/scripts/UI/Hud/IslandCard.cs` |
| Sichtbarkeit der Welt | Ganze Karte sichtbar, keine Fog-of-War-Mechanik | `umgesetzt` | Ganze Karte sichtbar; GDD sieht Sichtzustände vor | GDD §3.5, `docs/technical/Architecture.md` |
| Erstes Kontor | Nur vom angelegten Schiff aus; 100 Taler, 6 Holz, 3 Werkzeug aus dem Schiff | `umgesetzt` | Gleiche Kosten aus der Schiffsladung, Schiff höchstens 12 Felder entfernt und fährt bei Bedarf selbst hin (siehe Neu im Rework „Automatische Anfahrt beim Gründen“); Restladung geht ins Lager | DD-109, `Commands/FoundSettlementCommand.cs` |
| Kontor-Ausrichtung | Kaiseite zum Wasser, Steg | `umgesetzt` | 3×3: Gebäude 2×3 auf Land, vordere Reihe ist der Steg auf Strand oder Meer, als Steinkai auf Inselhöhe; rastet automatisch zum Wasser gedreht ein | DD-021, DD-022, DD-037, DD-095 |
| Kontor ausbauen | Kontor I–IV, mehr Lager und Handelsplätze | `umgesetzt` | Ausbau sofort per Knopf, Kosten und Freischaltung wie Anno (Kontor II ab 30 Siedlern, III ab 100 Bürgern, IV ab 250 Kaufleuten); hebt das Lager und die Handelsplätze (4/6/8/10) | DD-034, DD-046, DD-061, `Commands/UpgradeTradingPostCommand.cs` |
| Kontor abreißen | Erst wenn die Insel leer ist | `umgesetzt` | Abriss, sobald keine anderen eigenen Gebäude mehr stehen; Straßen, Kai, Brücken und Pflanzungen verschwinden mit, das Insellager geht verloren, 50 % der Taler zurück | DD-026, `Commands/DemolishBuildingCommand.cs` |
| Territorium | Nur Kontor und Marktplätze; kreisförmige Reichweite (Kontor 16, Markt 15) | `umgesetzt` | Kreis um die Gebäudemitte: Kontor 16 (alle Stufen), Marktplatz 15; nie über eine andere Insel, wer zuerst baut, behält umstrittene Felder. Ein neuer Marktplatz braucht nur 3 Felder im eigenen Gebiet, der Rest muss frei und unbeansprucht sein (für das Original nicht belegt) | DD-035, DD-036, DD-106, `World/GridIndex.cs`, `World/PlacementCheck.cs` |
| Weitere Inseln | Eigenes Kontor pro Insel; Geld global, Waren pro Insel | `umgesetzt` | Gleich: Geld pro Spieler, Lager pro Insel | GDD §7.3 |
| Geteilte Inseln | Mehrere Parteien auf einer Insel; Ansiedeln auf KI-Insel heißt Krieg | `teilweise` | Mehrere Spieler können sich eine Insel teilen, auch als gemeinsamer Start. Keine Kriegsfolge | DD-018, GDD §4.4 |
| Territorium erobern | Kontor und Märkte zerstören, eigenes Kontor übernimmt die Gebäude | `bewusst anders` | Einnahme statt Bau auf der Ruine: Landeinheiten im Krieg füllen am fremden Kontor eine Einnahme-Leiste (bis 4 % pro Sekunde), Verteidiger im Umkreis von 6 Feldern und intakte Türme oder Burgen im Umkreis von 12 Feldern blockieren sie, ohne Angreifer fällt sie; bei 100 % wechselt die ganze Siedlung samt Lager, Bewohnern, Straßen, Feldern und Marktwagen den Besitzer. Piratenkontore sind nur zerstörbar. Grund: verständlicher, mit klarer Rückmeldung, und der Verteidiger kann eingreifen | DD-073, GDD §4.5, [MilitarySystem.md](../design/MilitarySystem.md), `Systems/Land/ConquestSystem.cs` |
| Anlegestelle als Weg | Steg als Weg zu Minen | `bewusst anders` | Kai als eigener Wegtyp auf Strand (15 Taler, 2 Ziegel). Dargestellt wie im Original als Steinkai auf Inselhöhe mit Kaimauer zum Meer | DD-015, DD-095 |

## 4. Bevölkerung

| Feature | Anno 1602 | Status | So hier | Verweis |
|---|---|---|---|---|
| Fünf Stufen | Pioniere, Siedler, Bürger, Kaufleute, Aristokraten | `umgesetzt` | Alle fünf Stufen mit Kaufmanns- und Aristokratenhaus | DD-040, DD-046, `tiers.json` |
| Bewohner pro Haus | 2 / 6 / 15 / 25 / 40 | `umgesetzt` | Wie Anno 2/6/15/25/40 | DD-045, `Content/Data/tiers.json` |
| Aggregierte Bevölkerung | Pro Haus gerechnet | `umgesetzt` | Pro Wohnhaus, Aktualisierung alle 60 s | GDD §5.1, `Systems/EconomyPopulation.cs` |
| Hausaufstieg | Automatisch, wenn zufrieden, Güter und Gebäude da und Baumaterial im Markt | `umgesetzt` | Automatisch oder per Befehl, wenn voll, zufrieden (70, ab Bürgern 75) und Bedarf erfüllt. Baumaterial wie Anno: Siedler 3 Holz, 1 Werkzeug; Bürger 2 Holz, 6 Ziegel, 2 Werkzeug; Kaufleute 3/9/3; Aristokraten 3/12/3; dazu 120/200/300/400 Taler (eigene Werte) | DD-046, GDD §5.6, `tiers.json` |
| Aufstiegsbedarf Pionier → Siedler | Stoffe, Kapelle, Marktplatz, Nahrung | `umgesetzt` | Nahrung, Stoffe, Marktplatz, Kapelle; Alkohol hebt nur die Zufriedenheit | `tiers.json` |
| Bedarf höherer Stufen | Tabakwaren, Gewürze, Wirtshaus, Kakao, Kleidung, Badehaus, Kirche, Schule, Schmuck, Hochschule, Theater | `umgesetzt` | Bürger: Alkohol, Gewürze oder Tabakwaren, Wirtshaus, Schule. Kaufleute: Kakao, Kirche, Badehaus. Aristokraten: Kleidung, Schmuck, Hochschule, Theater | DD-040, DD-046, GDD §5.5 |
| Verbrauch | Pro Stufe und Ware | `umgesetzt` | Anno-Tabelle geteilt durch 80 pro Bewohner und Minute (Nahrung ≈ 0,012 für alle Stufen); Waren, die Anno nur zum Aufstieg braucht, werden nicht verbraucht. Aristokraten ohne Stoffe | DD-046, DD-048, `tiers.json` |
| Zufriedenheit | Gesichtsausdruck, Mindestmarke abhängig von Steuer | `umgesetzt` | Zufriedenheitswert aus Bedarf und Steuersatz | GDD §6.1–6.2 |
| Abstieg | Häuser steigen ab, wenn Wünsche fehlen | `umgesetzt` | Fehlt ein Aufstiegsbedarf der eigenen Stufe länger als 180 s, steigt das Haus eine Stufe ab; Bewohner werden gekürzt. Pioniere steigen nicht ab | DD-047, `Systems/EconomyPopulation.cs` |
| Auswanderung, Verfall | Bewohner ziehen weg, Häuser verfallen | `umgesetzt` | Zufriedenheit 120 s unter 30: pro Minute ziehen 10 % aus, bis 0; leeres Haus wird nach 300 s Ruine. Ausgenommen: Häuser mit Pest und Siedlungen ohne fertigen Marktplatz | DD-059, GDD §5.2, §19.3, `Systems/EconomyPopulation.cs` |
| Baumaterial-Sperre | Bewohnern Baumaterial verbieten | `umgesetzt` | Pro Siedlung am Kontor oder Marktplatz; gesperrte Siedlungen steigen nicht auf, solange der Aufstieg Waren kostet | DD-055, `setBuildingMaterialLock` |
| Steuern | Schieberegler pro Stufe, Abrechnung jede Minute | `umgesetzt` | 50–150 % pro Stufe in 10er-Schritten; Abweichung kostet Zufriedenheit | GDD §12.4, `Systems/EconomyFinance.cs` |
| Arbeiter | Betriebe haben Arbeiterzahlen, die zur Bevölkerung zählen; Effizienz unabhängig davon | `umgesetzt` | Arbeiterzahl pro Betrieb (eigene Werte 1–5, Anno-Werte unbekannt) zählt zur Gesamt-Einwohnerzahl in der HUD; Freischaltungen, Steuern und Sieg zählen nur Bewohner | DD-032, `buildings.json`, `Systems/EconomyPopulation.cs` |
| Freischaltung | Nach Bewohnern einer Stufe; Fragezeichen im Baumenü | `umgesetzt` | Alle Schwellen wie in der Anno-Tabelle; höhere Stufen zählen für niedrigere mit. Gezählt über alle Inseln; gesperrte Gebäude im Baumenü abgedunkelt | DD-046, GDD §5.8 |
| Marktplatz als Warenquelle | Häuser holen Waren vom Marktplatz | `umgesetzt` | Nur Häuser im Einzugsbereich eines Marktplatzes (gleiches Straßennetz) bekommen Waren aus dem Insellager; ein Feld des Hauses im Bereich reicht | DD-033, DD-099, GDD §6.4, `Systems/EconomyPopulation.cs` |
| Öffentliche Gebäude | Marktplatz, Kapelle, Feuerwehr, Wirtshaus, Schule, Arzt, Galgen, Kirche, Badehaus, Hochschule, Theater | `teilweise` | Marktplatz, Kapelle, Feuerwehr, Wirtshaus, Schule, Arzt, Kirche, Badehaus, Hochschule, Theater mit Anno-Kosten, -Größe und -Reichweite (Betriebskosten von Feuerwehr und Arzt eigene Werte). Ein Feld des Hauses im Bereich reicht, versorgte Häuser sind beim Platzieren und bei Auswahl grün. Galgen fehlt, bis es Räuber gibt | DD-043, DD-046, DD-049, DD-099, GDD §11.8 |

## 5. Waren und Produktion

| Feature | Anno 1602 | Status | So hier | Verweis |
|---|---|---|---|---|
| Holz | Holzfäller/Förster pflanzt und fällt | `umgesetzt` | Förster (und Piraten-Holzfäller) fällt ausgewachsene Bäume vorrangig; per Schalter pro Gebäude (`setAutoPlant`, Standard aus) pflanzt er kostenlos nach, wenn kein Baum bereitsteht; manuelles Pflanzen für 5 Taler bleibt zusätzlich möglich | DD-011, DD-012, DD-080, `Systems/HarvestRules.cs` |
| Fisch | Fischer → Nahrung | `umgesetzt` | Fischerhütte an der Küste, mit normalem Land (Gras/Wald) direkt daneben für eine Straße; keine Strandecken | DD-038, `buildings.json` |
| Jäger | Jäger → Nahrung | `umgesetzt` | Jagdhütte 1×1 (50 Taler, 2 Holz, 2 Werkzeug), ab Spielbeginn; braucht 12 Waldfelder im Umkreis 5 (natürlich oder gepflanzt), 1 Nahrung pro 30 s | DD-044, DD-105, `buildings.json` |
| Fleisch | Rinderfarm → Schlachtvieh → Fleischer | `umgesetzt` | – | DD-005 |
| Brot | Getreidefarm → Windmühle → Bäckerei | `umgesetzt` | Felder legt der Spieler an | DD-011 |
| Wassermühle [NINA] | Korn → Mehl | `umgesetzt` | Wie die Windmühle (Rezept, Kosten, Freischaltung), steht zur Hälfte (2 Felder) auf einem geraden Flussabschnitt ohne Kurve | DD-057, `buildings.json` |
| Stoffe aus Wolle | Schaffarm → Weberei | `umgesetzt` | – | DD-005 |
| Stoffe aus Baumwolle | Baumwollplantage → Weberei | `umgesetzt` | Wie Anno liefert die Baumwollplantage Wolle für die Weberei; ab 200 Bürgern wie Anno | DD-044, DD-046, `buildings.json` |
| Kleidung | Stoffe → Schneider | `umgesetzt` | Schneiderei (1 Stoff → 1 Kleidung), ab 200 Bürgern; Bedarf der Aristokraten | DD-044, DD-046, `buildings.json` |
| Alkohol aus Zuckerrohr | Zuckerrohrplantage → Rumbrennerei | `umgesetzt` | – | DD-005 |
| Wein | Weingut → Alkohol | `umgesetzt` | Weingut mit Rebfeldern liefert direkt Alkohol, ab 40 Siedlern | DD-044, `buildings.json` |
| Tabak | Tabakplantage → Tabakwaren | `umgesetzt` | Tabakplantage mit Feldern → Tabakverarbeitung (2 Tabak → 1 Tabakwaren), Kosten wie Anno, ab 40 Siedlern | DD-040, DD-046, `buildings.json` |
| Gewürze | Gewürzplantage | `umgesetzt` | Gewürzplantage mit Feldern, Kosten wie Anno, ab 40 Siedlern | DD-040, DD-046, `buildings.json` |
| Kakao | Kakaoplantage | `umgesetzt` | Kakaoplantage mit Feldern, ab 200 Bürgern; Bedarf der Kaufleute | DD-044, DD-046, `buildings.json` |
| Ziegel | Steinbruch → Steine → Steinmetz → Ziegel | `bewusst anders` | Keine Ware „Steine“; der Steinmetz läuft bis zu 10 Felder zum Steinbruch im Berg und macht direkt Ziegel | DD-008, DD-107 |
| Werkzeug | Erzmine → Erzschmelze (mit Holz) → Werkzeugschmied | `umgesetzt` | Mine braucht erkundeten Eisenberg und Straße am Stollen | DD-007 |
| Schmuck | Goldmine → Goldschmied | `umgesetzt` | Goldmine im Goldberg (ab 150 Bürgern) → Goldschmiede (1 Gold → 2 Schmuck, ab 250 Kaufleuten), Kosten wie Anno; Bedarf der Aristokraten | DD-044, DD-046, `buildings.json` |
| Waffen | Schwerter, Musketen, Kanonen | `teilweise` | Schwertschmiede (Eisen → Schwerter, ab 200 Siedlern), Büchsenmacher (Eisen + Holz → Musketen, ab 400 Kaufleuten), Kanonengießerei 3×3 (2 Eisen + Holz → Kanonen, ab 300 Kaufleuten). Burgen bilden Landeinheiten mit Waffen aus dem Insellager aus (3 Schwerter, 4 Musketen bzw. 2 Kanonen je Einheit), Entlassen gibt die Hälfte zurück; Kanonen bewaffnen weiter Schiffe und Wachtürme, Überschuss geht an den Händler | DD-044, DD-046, DD-071, `buildings.json`, `units.json` |
| Felder | Einmal gesät, wachsen nach | `umgesetzt` | Spieler legt Felder an (5 Taler), sie wachsen nach der Ernte nach. Die Getreidefarm erntet nur den Ring aus 12 Feldern direkt am Gebäude, die anderen Plantagen im Umkreis 3 | DD-011, DD-101, `buildings.json` |
| Einzugsbereiche | Quadratisch; Rohstoffbetriebe im Bereich des Verarbeiters | `umgesetzt` | Quadratische Bereiche, Träger laufen zu Fuß, auch diagonal, 1,1 Kacheln pro Sekunde mit bis zu 4 t wie im Original | DD-009, DD-010, DD-092 |
| Marktkarren | 2 pro Markthalle, holen Waren von Betrieben mit Straße | `umgesetzt` | 2 Karren pro Marktplatz und Kontor, 1,5 Kacheln pro Sekunde mit bis zu 6 t wie im Original | DD-092, GDD §9.3, `Systems/EconomyLogistics.cs` |
| Betriebe ohne Straße | Steinmetze und Webstuben holen selbst | `umgesetzt` | Erzeuger, deren Ware ein Verarbeiter holt, brauchen keine Straße | DD-009 |
| Pflasterstraßen | Schneller als Feldwege; Plätze noch schneller | `umgesetzt` | Pflasterstraße ab 15 Siedlern (5 Taler, 1 Ziegel pro Feld, 1,5-mal schneller), Plätze I–III (ab 200 Siedlern bzw. 250 Bürgern, 10 Taler, 2 Ziegel, 2-mal schneller); Feldwege lassen sich überpflastern, über Flüsse führt eine Steinbrücke mit gleichem Tempo. Lagerkarren, Marktwagen und Träger der Verarbeiter nutzen das Tempo (der langsamere Schritt zählt), die Wegsuche bevorzugt schnelle Wege | DD-058, DD-093, GDD §9.2, `World/RoadTypes.cs` |
| Lager | Kontor I–IV: 30/50/75/100 t pro Ware | `bewusst anders` | Kontor I–IV wie Anno 30/50/75/100, zusätzlich +50 pro Lagererweiterung (beides kombiniert) | DD-028, DD-034, `balance.json` |
| Stilllegen | Halbiert oder streicht Betriebskosten | `umgesetzt` | Stillgelegte Gebäude zahlen die Anno-Ruhekosten (z. B. Mine 60/20, Werft 100/20, große Werft 150/30), ohne bekannten Wert 25 %; Werften ohne Bauauftrag zahlen weiter voll | DD-055, `SetBuildingEnabled`, `idleUpkeepPerMinute` |
| Abholung sperren | Karren holen nichts mehr ab | `umgesetzt` | Pro Betrieb sperrbar; die Lagerkarren von Kontor und Marktplatz holen nichts mehr ab, Träger der Verarbeiter schon | DD-055, `setPickupBlocked` |
| Produktionsmengen | Feste Erträge pro Zyklus (≈ 1 min), abhängig von Feldern und Fläche | `umgesetzt` | Erträge pro Minute nach Anno-Messwerten (z. B. Fischer 0,75, Brennerei 2,5, Gewürze 1,4); Plantagen und Farmen erreichen sie mit der Anno-Feldzahl, weniger Felder geben anteilig weniger. Ein Betrieb versorgt etwa so viele Einwohner wie in Anno | DD-048, `buildings.json`, `crops.json` |
| Auslastung | Prozentanzeige, Fragezeichen bei fehlendem Rohstoff | `umgesetzt` | Gebäudestatus (produziert, Rohstoff fehlt, Lager voll …) und gleitende Auslastung in Prozent über etwa 5 Zyklen | DD-055, GDD §10.5 |
| Bauzeit | Gebäude stehen sofort | `bewusst anders` | 15–60 s Bauzeit; nur Kontor und Hausaufstieg sofort | DD-029, GDD §10.3, `buildings.json` |
| Abriss-Erstattung | Nicht dokumentiert | `offen` | 50 %, im Bau 100 %; Straßen ohne Erstattung | – |

## 6. Finanzen

| Feature | Anno 1602 | Status | So hier | Verweis |
|---|---|---|---|---|
| Einnahmen | Steuern und Handel | `umgesetzt` | – | GDD §12.2 |
| Ausgaben | Baukosten, Betriebskosten, Militär, Schiffe, Einkäufe | `umgesetzt` | Bau, Betrieb und Ruhekosten, Schiffe, Einkäufe beim Händler und aus fremden Handelsmenüs; eigene Finanzzeile „Military upkeep“ für Landeinheiten (außer beim Heilen), Burgen, Mauern und Wachtürme mit Turm-Staffel ab dem 9. Turm; Ausbildungstaler laufen unter Bau | GDD §12.3, DD-055, DD-061, DD-071, DD-076, `Systems/EconomyFinance.cs` |
| Abrechnung | Alle 60 s | `bewusst anders` | Alle 10 s gebucht, Anzeige pro 60 s | DD-031, `balance.json` |
| Bilanzanzeige | Spielerstatus mit Einnahmen, Ausgaben, Bilanz | `umgesetzt` | Reiter „Finance“ im Wirtschaftsfenster (G oder Klick auf die Kasse): Verlauf der letzten 30 Minuten mit Werten beim Überfahren, sechs Finanzzeilen plus Baukosten, Steuerregler mit Vorschau auf Taler pro Minute und Zufriedenheit, wirksam erst mit „Apply“; Schulden rot mit „In debt“ | DD-087, `client/scripts/UI/Panels/EconomyWindow.Finance.cs` |
| Bankrott | Nicht dokumentiert (Forum: Gefängnis-Szene) | `bewusst anders` | Schulden bis −5.000 erlaubt, darüber entfallen laufende Kosten; im Minus kein Bau und kein Einkauf. Grund: eine kurze negative Bilanz soll nicht zur Niederlage führen | GDD §12.7, VerticalSlice „Finance“ |

## 7. Schiffe und Handelsrouten

| Feature | Anno 1602 | Status | So hier | Verweis |
|---|---|---|---|---|
| Schiffstypen | Kleines und großes Handelsschiff, kleines und großes Kriegsschiff | `umgesetzt` | Kleines und großes Handelsschiff (DD-060) sowie kleines (2 × 50 t, max. 8 Kanonen, 4 Truppenplätze) und großes Kriegsschiff (3 × 50 t, max. 16 Kanonen, 8 Truppenplätze, DD-065); dazu der Truppentransporter (Neu im Rework) | DD-060, DD-065, DD-072, GDD §13.2, `Content/Data/ships.json` |
| Laderaum | 150–400 t je Typ, Slots nicht belegt | `bewusst anders` | Laderäume statt Gesamttonnage: kleines Handelsschiff 4 × 50, größere Schiffe mehr oder größere Laderäume | DD-030, `ships.json` |
| Beladung bremst | Volles Schiff ist langsamer | `umgesetzt` | Voll beladen 20 % langsamer, linear nach Beladung | DD-060, `Systems/Maritime/ShipMovementSystem.cs` |
| Werften | Kleine und große Werft | `umgesetzt` | Kleine Werft; große Werft (4×4, ab 500 Kaufleuten) baut beide Handelsschiffe, kleine 1,8-mal schneller; Warteschlange bis 5 | DD-060, GDD §13.5, `Systems/Maritime/ShipyardSystem.cs` |
| Flottenlimit | 20 Schiffe ([NINA] 33) | `bewusst anders` | Start mit 4 Schiffen, jede Hafenmeisterei +4, höchstens 20; Bauaufträge zählen mit. Grund: Flottenausbau als eigener Fortschritt (Nutzerentscheidung) | DD-060, `Systems/Maritime/FleetRules.cs` |
| Reparatur | An der Werft mit Holz und Stoffen | `umgesetzt` | `repairShip` an eigener Werft in Anlegereichweite; volle Reparatur kostet halbe Bautaler plus Bauholz und -stoffe, anteilig zum Schaden, und den fehlenden Anteil der Bauzeit; Schaden entsteht erst mit Militär oder Piraten | DD-060, GDD §13.6 |
| Schiffe kaufen und verkaufen | Zwischen Spielern | `umgesetzt` | Eigenes freies Schiff mit Preis anbieten; andere Spieler mit freiem Flottenplatz kaufen es samt Ladung | DD-061, `Commands/ShipSaleCommands.cs` |
| Kanonen montieren | Als Ware geladen und montiert | `umgesetzt` | Kanonen (`cannons`) aus dem Laderaum montier- und demontierbar (Handelsschiff klein 2, groß 4; Kriegsschiff klein 8, groß 16); am eigenen Kontor kommen fehlende Kanonen direkt aus dem Insellager | DD-065, DD-111, GDD §17.4, `Commands/ShipCommands.cs` |
| Steuerung | Auswahl, Rahmen, Stopp, Patrouille, Umbenennen | `umgesetzt` | Auswahl, Formation, Wegpunkt-Warteschlange, Stopp, Angriff, Patrouille (Alt+Rechtsklick), Gruppen, Umbenennen | `Commands/ShipCommands.cs`, DD-064, DD-065 |
| Schiffe überlappen | Schiffe weichen einander aus | `bewusst anders` | Schiffe dürfen sich überlappen | `docs/technical/Architecture.md` (ADR-04) |
| Anlegen | Am Kontor | `umgesetzt` | Anlegeplätze am Kontor (2) und am Händler (3), Warteschlange | `Systems/Maritime/HarbourSystem.cs` |
| Handelsrouten | 4 Stopps, je 2 Waren, Menge per Regler | `bewusst anders` | Beliebig viele Stopps und Waren, mit Mindestbestand an der Quelle und Höchstbestand am Ziel, mehrere Schiffe pro Route, Warnungen. Editor links angedockt, die Karte bleibt bedienbar: Kontor auf der Karte anklicken fügt einen Stopp hinzu, nummerierte Stoppmarken und gestrichelte Strecken, Änderungen erst mit „Save route“. „Assign route“ am Schiff öffnet ohne Routen direkt den Editor, die neue Route übernimmt die Schiffe beim Speichern | GDD §14, DD-087, DD-114, `Systems/Maritime/TradeRouteSystem.cs`, `UI/Panels/TradeRouteEditor.cs` |
| Routen zu fremden Städten | Nur angebotene oder gesuchte Waren | `umgesetzt` | Haltestelle an fremden Kontoren: Laden kauft aus deren Verkaufsangeboten, Entladen verkauft in deren Kaufangebote; ohne Angebot Warnung und Weiterfahrt | DD-061, GDD §14.3, `Systems/Maritime/TradeRouteSystem.cs` |

## 8. Handel

| Feature | Anno 1602 | Status | So hier | Verweis |
|---|---|---|---|---|
| Kontor-Handelsmenü | Einkauf und Verkauf pro Ware mit Menge und Preis, Plätze je Kontorstufe | `umgesetzt` | Angebote pro Ware (Kaufen bis Höchstbestand, Verkaufen über Mindestbestand, eigener Preis 50–200 % des Händlerpreises), Plätze 4/6/8/10 nach Kontorstufe; genutzt von Schiffen anderer Spieler und der KI statt freier Händler; Inselname im Titel, Wechsel zwischen eigenen Inseln im Fensterkopf | DD-061, DD-112, GDD §15.4, `Systems/TradeOfferRules.cs` |
| Freie Händler | Segeln Kontore an und handeln nach den Einstellungen | `umgesetzt` | Pro Händlerinsel fährt 1 neutrales Freier-Händler-Schiff Kontore an, deren Kauf- oder Verkaufsangebote für ihn passen (Standardpreise genügen), handelt gegen das Händlerlager und belegt keinen Anlegeplatz an seiner Insel; die feste Händlerinsel bleibt zusätzlich zum eigenen Anfahren erhalten | DD-066, GDD §15.6, `Systems/Maritime/FreeTraderShipSystem.cs` |
| Händlerpreise | Werkzeug teuer, Erz unendlich, andere Waren nur nach Verkauf | `bewusst anders` | Feste Preise, alle Waren verfügbar. Der Bestand füllt sich bis zur Hälfte auf, Überschuss baut er langsam ab, so kauft und verkauft er immer. Grund: statisches Preismodell reicht | DD-104, GDD §15.5, §15.6 |
| Handel mit KI und Mitspielern | Mit Handelspakt am fremden Kontor | `umgesetzt` | Am fremden Kontor nach dessen Handelsmenü mit Handelspakt, Bündnis oder gleichem Team (Schiff, Handelsroute, Marktwagen); aktiver Handel verbessert das Verhältnis | DD-061, DD-068, GDD §15.1–15.3 |
| Marktwagen | Handel auf derselben Insel | `umgesetzt` | Ein Wagen pro Marktplatz oder Kontor (50 Taler), 2 × 10 t, steuerbar über Straßen und offenes Land der Insel; lädt an eigenen Lagern, handelt an fremden nach deren Handelsmenü. Fährt frei und weich auf der Landnavigation (bevorzugt Straßen, wendet sanft). Tauschhandel an Eingeborenendörfern und automatische Routen wie bei Schiffen (DD-083, siehe Neu im Rework) | DD-062, DD-074, DD-083, `Systems/MarketCartRules.cs` |

## 9. Eingeborene

| Feature | Anno 1602 | Status | So hier | Verweis |
|---|---|---|---|---|
| Eingeborenen-Inseln | Meist friedlich, nur Tauschhandel; Dorf sperrt das Bauen | `umgesetzt` | Höchstens ein Stamm pro Insel, nie auf Start- oder Händlerinseln; Dorf aus Häuptlingshaus, Hütten, Werkstätten und Feldern am Inselrand, kleines Territorium (Radius 7, Platz für ein volles Dorf mit 6 Hütten) sperrt nur die Umgebung. Lobby `NativeMode` Aus/Wenige/Normal/Viele, Anzahl nach geeigneten Inseln; deterministische Platzwahl, bevorzugt küstennah. Eingeborene greifen nie selbst an. Eigene Modelle für alle Dorfgebäude und Krieger in der Stammesfarbe, auch auf Minimap und Lebensbalken | DD-083, GDD §19.6, [NativeSystem.md](../design/NativeSystem.md) |
| Dorfwirtschaft | Dorf ohne sichtbaren Kreislauf; die Waren kommen ohne erkennbare Produktion (soweit bekannt) | `bewusst anders` | Echte Dorfwirtschaft wie bei den Piraten: Stufe `natives`, Betriebe mit Arbeitern und Inselressourcen (Fischer, Jagd, Holz, Tabak- oder Gewürzfelder, Tabakdreher, Bast und Webhütte, Brauhütte), Stoffe und Alkohol nur zu etwa einem Drittel selbst gedeckt, Wachstum 3 → 6 Hütten, mit Handel schneller. Grund: nichts aus dem Nichts, Handel lohnt auch später | DD-083, [NativeSystem.md](../design/NativeSystem.md) |
| Tauschhandel | Stoffe und Alkohol gegen Tabakwaren (Nord) oder Gewürze (Süd); Kurs versteckt, Lieferungen von 1 t werden günstig gerundet | `bewusst anders` | Fester, sichtbarer Kurs 1 : 1,5, mit Freundschaft bis 1 : 2; Bruchteile als Guthaben pro Spieler, Liefern und Abholen getrennt, Abholen begrenzt durch Guthaben und echten Dorfbestand. Per Schiff (küstennahes Häuptlingshaus), Marktwagen und automatischen Routen. Grund: kein Rundungstrick, berechenbar. Im Spiel über das Dorffenster am Häuptlingshaus (Liefern, Abholen, Kurs, Guthaben, Freundschaft) und Dorf-Haltestellen im Routen-Editor | DD-083, GDD §19.6, [NativeSystem.md](../design/NativeSystem.md) |
| Entdeckung | Dorf wird beim Erkunden gefunden | `umgesetzt` | Ein vorbeifahrendes Schiff (oder der erste Tausch) entdeckt das Dorf, Meldung im Ereignisprotokoll mit Sprung zum Dorf; erst dann ist es als Routen-Haltestelle wählbar | DD-083, `Systems/ExplorationRules.cs` |
| Krieger | Eingeborene verteidigen ihr Dorf; laut GameStar-Tipps lassen sich Krieger anwerben | `teilweise` | 2 schwache Krieger zum Start, feste Höchstzahl, Ersatz kostet Nahrung, Holz und einen Bewohner; nur zur Verteidigung. Anwerben durch Spieler fehlt (nicht Teil von DD-083) | DD-083, [NativeSystem.md](../design/NativeSystem.md) |
| Angriff und Fluch | Angriff bricht den Handel mit allen Stämmen ab; Zerstörung des Häuptlingshauses bringt mit etwa 50:50 einen Fluch mit mehr Dürren, Bränden, Pest | `bewusst anders` | Krieg nur mit dem angegriffenen Stamm; Angriff nur per bestätigtem Befehl (`confirmed`), nie durch Nähe, im Friedensmodus gesperrt. Fluch sicher, aber begrenzt: 15 min Dürre auf einer eigenen Produktionsinsel (Farmen und Plantagen 50 %), mit Katastrophen mehr Brand- und Pestgefahr, Goldvorkommen der Insel verschwindet; im HUD mit Restzeit. Grund: kein versehentlicher Krieg, klare Folgen. Im Client: Strg+Rechtsklick auf Krieger oder Dorfgebäude mit Bestätigungsdialog, Fluch-Restzeit in der oberen Leiste | DD-083, GDD §19.6, [NativeSystem.md](../design/NativeSystem.md) |

## 10. Piraten

| Feature | Anno 1602 | Status | So hier | Verweis |
|---|---|---|---|---|
| Piratenschiffe | Greifen Schiffe und Siedlungen an | `umgesetzt` | Totenkopfschiffe (`pirate_ship`, bis 10 Kanonen) aus dem Lager der Crew gebaut und bewaffnet; jagen Spielerschiffe nur im Revier (Gewässer der Nest- und Nachbarinseln, Leine 8 Felder hinter dem Rand) und überfallen Spielerkontore auf Revierinseln mit Warnung vorher (25 % der Lagerware), bevorzugt schwach verteidigte Nebeninseln; Heimatinseln nur bei Auftrag oder bei Rohstoffbedarf ohne ungeschützte Nebeninsel (12 min Cooldown pro Spieler); plündern statt Gebäude zu beschießen. Versenkte Schiffe zählt die KI als Verlust (`PirateShipSunk`) | DD-069, DD-070, GDD §19.4, [PirateSystem.md](../design/PirateSystem.md), `Systems/Pirates/PirateShipSystem.cs`, `PirateRaidRules.cs` |
| Piratennest | Handel, Schutzgeld, Angriffsauftrag gegen Gegner | `umgesetzt` | Nest mit Piratenkontor, Hütten, Fischer, Holzfäller, Brennerei, Schmiede und Palisadentürmen in drei Ausbaustufen; am Nest ohne montierte Kanonen: garantiertes Schutzgeld (300 + 1 Taler je Einwohner, 15 min), Auftrag gegen einen anderen Spieler (800 Taler, 20 min), Hehlerware aus dem echten Beutelager zu 70 % des Händlerpreises (Fenster `PirateNestWindow`). Zerstörung bringt die echte Piratenkasse statt pauschaler Taler; Rückkehr per Siedlungsschiff mit Material. Die KI zahlt Schutzgeld, heuert aber keine Piraten an und kauft keine Hehlerware | DD-069, GDD §19.4, [PirateSystem.md](../design/PirateSystem.md), `Systems/Pirates/PirateNestSystem.cs` |
| Kapitulation, Flucht | Weiße Flagge, Waren über Bord | `teilweise` | Weiße Flagge (`surrenderShip`, Einstellung „Bei Piraten ergeben“, Standard an für unbewaffnete Schiffe; Piraten nehmen die Ladung, Schiff 3 min unantastbar). Waren über Bord werfen fehlt noch (bewusst später) | DD-069, [PirateSystem.md](../design/PirateSystem.md), `Systems/Pirates/PirateSurrenderRules.cs` |

## 11. Militär

| Feature | Anno 1602 | Status | So hier | Verweis |
|---|---|---|---|---|
| Landeinheiten | Infanterie, Kavallerie, Musketiere, Kanoniere | `umgesetzt` | Dieselben vier Einheiten mit Konterkreis (Kavallerie gegen Kanoniere, Musketiere gegen Kavallerie, Kanoniere gegen Gebäude), höchstens 99 pro Spieler; freie Bewegung mit Formation (Block/Linie), Angriffsbewegung, Halten, Patrouille und AoE2-Steuerung (V Angriffsbewegung, U Stopp, H Halten, O Formation, Alt + Rechtsklick Patrouille, Rechtsklick ziehen = vordere Reihe); Musketiere und Kanoniere beschießen auch Schiffe, per Rechtsklick gezielt und dem Schiff entlang der Küste folgend; Entlassen gibt 50 % der Waffen zurück | DD-071, DD-077, GDD §17.2, [MilitarySystem.md](../design/MilitarySystem.md), `Systems/Land/` |
| Ausbildung | In der Burg mit Waffen aus dem Lager | `umgesetzt` | Burg, Große Burg und Festung bilden mit Waffen und Talern aus dem Insellager aus: 3/5/8 Einheiten pro Auftrag, 60/45/30 s pro Einheit, Warteschlange bis 5 Aufträge, Abbruch erstattet den Rest; Freischaltung je Einheit nach Bevölkerung | DD-071, GDD §17.3, [MilitarySystem.md](../design/MilitarySystem.md), `Systems/Land/TrainingSystem.cs` |
| Militärbauten | Burg, Große Burg, Festung, Wachtürme, Mauern, Tore | `umgesetzt` | Burg, Große Burg, Festung (schießen nicht, wie Anno), Mauer, Tor, Stadttor, Palisade, Holztor mit Anno-Kosten; Mauern und Palisaden per Linie ziehen, Tore lassen Eigene und Verbündete durch und lassen sich schließen, geschlossene zeigen Torflügel mit rot-weißem Balken. Wachturm (2×2, 300 HP, Reichweite 9, ab 100 Siedlern) auch im Inland, schießt auf feindliche Schiffe und Landeinheiten (zuerst auf den letzten Angreifer), angreifbar und reparierbar, Unterhaltsstaffel ab dem 9. Turm; die KI baut ihn nach Überfällen | GDD §11.10, §17.6, DD-069, DD-071, DD-076 |
| Heilen | Beim Arzt | `umgesetzt` | Einheiten betreten einen eigenen Arzt oder eine eigene Burg und heilen 4 % HP pro Sekunde, Unterhalt ruht, höchstens 8 pro Gebäude; Rechtsklick auf das Gebäude oder „Heal“ im Einheitenfenster | DD-071, [MilitarySystem.md](../design/MilitarySystem.md), `Systems/Land/HealingRules.cs` |
| Transport per Schiff | Truppen ein- und ausladen | `bewusst anders` | Eigenes Truppentransportschiff (12 Plätze) und Kriegsschiffe (4 bzw. 8 Plätze); Handelsschiffe tragen keine Truppen. Ein Rechtsklick genügt, Schiff und Truppen suchen die Verladestelle selbst (eigener Kontor-Steg −30 %), Rechtsklick auf Land lädt aus; sinkt das Schiff, sterben die Truppen an Bord. Grund: klare Rollen der Schiffe und bequemer Transport | DD-072, GDD §17.5, [MilitarySystem.md](../design/MilitarySystem.md), `Systems/Land/EmbarkSystem.cs` |
| Seekampf | Kanonen, längsseits feuern | `umgesetzt` | Bewaffnete Schiffe feuern automatisch auf feindliche Schiffe in Reichweite (andere Teams feindlich, auch KI-Spieler; gleiches Team verbündet; neutrale Händlerschiffe nie), Angriffsbefehl per Rechtsklick; Schaden skaliert mit montierten Kanonen, Schiff sinkt bei 0 HP. Die mittlere KI bewaffnet sich nach Angriffen und baut verlorene Schiffe und Routen wieder auf | DD-065, DD-067, GDD §17.4, `Systems/Maritime/NavalCombatSystem.cs` |
| Insel erobern | Siehe Abschnitt 3 | `bewusst anders` | Einnahme des Kontors mit Einnahme-Leiste statt Bau auf der Ruine (siehe „Territorium erobern“); ein Spieler ohne Siedlung, Schiff und Einheit ist besiegt. Die mittlere KI verteidigt sich nur: Burg und Garnison bei Krieg oder Bedrohung, Schwertkauf ohne eigene Schmiede, Garnison gegen Belagerer, Verwundete zum Heilen; sie greift nicht an. Grund: erster Militärstand, KI-Angriffe folgen später | DD-073, DD-075, GDD §4.5, `Ai/MediumAi.Military.cs` |

## 12. Diplomatie und KI

| Feature | Anno 1602 | Status | So hier | Verweis |
|---|---|---|---|---|
| Verträge | Handelspakt und Frieden; keine Bündnisse | `umgesetzt` | Frieden, Handelspakt, Bündnis (mit Bündnispflicht) und Krieg; Start im Frieden, gleiches Team fest als Bündnis | DD-068, GDD §16.1–16.2, `Systems/DiplomacyRules.cs` |
| Verhältnis und Tribut | Daumen-Anzeige, Tribut verbessert das Verhältnis | `umgesetzt` | Verhältnis 0–100 mit Daumen-Anzeige und offen sichtbaren `+/-`-Faktorzeilen (Basis 50, Handel, Tribut, Hilfslieferungen, geteilte Insel, gemeinsamer Feind) im Diplomatiefenster (Y); Gold-Tribut mit Vorgaben 250 bis 10.000 und Vorschau, Kriegserklärung nur nach Bestätigung mit Folgenliste | DD-068, DD-087, GDD §16.3, `UI/Panels/DiplomacyWindow.cs` |
| Teams | Keine | `umgesetzt` | Teams in der Lobby wählbar; gleiches Team (≠ 0) ist dauerhaft verbündet (Bündnis + Handel, kein Krieg) | DD-068, GDD §16.4, §20.4 |
| KI-Wirtschaft | KI baut Städte und folgt dem Spieler | `umgesetzt` | Mittlere KI nutzt die modellierten Ketten, plant fruchtbarkeitsabhängige Kolonien und betreibt Diplomatie (Gegenangebote, Ultimaten, Kriegsreparationen, Waren-Hilfslieferungen) | GDD §21, DD-049..054, DD-068, `Ai/MediumAi.Diplomacy.cs` |
| KI-Diplomatie und Krieg | Krieg bei Landbedarf, Ansiedlung auf KI-Insel | `umgesetzt` | Ansiedlung auf fremder Insel senkt das Verhältnis; KI bewertet Verträge mit Gegenangeboten, stellt Ultimaten, bietet bei Kriegsführung Frieden gegen Reparationen an und schaltet im Friedensmodus Krieg ab | DD-068, GDD §16.3, §21.4, `Ai/MediumAi.Diplomacy.cs` |
| Gleiche Befehle für KI | – | `umgesetzt` | KI nutzt dieselben Befehle wie Menschen | GDD §21.5 |

## 13. Ereignisse und Katastrophen

| Feature | Anno 1602 | Status | So hier | Verweis |
|---|---|---|---|---|
| Feuer | Häuser brennen, Feuerwehr löscht | `bewusst anders` | Zufällige Brände nur in Wohnhäusern, erst wenn die Feuerwehr freigeschaltet ist und die betroffene Siedlung selbst mindestens 15 Siedler oder höher erreicht. Produktions- und öffentliche Gebäude brennen nur durch Übergreifen, wie in Anno 1602 (DD-081). Danach nach 30 s Übersprung auf Nachbarn und nach 60 s Ruine ohne Bewohner und Waren. So können frühe Siedlungen nicht vor der verfügbaren Gegenmaßnahme brennen. Feuerwehr-Reichweite 15, Löschkarren über die Straße; Kontor, Wege, Brücken, Kai und Felder brennen nicht | DD-049, DD-051, DD-081, GDD §19.1, `Systems/FireSystem.cs` |
| Pest | Arzt hilft | `bewusst anders` | Erst ab freigeschaltetem Arzt (50 Bürger) und nur Häuser ab Bürgern; Anno trifft vermutlich auch niedrigere Stufen. Ausbruch im Wohnhaus, Ansteckung im Umkreis 6, danach 15 min Immunität, −20 Zufriedenheit, kein Wachstum, 10 % Bewohnerverlust pro Minute; endet ohne Arzt nach 4 min. Arzt (ab 50 Bürgern, Reichweite 16, per Straße) schützt und heilt nach 20 s | DD-049, DD-050, GDD §19.2, `Systems/PlagueSystem.cs` |
| Dürre | Felder sterben ab | `offen` | Als allgemeines Ereignis offen; nur als Fluchfolge der Eingeborenen umgesetzt (15 min, Farmen und Plantagen 50 %) | DD-083 |
| Vulkan [NINA] | Ausbrüche zerstören Wege | `offen` | – | – |
| Räuber und Galgen | Räuber überfällt Karren | `offen` | – | – |
| Schatzfund | Beim Bauen 1000 Taler | `offen` | – | – |
| Fundmeldungen | Erzfund und Erkundung als Ereignis | `teilweise` | Erkundung deckt Erz auf, aber ohne eigene Meldung; „Mine erschöpft“ steht in der Ereignisliste | DD-006, DD-064 |

## 14. Bedienung und Komfort

| Feature | Anno 1602 | Status | So hier | Verweis |
|---|---|---|---|---|
| Minimap | Territorien, Schiffe, Klick springt | `bewusst anders` | Zusätzlich Gebäude und Kamerarahmen; Rechtsklick befehligt Schiffe und Einheiten; dreht sich mit der Kamera; zeigt einen Ausschnitt von etwa 160 Feldern um die Kamera (Mausrad zoomt bis zur ganzen Karte, gespeichert); Taste M zeigt die ganze Karte als große Karte. Unten rechts mit Zielkarte, Punkteliste und Ebenen-Schaltern (siehe Neu im Rework „Kartenebenen“) | DD-023, DD-077, DD-087, `client/scripts/UI/Minimap.cs`, `UI/Hud/MapCluster.cs` |
| Kamera | 90°-Drehung, 3 Zoomstufen | `umgesetzt` | 90°-Drehung mit Q/E, Mausrad-Zoom zum Cursor (wie die History Edition) | `client/scripts/Input/CameraRig.cs` |
| Bauen | Kategorien, Drehen, Straßen ziehen, Bereichsvorschau, Kosten | `bewusst anders` | Kategorien, Drehen, Ziehen, Vorschau und Kosten wie in Anno. Straßen bauen Brücken über Flüsse von selbst mit (DD-093). Baumenü aber als Leiste unten mittig (1000 × 212) statt fester Seitenleiste, damit die Insel sichtbar bleibt: 7 Reiter, Karten nach Freischaltstufe, Suche über das Lupen-Symbol, anheftbar mit P, bleibt beim Platzieren offen. Platzieren mit Moduszeile, Fußabdruck grün, rot oder gelb (Regel verletzt), gestrichelter Trägerradius mit Plus oder Kreuz an Rohstoff-Erzeugern, grün markierten versorgten Häusern (DD-099) und fester Infokarte oben links (DD-098) mit Grund, Kosten, Lieferanten in Reichweite, Straßenanschluss und erwarteter Leistung pro Minute | DD-086, DD-087, DD-098, GDD §10.4, §26.3, `UI/Hud/BuildPanel.cs`, `Build/BuildTool.cs` |
| Abreißen | Einzeln oder Rahmen, Rahmen rodet nur Pflanzen | `umgesetzt` | Einzeln; Rahmen für Pflanzen | GDD §10.4 |
| Städte- und Schiffsliste | Listen mit Status | `umgesetzt` | Bevölkerung als Reiter im Wirtschaftsfenster (C): Stufenkarten mit Bewohnern, Bedürfnissen in Prozent, Fortschritt zur nächsten Stufe, „Show houses missing X“ markiert Häuser auf der Karte. Flottenfenster (L) mit Status und Grund, Route, Ladung, Lebenspunkten, Unterhalt, Flottenzahl gegen Limit, Reiter Handelsrouten; Klick wählt, Fadenkreuz springt, Doppelklick benennt um | DD-064, DD-087, `UI/Panels/EconomyWindow.Population.cs`, `UI/Panels/FleetWindow.cs` |
| Statistiken | Bewertungsscreen, Warenübersicht | `umgesetzt` | Wirtschaftsfenster (G) mit den Reitern Goods, Population, Finance und Statistics, für eine Insel oder alle: pro Ware Bestand, Kapazität, Produktion, Verbrauch, Import, Export, Bilanz und Trend, Defizite zuerst, Detail mit Kette, Engpass und Verkäufern; Statistik-Graphen der letzten 30 Minuten; im Client gesammelt | DD-064, DD-087, GDD §26, `UI/Panels/EconomyWindow.cs` |
| Meldungen | Ereignis-Icons, Sprung zum Ort | `umgesetzt` | Hinweise und Ereignisliste (N) mit bis zu 100 Meldungen, Spielzeit und Sprung zum Ort. Offene Probleme stehen oben und zählen am Knopf, bis sie gelöst sind; Filter nach Priorität und Thema, „Show resolved“, Stummschalten pro Art, Detail mit Lösungsliste und der Lösung als Hauptknopf (O01). Neue Meldungen erscheinen oben rechts nach Priorität (siehe Neu im Rework) | DD-064, DD-087, `UI/Panels/EventLogWindow.cs`, `UI/Hud/Notifications.cs` |
| Tempo | 1×, 2×, 4×, Pause; im Mehrspieler nur der Server | `umgesetzt` | Gleich | GDD §22.7 |
| Speichern und Laden | Benennbare Stände, „Fortsetzen“ | `umgesetzt` | Speichern, 3 Autosaves, Fortsetzen, Laden | GDD §23 |
| Umbenennen | Städte, Schiffe | `umgesetzt` | Städte, Schiffe und Marktwagen im Fenstertitel umbenennbar (1–32 Zeichen) | DD-064, `Commands/RenameCommands.cs` |

## 15. Mehrspieler

| Feature | Anno 1602 | Status | So hier | Verweis |
|---|---|---|---|---|
| Spielerzahl | Bis 4 im Netzwerk | `bewusst anders` | Bis 10 Spieler | DD-019 |
| Verbindung | IPX, TCP/IP, Modem | `bewusst anders` | Steam und direktes TCP | DD-002, `docs/technical/Multiplayer.md` |
| Synchronisation | Lockstep ohne Desync-Reparatur | `bewusst anders` | Host-autoritativ, hybride Synchronisation mit Prüfsumme und Reparatur | DD-003, DD-004 |
| KI im Mehrspieler | Unklar | `umgesetzt` | KI-Slots frei wählbar | `State/MatchConfig.cs` |
| Chat | Chat im Spiel | `umgesetzt` | Chat im Spiel mit den Kanälen Alle, Team und Privat (Enter öffnet, Tab wechselt, `/w Name`), Systemzeilen mit Spielzeit bei Beitritt, Abbruch und Rückkehr, Reiter pro Kanal, Kanal-Kennung und Zeichenzähler im Eingabefeld, „N new messages“ statt Mitscrollen (O05); Chat schon in der Lobby vor dem Start (DD-079), Zuschauer mit eigenem Team-Kanal. Der Host verteilt alle Zeilen, Text wird bereinigt und auf 200 Zeichen begrenzt | DD-078, GDD §22.4, `Session/ChatRouter.cs`, `UI/ChatPanel.cs` |
| Mehrspieler-Stände | Nur der Host setzt fort | `umgesetzt` | Host öffnet für den Stand eine Lobby mit gesperrten Einstellungen; Spieler bekommen ihren gespeicherten Platz automatisch (Steam-ID, dann Name) und können vor dem Start wechseln. Wer einen Platz nimmt, wird dieser Spieler; der ursprüngliche Host oder dieselben Steam-Konten sind nicht mehr nötig | GDD §22.8, DD-079, `SeatAssignment.cs` |
| Wiederverbinden | – | `umgesetzt` | Siehe Neu im Rework „Wiederverbinden“: reservierter Slot, automatische Wiederverbindung, Lobby-Option Pausieren/Weiterlaufen | DD-078, GDD §22.9 |

## 16. Sonderbauten und Punktzahl

| Feature | Anno 1602 | Status | So hier | Verweis |
|---|---|---|---|---|
| Denkmal | Goldstatue ab 200 zufriedenen Bürgern | `umgesetzt` | Baubar (2×2, 500 Taler, 10 Ziegel), sobald 30 Spielminuten lang mindestens 200 Bürger oder höher mit Zufriedenheit ab 70 lebten | DD-063, `Systems/MonumentRules.cs` |
| Triumphbogen | Pro besiegtem Gegner | `umgesetzt` | Wird ein Gegner besiegt, erhält jeder Spieler, der eine seiner Siedlungen erobert hat, einen Anspruch (Meldung); höchstens so viele Bögen wie Ansprüche, Neubau nach Abriss erlaubt. 1×3, 1000 Taler, 20 Ziegel, 5 Werkzeug, kein Unterhalt; +100 Punkte je Bogen unter „Siege“; Baumenü zeigt „x/y“ | DD-077, GDD §11.12, `Systems/MonumentRules.cs` |
| Schloss | Ab 1500 Aristokraten | `umgesetzt` | 5×7, Anno-Kosten, einmal pro Spieler; danach dulden Aristokraten 30 Minuten abklingend höhere Steuern | DD-063, GDD §11.12 |
| Kathedrale | Ab 2500 Aristokraten | `umgesetzt` | 4×6, Anno-Kosten, einmal pro Spieler, ersetzt Kirche und Kapelle im Umkreis 22; gleiche Steuertoleranz wie das Schloss | DD-063, GDD §11.12 |
| Zierobjekte und Plätze | Deko und schnellste Wege | `umgesetzt` | Plätze I–III als schnellste Wege, Zierbaum (15 Taler, ab 250 Bürgern) als Deko | DD-058, GDD §11.11 |
| Punktzahl | Aus Gebäuden, Einwohnern, Geld, Fläche, Siegen | `umgesetzt` | Live-Punktzahl aus Gebäuden, Bewohnern, hergestellten Waren, Geld (1 je 1000 Taler), Fläche (1 je 100 Felder) und Siegen (+50 je eroberter Siedlung, Komponente „siege“ im Tooltip) | DD-053, DD-063, DD-073, `Systems/ScoreRules.cs` |
| Editor [NINA] | Szenario- und Karteneditor | `weggelassen` | Kein Editor in 0.0.1 | VerticalSlice „Out of scope“ |

---

## Neu im Rework

Features, die es in Anno 1602 nicht gibt. Sie nutzen dieselben Status wie oben; `bewusst anders` entfällt hier, weil es kein Vorbild gibt. Features, die Anno 1602 hat und die das Rework nur anders löst, stehen weiter in ihrem Bereich oben.

| Feature | Bereich | Status | So hier | Verweis |
|---|---|---|---|---|
| Wiederverbinden | Mehrspieler | `umgesetzt` | Jeder Mitspieler behält seinen Slot (geheimes Token bzw. Steam-ID). Nach einem Abbruch verbindet das Spiel automatisch neu; „Rejoin last match“ funktioniert auch nach einem Neustart. Lobby-Option des Hosts: „Pause and wait“ (Standard, 90 s Countdown, danach „Wait 90 s more“ oder „Continue without X“) oder „Keep running“. Ein Kick gibt den Slot frei | DD-078, GDD §22.9, `Session/PresenceTracker.cs`, `Game/ReconnectOverlay.cs` |
| Bereit-Status in der Lobby | Mehrspieler | `umgesetzt` | Gäste melden sich mit „I'm ready“ bereit (erneuter Klick nimmt es zurück, jeder Platzwechsel setzt es zurück); der Host darf trotzdem starten, der Startdialog nennt, wer nicht bereit ist | DD-085, `Session/LobbyState.cs`, `Menu/MatchSetupScreen.Lobby.cs` |
| Eigene Farbwahl für Gäste | Mehrspieler | `umgesetzt` | Gäste wählen die Farbe ihres eigenen Slots, Farben anderer aktiver Slots sind gesperrt; der Host kann alle Farben ändern, Spielstände behalten ihre Farben | DD-085, `LobbyState.SetColor` |
| Lobby-Details im Browser | Mehrspieler | `umgesetzt` | Lobbyliste mit Karte, Siegbedingung, Spielern und Ping; inkompatible Lobbys ausgegraut mit Grund; Detailansicht mit Kartenvorschau, Regeln und belegten Plätzen vor dem Beitritt | DD-085, `Steam/SteamLobbyService.cs`, `Menu/MultiplayerScreen.cs` |
| Anzeige-Einstellungen für 16:9 und 21:9 | Oberfläche | `umgesetzt` | Fenstermodus, Auflösung, Bildschirmauswahl, UI-Skalierung Automatisch (folgt der Fensterhöhe) oder 80 bis 150 %, Menüinhalt höchstens 1600 px breit | DD-084, DD-085, GDD §26.13, `Core/AppSettings.cs`, `Menu/SettingsScreen.cs` |
| Grafikstufen und sichere Standardwerte | Oberfläche | `umgesetzt` | Low, Medium, High und Ultra, dazu jede Option einzeln (3D-Auflösung, Kantenglättung, Schatten, Kontaktschatten, Modelldetail, Pflanzen, Wasser und Rauch). Erster Start: integrierte Grafik Low, eigene Karte Medium, 60 FPS; Menü 30, Hintergrund 15 (Host 30). Einmaliger Hinweis unter 25 FPS. Beim Herauszoomen wird fließend vereinfacht. Leistungstest `--bench` und `performance-test` in jedem Export | DD-094, GDD §28.12, `Core/GraphicsSettings.cs`, `World/ViewDetail.cs`, `Game/Benchmark.cs` |
| Meldungen nach Priorität | Oberfläche | `umgesetzt` | Oben rechts höchstens 3 Karten, neueste oben, eingestuft als dringend, Warnung oder Info; der Rest sammelt sich in „N more in Events“. Klick springt zum Ort. Dringende bleiben bis zur Lösung oder bis zum Schließen, andere verblassen nach 12 s in die Ereignisliste. Dazu eigene Karten, wenn eine Bedarfsware bald ausgeht. Brand und abgebrannte Gebäude sind dringend, bis Feuer und Ruine weg sind | DD-087, DD-103, `UI/Hud/Notifications.cs` |
| Ereignisliste mit Lösungen | Oberfläche | `umgesetzt` | Ungelöste Meldungen oben, der Zähler am Knopf zählt nur diese; Prioritäts-Chips, Themen-Reiter, „Show resolved“, Stummschalten pro Art. Jede Zeile hat einen Sprung (Go to, Review, Show on map), das Detail nennt Lösungsschritte und bietet die passende Lösung als Hauptknopf. Zusammengefasste Meldungen bleiben offen, bis jedes Gebäude gelöst ist; laufende Brände und Pest erscheinen auch nach Start und Laden | DD-087, DD-103, `UI/Panels/EventLogWindow.cs`, `UI/Hud/HudEvents.cs` |
| Wirtschaftsfenster | Oberfläche | `umgesetzt` | Ein Fenster (G) mit Waren, Bevölkerung, Finanzen und Statistik statt getrennter Finanz-, Städte- und Statistikfenster; Hauptknopf folgt dem gewählten Defizit (z. B. „Go to Sheep Farm“ oder „Build Weaver“); Import und Export pro Insel aus Schiffsladungen abgeleitet | DD-087, `UI/Panels/EconomyWindow.cs` |
| Angeheftete Waren in der Leiste | Oberfläche | `umgesetzt` | Die obere Leiste zeigt angeheftete Waren der Insel unter der Kamera (Standard Holz, Werkzeug, Ziegel, Nahrung, Stoffe, Alkohol) mit Zustand: knapp unter 10 Minuten Verbrauch oder 20 % Kapazität, bald leer, leer und gebraucht, voll. „All goods“ öffnet die Inselübersicht nach Dringlichkeit, dort lässt sich jede Ware an- oder abheften (gespeichert) | DD-087, `UI/Hud/TopBar.cs`, `UI/Hud/StockDropdown.cs`, `Core/AppSettings.cs` |
| Kartenebenen | Oberfläche | `umgesetzt` | Schalter unter der Minimap für Territorium, Handelsrouten und Piratenreviere, Schalter für Fruchtbarkeits-Icons nur auf der großen Karte, gespeichert in den Einstellungen | DD-087, DD-115, `UI/Hud/MapCluster.cs`, `UI/Minimap.cs` |
| Handgemalte Miniaturwelt | Grafik | `umgesetzt` | Einheitlicher Stil für die ganze 3D-Welt: Gelände, Meer, Gebäude aller Stufen, Piraten, Eingeborene, Schiffe, Einheiten, Karren und Effekte. Die Insel liegt auf einer Steilküste hoch über dem Meer, Kai und Hafengebäude stehen auf Inselhöhe mit Kaimauer zum Meer (DD-095), Flüsse stürzen an der Mündung hinab. Testbühne `--art-lab`, Anleitung und Referenzbilder in `docs/art-direction/` | DD-088, DD-089, DD-095, `World/Art/` |
| Kachelraster beim Bauen | Oberfläche | `umgesetzt` | Weiche, gemalte Rasterlinien auf dem Boden, sichtbar solange ein Bauwerkzeug aktiv ist. Einstellung „Always show the tile grid“ (Gameplay) zeigt sie dauerhaft | DD-088 |
| Weiterspielen nach dem Sieg | Spielstart | `umgesetzt` | Siegbildschirm mit Rangliste; „Keep playing“ setzt die Partie ohne Ziel fort (im Mehrspieler nur der Host, eigener Befehl), das Ergebnis bleibt festgehalten | DD-087, `Commands/ContinueMatchCommand.cs`, `Game/MatchControls.cs` |
| Alles laden beim Warentausch | Schiffe | `umgesetzt` | Im Ladefenster füllt „Load all“ freie Laderäume mit den Waren für den nächsten Stopp; Klick 10 t, Shift alles, Strg 1 t, Ziehen zwischen den Seiten; dasselbe Layout beim Freien Händler und an fremden Kontoren | DD-087, `UI/Panels/CargoWindow.cs` |
| Faire Karten | Welt | `umgesetzt` | Identische Startinseln (gedreht), gleiche Abstände, gleich viel Land in der Nähe | DD-016, DD-019 |
| Live-Punkteliste | Oberfläche | `umgesetzt` | Rangliste aller Spieler über der Minimap: fertige Gebäude (1 Punkt je 50 Baumünzen, min. 1) + Bewohner (Pioniere 1, Siedler 2, Bürger 3, Kaufleute 5, Aristokraten 8) + 1 Punkt je hergestellter Ware + Geld und Fläche (DD-063) | DD-053, DD-063, `Systems/ScoreRules.cs`, `UI/Hud/MapCluster.cs` |
| 1–10 Spieler und frei wählbare Weltgröße | Spielstart | `umgesetzt` | Inselanzahl Auto oder 6–80, bis 1000×1000 Kacheln; solo auf riesigen Welten | DD-019 |
| Inselklassen in der Lobby | Spielstart | `umgesetzt` | Kleinste und größte erlaubte Inselklasse wählbar, Teil der Karten-ID | DD-018, DD-019 |
| Gemeinsamer Start | Welt | `umgesetzt` | Mehrere Spieler starten auf einem riesigen Kontinent, faire Sektoren mit eigener Händlerinsel | DD-018 |
| Kartenvorschau und Seed | Spielstart | `umgesetzt` | Live-Vorschau der generierten Karte, Seed eingeben oder würfeln | `client/scripts/Menu/MatchSetupScreen.cs` |
| Bäume pflanzen und roden | Produktion | `umgesetzt` | Spieler pflanzt Bäume, rodet natürlichen Wald im eigenen Gebiet; gerodeter Wald wird Gras | DD-011, DD-012, DD-014 |
| Sichtbare Arbeiter aller Spieler | Bedienung | `umgesetzt` | Träger und Arbeiter aller Spieler sind für alle sichtbar | DD-013 |
| Handelsrouten mit Beständen | Schiffe | `umgesetzt` | Mindestbestand an der Quelle, Höchstbestand am Ziel, mehrere Schiffe pro Route, Warnungen | GDD §14 |
| Schiffsformation und Wegpunkte | Schiffe | `umgesetzt` | Formationsfahrt, Wegpunkt-Warteschlange mit Shift, Kontrollgruppen | GDD §18 |
| Befehle über die Minimap | Bedienung | `umgesetzt` | Rechtsklick auf die Minimap oder große Karte befehligt die Auswahl wie ein Bodenklick: Einheiten laufen, Schiffe fahren, beladene Transporter laden aus (Shift hängt an, Alt patrouilliert) | DD-077, `client/scripts/UI/Minimap.cs` |
| Wirtschafts-Skirmish | Spielstart | `umgesetzt` | Wer zuerst N Siedler hat, gewinnt | GDD §20.2, `Systems/VictorySystem.cs` |
| Weitere Siegbedingungen | Spielstart | `geplant` | Bevölkerung, Vermögen, Militär, Punktzahl | GDD §20.7 |
| Teams und Koop | Mehrspieler | `teilweise` | Teams in der Lobby wählbar, noch ohne Wirkung | GDD §20.4 |
| Bündnisse | Diplomatie | `umgesetzt` | Zusätzlich zu Handelspakt und Frieden, mit automatischem Bündnisfall bei Kriegserklärung | DD-068, GDD §16.1 |
| Friedensmodus | Spielstart | `umgesetzt` | Lobby-Option `PeacefulMode`: deaktiviert Kriegserklärungen und KI-Kriege | DD-068, GDD §20.5, `MatchConfig.PeacefulMode` |
| Klimamodus zufällig oder fair | Welt | `umgesetzt` | Neben Nord/Süd wie Anno: zufällige Plantagenpflanzen pro Insel oder faire Verteilung für jeden Spieler | DD-039 |
| Sichtzustände | Welt | `geplant` | Unerforscht, erforscht, aktuell sichtbar | GDD §3.5 |
| Steam-Lobbys und direktes TCP | Mehrspieler | `umgesetzt` | Steam-Lobby nur zum Finden und Einladen, Mitglieder verbinden sich sofort in die gemeinsame Sitzungslobby; TCP ohne Steam mit derselben Lobby | DD-002, DD-079 |
| Lobby vor dem Start mit Zuschauern | Mehrspieler | `umgesetzt` | Alle treten vor dem Start einer gemeinsamen Lobby bei (TCP und Steam) und chatten. Der Host legt Spielerplätze und „Max connections“ fest und kann alle Einstellungen live ändern; Gäste sehen sie schreibgeschützt. Jeder kommt als Zuschauer, wird automatisch auf einen freien Platz gesetzt und kann wechseln oder zuschauen. Der Host kann Mitglieder zu Zuschauern machen, Zuschauer auf einen freien Platz setzen oder kicken. Der Lobbyname des Hosts erscheint bei allen Gästen (Steam und TCP). Nach dem Start kommen Neue nur als Zuschauer hinein (alle Inseln sichtbar, keine Befehle, eigener Chat-Kanal); freie Plätze werden nie nachbesetzt | DD-079, GDD §22.4, §22.6, `Session/LobbyState.cs`, `Menu/MatchSetupScreen.Lobby.cs` |
| Hybride Synchronisation | Mehrspieler | `umgesetzt` | Host-autoritativ, Prüfsumme, Reparatur einzelner Gäste, Vorhersage eigener Schiffe | DD-003, DD-004 |
| Autosaves | Bedienung | `umgesetzt` | 3 rotierende Autosaves | GDD §23 |
| Verschiebbare Fenster | Bedienung | `umgesetzt` | Alle Spielfenster lassen sich an der Kopfzeile ziehen und behalten den Platz bis zum Ende der Partie; Doppelklick setzt zurück, ein Klick holt das Fenster nach vorne. Auswahl-Panels, Bauleiste und Karte bleiben fest | DD-102, GDD §26.11, `client/scripts/UI/Panels/UiWindow.cs` |
| Leistungs- und Netzwerkanzeige | Bedienung | `umgesetzt` | F7 mit FPS- und Netzwerk-Graphen | `docs/technical/Multiplayer.md` |
| Mehrere Piratencrews | Piraten | `umgesetzt` | 1–3 Crews nach Kartenseite (< 400 / 400–519 / ≥ 520, Plage +1, max. 4; Entwickler-Spawn auch darüber hinaus), gestaffelte Ankunft; jede Crew eigene Fraktion mit Name, Farbe, Wappen, Kasse, Lager, Nest und Verträgen; Reviere dürfen sich überschneiden (umkämpfte Gewässer); Crew gegen Crew kämpft bis 20 % Lebenspunkte, dann Kapitulation und Ladungsübergabe | DD-069, DD-070, [PirateSystem.md](../design/PirateSystem.md) |
| Sichtbares Piratenrevier | Piraten | `umgesetzt` | Revier aus Inselgewässern (Seezonen bis 30 Felder vor der Küste, Nest- und Nachbarinseln bis Wasserbudget und Reichweite), wächst mit jeder Ausbaustufe (Meldung); pro Spieler und Crew erst als ungenauer Gerüchtkreis, nach Erkundung der Nestinsel mit küstenfolgender Grenze; Minimap und große Karte (Schalter gespeichert) mit Füllung, Grenzlinie und zweifarbig schraffierten umkämpften Gewässern, Welt-Overlay, Warnung im Handelsrouten-Editor | DD-069, DD-070, [PirateRevier.md](../design/PirateRevier.md), `Systems/Pirates/PirateRevier.cs`, `World/SeaZones.cs` |
| Faire Piratenwellen | Piraten | `umgesetzt` | Feste, dokumentierte Startladung statt Geld aus dem Nichts; deterministischer Nestplatz möglichst weit weg von Heimatinseln und außerhalb fremder Reviere (Abstufung 60 → 45 → 30 Felder → jede freie Insel, nie besiedelte Inseln; ohne Platz Meldung `PirateNoNestSite` mit Grund), dessen Revier möglichst viele Nebensiedlungen und belebte Seewege der Spieler abdeckt (spürbar, aber durch Kolonien außerhalb bekannter Reviere vermeidbar), dann nahe dem Schwerpunkt der Spielersiedlungen; Spawn am Kartenrand oder an offener See im selben Gewässer; Rückkehr nach 45 min, in der Lobby immer wieder oder begrenzt (Standard 3) | DD-069, DD-070, [PirateSystem.md](../design/PirateSystem.md), [PirateRevier.md](../design/PirateRevier.md) |
| Nest-Ausbaustufen | Piraten | `umgesetzt` | Piratenlager, -versteck und -festung mit mehr HP, Türmen, Hütten und Flottenlimit; Ausbau nur mit echten Ausbaukosten, sonst stagniert das Nest; ungestört Stufe II nach etwa 20–30 min, Stufe III nur mit erfolgreichen Raubzügen (Balance-Test `PirateBalanceTests`) | DD-069, [PirateSystem.md](../design/PirateSystem.md) |
| Hehlerfahrt | Piraten | `umgesetzt` | Piratenschiffe verkaufen Überschuss beim Freien Händler zu dessen Preisen und Lagergrenzen und kaufen fehlendes Material für die Bauliste, auch als reine Einkaufsfahrt; unterwegs friedlich und abfangbar | DD-069, [PirateSystem.md](../design/PirateSystem.md) |
| Piratengebäude | Piraten | `umgesetzt` | Nur für Piraten baubar: Hütte (Stufe `pirates`, keine Steuern), Fischerkate, Holzfällerlager, Schwarzbrennerei, Piratenschmiede, Palisadenturm; mit Arbeitern und echten Rohstoffen | DD-069, [PirateSystem.md](../design/PirateSystem.md) |
| Freundschaft mit Eingeborenen | Eingeborene | `umgesetzt` | Pro Spieler und Stamm, steigt mit jeder gehandelten Tonne; Stufen Fremd, Bekannt, Freund, Vertraut verbessern den Tauschkurs von 1 : 1,5 bis 1 : 2 (angelehnt an das Ansehen aus Anno 1701) | DD-083, [NativeSystem.md](../design/NativeSystem.md) |
| Friedliche Umsiedlung | Eingeborene | `umgesetzt` | Ab Stufe Freund zieht ein Stamm gegen Stoffe, Alkohol und Holz auf einen freien Platz derselben oder einer freien Insel; er baut aus der Bezahlung mit normalen Baukosten neu, das alte Territorium wird frei, die Freundschaft bleibt | DD-083, [NativeSystem.md](../design/NativeSystem.md) |
| Automatische Marktwagen-Routen | Handel | `umgesetzt` | Routen wie bei Schiffen mit Haltestellen auf der Insel des Wagens: eigenes Lager, fremdes Kontor (Handelsmenü), Eingeborenendorf (Tausch mit Guthaben); Warnungen inkl. `NoBarter`, manueller Befehl pausiert. Schiffsrouten haben Dorf-Haltestellen (küstennahes Häuptlingshaus). Im Routen-Editor „New cart“, Wagen zuweisen im Editor oder über „Routes“ im Wagenfenster | DD-083, [NativeSystem.md](../design/NativeSystem.md) |
| Marktkurs pro Ware | Handel | `umgesetzt` | Handelsfenster zeigen den Durchschnittspreis der letzten 100 t aus echten Kontor-Geschäften (höchstens 30 Spielminuten alt), sonst die Preise des Freien Händlers; das Handelsmenü übernimmt den Kurs per Knopf und sagt, ob das Freier-Händler-Schiff den Preis annimmt | DD-100, GDD §15.5, `Systems/MarketRules.cs` |
| Bilanz pro Handelsangebot | Handel | `umgesetzt` | Jedes eigene Angebot zeigt die darüber verkauften oder gekauften Tonnen, die Taler und das letzte Geschäft | DD-108, GDD §15.4, `Systems/TradeOfferRules.cs` |
| Lobby-Option Eingeborene | Spielstart | `umgesetzt` | `NativeMode` Aus/Wenige/Normal/Viele (Standard Normal) als „Natives“ in der Karte „World events“, Anzahl nach geeigneten Inseln (/ 12, / 7, / 4) | DD-083, DD-085, GDD §20.6, `Menu/MatchSetupScreen.cs` |
| Truppentransporter | Militär | `umgesetzt` | Eigenes Schiff `troop_transport` (kleine Werft, ab 200 Siedlern, 12 Truppenplätze, 1 Laderaum, keine Kanonen); Kriegsschiffe tragen 4 bzw. 8 Plätze, Handelsschiffe keine; sinkt es, sterben die Truppen an Bord | DD-072, [MilitarySystem.md](../design/MilitarySystem.md) |
| Automatisches Verladen | Militär | `umgesetzt` | Rechtsklick mit Einheiten auf das eigene Schiff: Das Schiff fährt selbst zur besten Verladestelle (eigener Kai im Umkreis von 2 Feldern um 30 % bevorzugt), die Einheiten laufen hin und steigen ein (wartende ab 4 Feldern); Rechtsklick auf Land mit gewähltem Transporter lädt an der nächsten Anlandestelle aus und schickt die Truppen zum Ziel | DD-072, [MilitarySystem.md](../design/MilitarySystem.md), `Systems/Land/EmbarkPlanner.cs` |
| Freie Landnavigation | Militär | `umgesetzt` | Einheiten und Marktwagen bewegen sich frei mit Radius, geglätteten Wegen ohne Treppen, Formationen und Separation; Mauern und Tore sperren je nach Besitzer; Marker, Ringe und Klicks auf Geländehöhe | DD-074, [LandNavigation.md](../design/LandNavigation.md) |
| Automatische Anfahrt beim Gründen | Bedienung | `umgesetzt` | Ein Klick auf einen fernen Gründungsplatz schickt das Schiff hin, es gründet in Reichweite von selbst. Jeder andere Schiffsbefehl bricht ab. Fehlende Taler und Waren werden sofort mit Menge gemeldet | DD-109, GDD §4.2, `Systems/Maritime/FoundingVoyageSystem.cs`, `client/scripts/Build/BuildTool.cs` |
| Lebensbalken | Bedienung | `umgesetzt` | Lebensbalken über Einheiten, Schiffen und beschädigten Gebäuden; Einnahme-Leiste über belagerten Kontoren | DD-071, DD-073, [MilitarySystem.md](../design/MilitarySystem.md) |
| Entwickler-Szenarien und Debug-Panel | Werkzeuge | `umgesetzt` | 15 Testszenarien (z. B. „midgame“ als Blick mitten in eine normale 6-Spieler-Partie mit drei eigenen Inseln und Handelsrouten, „lategame“ als Leistungsreferenz mit 10 Spielern und rund 3’000 Gebäuden (DD-094), „chains“, „economy2“ mit allen Systemen aus DD-055 bis DD-064, „pirates“ mit gelandeter Crew, „military“ mit Truppen, Transporter und KI-Kontor im Krieg), F8 mit KI-Entscheidungsprotokoll | `Scenarios/ScenarioCatalog.cs` |
| Weidende Tiere | Grafik | `umgesetzt` | Schafe und Kühe laufen auf der Weide um ihre Farm; Anzahl nach Weide-Effizienz (höchstens 6 Schafe oder 4 Kühe), ab 80 % mit Lamm oder Kalb. Pausiert oder brennend: Tiere gehen heim. Reine Darstellung | DD-091, GDD §25.4, `client/scripts/World/HerdRenderer.cs` |
| Tag/Nacht-Zyklus und Wetter | Grafik | `umgesetzt` | Ein Tag dauert 40 Minuten Spielzeit: Morgenlicht, heller Tag, goldene Stunde, Sonnenuntergang, Mondnacht mit hellen Fenstern und Lichtinseln. Dazu ab und zu Regen mit Pfützen, Nebel (vor allem morgens) und selten Sturm mit Blitzen, brechenden Wellen und Brandung, kein Winter. Beides kombiniert sich frei, ist für alle Spieler gleich und in den Einstellungen getrennt abschaltbar. Reine Darstellung ohne Wirkung auf Regeln, ohne Ton. Im Debug-Panel (F8) lassen sich Tageszeit, Wetter und Presets direkt umschalten | DD-117, GDD §25.1, §25.5, `client/scripts/World/Atmosphere/` |

## Abweichungen ohne Entscheidung

Zurzeit keine. Am 18.12.2026 wurden alle offenen Punkte entschieden (DD-024 bis DD-034, DD-043).

## Quellen

Die Angaben zu Anno 1602 stammen aus diesen Quellen. Viele Zahlen sind Spielermessungen und mit Vorsicht zu lesen.

- [Deutsches Handbuch](https://www.mogelpower.de/manuals/Anno_1602_Handbuch.pdf)
- [Anno 1602 FAQ/Strategy Guide (anno-capsu)](https://anno-capsu.netlify.app/1602/)
- [GameStar Tipps 06/1998](https://download.gamestar.de/public/33500/33587/06_1998_tipps_anno1602.pdf)
- [Anno Union: History Edition](http://www.anno-union.com/devblog-anno-1602-history-edition/)
- [ComputerBase: Klassiker Anno 1602](https://www.computerbase.de/2018-07/klassiker-anno-1602-1998/)
- [AnnoZone-Wiki: Eingeborene](https://www.annozone.de/wiki-anno1602/record/8-eingeborene/)
- [Tim Howgego: Pirates and Natives](https://timhowgego.wordpress.com/anno_1602/gameplay/pirates_natives/)

Nicht belegt sind: Laderäume pro Schiffstyp, die genauen Schwierigkeitsstufen, die Startladung, Bankrott-Regeln, die Häufigkeit von Katastrophen und die Abriss-Erstattung.
