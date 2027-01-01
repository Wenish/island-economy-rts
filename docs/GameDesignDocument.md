# Island Economy RTS – Game Design Document

| Property | Value |
|---|---|
| Project | Island Economy RTS |
| Studio | Voxel Core Lab GmbH |
| Version | 1.25 |
| Status | Initial Game Design |
| Genre | City Builder / Economy-driven RTS |
| Setting | Early 17th Century |
| Platforms | Windows, macOS, Linux |
| Distribution | Steam |
| Game Engine | Godot 4 |
| Multiplayer | Steam Crossplay |

---

# 1. Game Overview

## 1.1 Game Vision

Island Economy RTS ist ein klassisches wirtschaftsorientiertes Aufbau-Strategiespiel, welches sich stark an den Spielmechaniken von ANNO 1602 orientiert.

Der Spieler beginnt mit einem Schiff, einer begrenzten Menge an Ressourcen und einer unbesiedelten Inselwelt.

Durch die Gründung von Siedlungen, den Aufbau komplexer Produktionsketten, die Erfüllung von Bevölkerungsbedürfnissen und den Handel entwickelt der Spieler seine kleinen Siedlungen zu grossen, wohlhabenden Städten.

Unterschiedliche Inseln verfügen über unterschiedliche natürliche Ressourcen, Fruchtbarkeiten und strategische Eigenschaften.

Dadurch entsteht die Notwendigkeit, mehrere Inseln zu besiedeln, diese wirtschaftlich zu spezialisieren und über automatisierte Handelsrouten miteinander zu verbinden.

Die Wirtschaft und Stadtentwicklung stehen im Mittelpunkt des Spiels. Militärische Auseinandersetzungen, Diplomatie und maritime Konflikte ergänzen das wirtschaftliche Gameplay.

Das Spiel soll die wirtschaftliche Komplexität und das gemütliche Spielgefühl klassischer Aufbaustrategiespiele erhalten und gleichzeitig eine moderne Benutzeroberfläche, responsive Steuerung und zuverlässigen Multiplayer bieten.

## 1.2 Game References

### ANNO 1602

Primäre Referenz für:

- Inselbesiedlung
- Stadtentwicklung
- Bevölkerungsstufen
- Bevölkerungsbedürfnisse
- Produktionsketten
- Warenwirtschaft
- Inselbezogene Lagerbestände
- Handelsrouten
- Schifffahrt
- Steuersystem
- Betriebskosten
- Fruchtbarkeitssystem
- Diplomatie
- Endlosspiel
- Wirtschaftliche Konkurrenz

Welche Anno-1602-Funktionen umgesetzt, geplant oder bewusst anders gelöst sind, zeigt die [Funktionsübersicht](research/Anno1602-FeatureMatrix.md).

### Age of Empires II

Sekundäre Referenz für:

- Responsive Einheitensteuerung
- Gruppenauswahl
- Kontrollgruppen
- Militärisches Micro-Management
- Direkte Bewegungsbefehle
- Zuverlässiges Pathfinding

Die Referenzen dienen ausschliesslich als Orientierung für das Game Design.

Das Spiel erhält eine eigenständige visuelle Identität, eigene Assets, eigene Balancing-Werte und eine eigene Marke.

## 1.3 Game Properties

| Property | Value |
|---|---|
| Genre | Economy-driven City Builder RTS |
| Perspective | Isometric 3D |
| Setting | Early Modern Period |
| World Type | Island Archipelago |
| Playable Cultures | 1 |
| Population Tiers | 5 |
| Singleplayer | Yes |
| Online Multiplayer | Yes |
| Cooperative Multiplayer | Yes |
| Cross-platform Multiplayer | Yes |
| AI Opponents | Yes |
| Maximum Players | 4, provisional |
| Game Modes | Continuous Game, Skirmish |
| Business Model | TBD |

## 1.4 Design Pillars

### Economy First

Die Wirtschaft ist das zentrale Spielsystem.

Der wirtschaftliche Erfolg eines Spielers basiert auf funktionierenden Produktionsketten, effizienten Transportwegen, zufriedenen Einwohnern und nachhaltigen Finanzen.

Militärische Stärke entsteht als Resultat wirtschaftlicher Leistungsfähigkeit.

### Living Cities

Städte sollen lebendig wirken.

Einwohner, Marktplätze, Handwerker, Transportwagen, Produktionsgebäude und Schiffe stellen die wirtschaftlichen Aktivitäten innerhalb der Spielwelt sichtbar dar.

### Population-driven Progression

Die Entwicklung der Bevölkerung ist das zentrale Progressionssystem.

Neue Gebäude und wirtschaftliche Möglichkeiten werden durch Bevölkerungswachstum und höhere Bevölkerungsstufen freigeschaltet.

### Meaningful Island Specialization

Nicht jede Insel kann sämtliche Waren effizient produzieren.

Die geografischen Eigenschaften einer Insel beeinflussen ihre wirtschaftliche Rolle.

Spieler müssen entscheiden, welche Inseln besiedelt und wie diese spezialisiert werden.

### Maritime Logistics

Schiffe und Handelsrouten verbinden die einzelnen Inselwirtschaften.

Der Transport von Waren zwischen Inseln ist ein zentraler Bestandteil des Gameplays und keine abstrakte Hintergrundmechanik.

### Relaxing but Challenging

Das Spiel soll ein ruhiges und gemütliches Spielgefühl bieten.

Gleichzeitig sollen wirtschaftliche Entscheidungen, begrenzte Ressourcen, steigende Bevölkerungsbedürfnisse und konkurrierende Spieler langfristige strategische Herausforderungen erzeugen.

### Responsive Controls

Schiffe und militärische Einheiten müssen sich direkt, präzise und vorhersehbar steuern lassen.

Die Steuerung darf niemals unnötig gegen den Spieler arbeiten.

### Classic Gameplay, Modern Technology

Die wirtschaftliche Tiefe klassischer Aufbaustrategiespiele bleibt erhalten.

Grafik, Benutzeroberfläche, Performance, Einheitensteuerung und Multiplayer werden modern umgesetzt.

---

# 2. Core Gameplay Loop

1. Inselwelt erkunden.
2. Geeignete Insel identifizieren.
3. Kontor errichten.
4. Erste Siedlung gründen.
5. Grundversorgung aufbauen.
6. Wohnhäuser errichten.
7. Bevölkerung wachsen lassen.
8. Bedürfnisse der Bevölkerung erfüllen.
9. Höhere Bevölkerungsstufen erreichen.
10. Neue Gebäude und Produktionsketten freischalten.
11. Weitere Inseln besiedeln.
12. Inselübergreifende Handelsrouten etablieren.
13. Wirtschaft und Finanzen optimieren.
14. Handel und Diplomatie mit anderen Spielern betreiben.
15. Eigene wirtschaftliche und territoriale Interessen verteidigen.
16. Städte weiterentwickeln.

Dieser Kreislauf wiederholt und erweitert sich während der gesamten Partie.

## 2.1 Macro Gameplay

Das Macro Gameplay umfasst:

- Stadtplanung
- Wirtschaftliche Entwicklung
- Ressourcenmanagement
- Bevölkerungswachstum
- Produktionsplanung
- Inselbesiedlung
- Handelsrouten
- Finanzmanagement
- Diplomatie
- Strategische Expansion

## 2.2 Micro Gameplay

Das Micro Gameplay umfasst:

- Direkte Schiffssteuerung
- Manuelles Be- und Entladen von Schiffen
- Optimierung einzelner Produktionsketten
- Gezielte Warenverteilung
- Militärische Einheitensteuerung
- Positionierung von Schiffen
- Navigation und Erkundung
- Taktische Kampfentscheidungen

## 2.3 Game Pacing

Der wirtschaftliche Aufbau soll ein ruhiges und langfristig orientiertes Spieltempo besitzen.

Die Entwicklung einer grossen Stadt soll sich wie eine langfristige Errungenschaft anfühlen.

Militärische Auseinandersetzungen dürfen aktiver sein, ohne das gesamte Spiel in ein hektisches kompetitives RTS zu verwandeln.

---

# 3. World and Island System

## 3.1 World Structure

Die Spielwelt besteht aus einer zusammenhängenden Inselgruppe, welche vollständig über das Meer erkundet werden kann.

Alle Spieler befinden sich innerhalb derselben Spielwelt.

Die Welt enthält:

- Grosse Inseln
- Kleine Inseln
- Küstenregionen
- Strände
- Wälder
- Gebirge
- Flüsse (DD-016)
- Landwirtschaftliche Flächen
- Rohstoffvorkommen
- Offenes Meer

## 3.2 Island Properties

Jede Insel besitzt eigene Eigenschaften.

Dazu gehören:

- Island ID
- Island Name
- Size
- Buildable Area
- Coastline
- Terrain Types
- Fertilities
- Natural Resources
- Mineral Deposits
- Settlements
- Territorial Ownership

Inseln sollen unterschiedliche wirtschaftliche und strategische Vorteile bieten.

## 3.3 Climate and Fertility

Inseln verfügen über unterschiedliche klimatische Bedingungen und landwirtschaftliche Fruchtbarkeiten.

Vorgesehene Fruchtbarkeiten:

| Fertility | Purpose |
|---|---|
| Grain | Nahrungsmittelproduktion |
| Grapes | Weinproduktion |
| Sugarcane | Alkoholproduktion |
| Tobacco | Tabakwaren |
| Spices | Handels- und Konsumwaren |
| Cotton | Textilproduktion |
| Cocoa | Luxuswaren |

Grundlegende Landwirtschaft und natürliche Ressourcen können abhängig vom Inseltyp verfügbar sein.

Nicht jede Insel soll sämtliche Fruchtbarkeiten besitzen.

Dadurch werden Expansion und Warenverkehr zwischen Inseln zu notwendigen Bestandteilen der Wirtschaft.

Getreide braucht wie die anderen Pflanzen eine Insel mit Getreide-Fruchtbarkeit; anders als in Anno 1602 wächst Korn nicht überall. Weiden für Rinder und Schafe gehen auf jeder Insel (DD-025).

Fruchtbarkeit ist ja/nein pro Pflanze und Insel; eine 50-%-Stufe gibt es nicht (DD-041).

### Klimamodus (DD-039)

Die Lobby wählt, wie die Plantagenpflanzen (Tabak, Wein, Zuckerrohr, Kakao, Baumwolle, Gewürze) auf die Inseln verteilt werden. Der Modus ist Teil der Karten-ID.

| Modus | Verteilung |
|---|---|
| Nord/Süd | Wie Anno 1602. Nördliche Kartenhälfte: Tabak, Wein, Zuckerrohr. Südliche Hälfte: Kakao, Baumwolle, Gewürze. Jede Insel bekommt eine Auswahl aus ihrer Zone. |
| Zufällig | Keine Zonen. Jede Insel bekommt eine zufällige Auswahl aus allen Plantagenpflanzen. |
| Fair | Keine Zonen. Jeder Spieler erreicht jede Plantagenpflanze in vergleichbarer Entfernung von seiner Startinsel. |

Getreide hängt in allen Modi von der Inselfruchtbarkeit ab.

## 3.4 Natural Resources

Die Inseln erhalten zusammenhängende Gebirge (DD-006). Der Steinbruch liegt im Fels (DD-008). Die Eisenmine liegt im eisenhaltigen Fels. Karren holen das Erz nur über eine Straße direkt am Stolleneingang ab (DD-007). Der Arbeiter geht zur Abbaustelle und bringt das Material zurück.

Gebirge wachsen mit der Insel: Hauptberge großer Inseln sind 7–11 × 8–12 Felder groß und wirken etwa 6 Felder hoch (DD-090). Ihre Ränder bestehen aus geraden Flanken, damit Steinbruch und Minen an jede Seite passen. Jede Startinsel hat mindestens 3 Plätze für Erzminen und 2 für Steinbrüche.

Natürliche Ressourcen umfassen:

- Forests
- Fish
- Wildlife
- Stone Deposits
- Iron Ore Deposits
- Gold Deposits
- Fertile Land

Rohstoffvorkommen können abhängig von ihrem Typ erschöpfbar oder erneuerbar sein. Eisenberge sind endlich: kleiner Berg 80 t, großer Berg (ab 28 Felsfeldern) 240 t, die alle Erzminen auf dem Berg gemeinsam abbauen; Gold ist unerschöpflich, höchstens 8 Goldminen pro Berg (DD-056, §8.11).

Gras und Wald haben grünen oder braunen Boden (DD-057): braune Flecken bedecken 25 % (große Inseln) bis 35 % (kleine Inseln), nie Strand oder Fels; faire Startinseln erhalten dasselbe Muster gedreht. Felder auf braunem Boden wachsen 1,5-mal langsamer (§8.18).

Wälder sollen durch geeignete Produktionsgebäude regeneriert werden können.

Inseln können kleine Flüsse haben (DD-016). Ein Fluss ist eine Kachel breit und kommt immer aus einem See oder von einer Quelle am Fuß eines Gebirges (DD-166). Er endet im Meer, auf großen Inseln kann er vorher durch einen See fließen (Berg, See, Meer). Ein Fluss darf sich teilen, ein See mehrere Abflüsse haben; meist ist es einer. Trennen sie eine Insel, behält die Hafenseite mindestens die Hälfte des Baulands und das Eisen, die andere Seite mindestens 15 %. Seen sind nicht bebaubar, nicht begehbar und haben keine Brücken. Sie sind unregelmäßig geformt, weder rund noch viereckig, und passen sich Berg und Küste an. Größe nach Inselklasse: winzig 12, klein 12–18, mittel 15–25, groß 20–32, riesig 28–45 Kacheln. Man sieht dem Wasser die Fließrichtung an. Ein Fluss ist nicht schiffbar und nicht bebaubar; Straßen, Fußgänger und Karren queren ihn nur über eine Brücke, die beim Straßenziehen von selbst entsteht (DD-093, §9.2). Wirtschaftlich nutzt nur die Wassermühle einen Fluss (DD-057, §8.4). Anzahl der Mündungen je Insel zufällig nach Größe: winzig 0–1, klein 1–2, mittel 1–3, groß 2–3, riesig 3–5.

Die genauen Regeln zur Erschöpfung und Regeneration werden im Balancing definiert.

## 3.5 World Exploration

Die Spielwelt wird primär durch Schiffe erkundet. Die Erkundung einer Insel enthüllt für den jeweiligen Spieler ihre Fruchtbarkeiten und die Lage der Erzvorkommen in den Bergen (DD-006).

Vorgesehene Sichtzustände:

- Unexplored
- Explored
- Currently Visible

Bereits entdeckte Inseln bleiben auf der Weltkarte sichtbar.

Aktuelle Informationen über gegnerische Aktivitäten können abhängig von den Sichtregeln verborgen bleiben.

## 3.6 World Generation

Die Architektur soll sowohl vordefinierte als auch prozedural generierte Karten unterstützen.

Für die erste Version werden reproduzierbare, vordefinierte Karten benötigt.

Prozedurale Kartengenerierung kann anschliessend ergänzt werden.

Generierte Karten müssen anhand eines Seeds reproduzierbar sein.

Es soll zwei Arten generierter Karten geben (DD-016): faire Karten, bei denen gespiegelte Inseln identisch sind (Form, Gebirge, Flüsse), und zufällige Karten, bei denen alle Varianten möglich sind, damit Spielrunden möglichst unterschiedlich werden. Beim Erstellen eines Matches ist die zufällige Karte vorausgewählt (DD-164).

Inselformen (DD-018): Neben rundlichen Inseln erzeugt der Generator an Anno 1602 angelehnte Formen: Bucht/Hufeisen, Halbinseln/Landzungen, Doppelinsel/Hantel, Sichel/langgezogen und weitere interessante Typen. Inseln bleiben immer spielbar: Landzungen und Landbrücken sind breit genug zum Bauen, die Küste franst nicht wild aus.

Inselgrößen, Spielerzahl und Weltgröße (DD-019, ersetzt die Größenangaben aus DD-018): Fünf Inselklassen nach Anno 1602: Winzig ca. 350–550, Klein ca. 700–1000, Mittel ca. 1200–1700, Groß ca. 2100–2900, Riesig ca. 4600–6200 Landkacheln. In der Lobby wählt man kleinste und größte Klasse. Startinseln haben die Klasse Groß; ist die größte erlaubte Klasse kleiner, schrumpfen sie mit. Ein gemeinsames Festland wächst mit der Spielerzahl (rund 2300 Land je Spieler). Generierte Karten gibt es für 1 bis 10 Spieler, auch allein auf einer extrem großen Welt. Mehrere riesige Inseln können über die Karte verteilt sein. Die Weltgröße folgt der Inselanzahl: „Auto“ aus der Spielerzahl (4 Spieler ≈ 20 Inseln) oder fest 6–80 Inseln, bis etwa 1000×1000 Kacheln; Karten sind quadratisch, solo „Auto“ ergibt 60 Inseln. Faire Karten mit 5–10 Spielern haben identische Startinseln mit gleichen Abständen und gleich viel Land in der Nähe statt einer gespiegelten Welt.

Inselgrößen (DD-018): Klein, Mittel, Groß und Riesig. In der Lobby wählt man die kleinste und die größte erlaubte Größenklasse; die Einstellung ist Teil der Karten-ID. Eine riesige Insel bietet bis zu 4 Spielern Platz, um problemlos nebeneinander zu bauen. Ist Riesig erlaubt, können mehrere Spieler auf derselben riesigen Insel starten (Häfen weit auseinander, faire Abstände); zusätzlich gibt es neutrale riesige Inseln zum Expandieren. Wählbar sind als kleinste Insel Klein, Mittel oder Groß und als größte Mittel, Groß oder Riesig (Standard Klein bis Groß). Ist die größte Klasse Mittel, sind auch die Startinseln mittelgroß. Ist Riesig erlaubt, liegt immer ein riesiger Kontinent in der Kartenmitte; der Lobby-Schalter „Gemeinsamer Start“ legt fest, ob die Spieler dort zusammen starten. Auf einem fairen gemeinsamen Kontinent hat jeder Spielersektor eine eigene kleine Händlerinsel; Flüsse: 1–2 je Spielerbereich, keiner schneidet einen Spielerbereich quer durch.

## 3.7 Map Balance

Karten für kompetitive Partien sollen vergleichbare Ausgangsbedingungen gewährleisten.

Dabei müssen insbesondere berücksichtigt werden:

- Verfügbare Bauflächen
- Entfernung zwischen Startpositionen
- Grundlegende Ressourcen
- Zugang zu Fruchtbarkeiten
- Zugang zu weiteren Inseln
- Maritime Engstellen
- Strategische Positionen

Faire Ausgangsbedingungen erfordern keine vollständig symmetrische Inselwelt.

Auf gespiegelten Karten erhalten gespiegelte Inseln dieselben Flüsse (DD-016).

---

# 4. Island Settlement and Territory

## 4.1 Starting Conditions

Jeder Spieler beginnt mit:

- Einem kleinen Handelsschiff
- Einer konfigurierbaren Menge an Goldmünzen
- Einer begrenzten Menge an Holz
- Einer begrenzten Menge an Werkzeugen
- Einer grundlegenden Versorgung mit weiteren Startwaren

Die Startbedingungen können in der Match-Konfiguration angepasst werden.

Das Standard-Startkapital beträgt 8.000 Taler, „Reich“ 20.000 (DD-024).

## 4.2 Founding a Settlement

Um eine neue Siedlung zu gründen, muss der Spieler:

1. Eine geeignete Insel entdecken.
2. Eine gültige Küstenposition erreichen.
3. Die notwendigen Baumaterialien besitzen.
4. Ein Kontor errichten.

Das Kontor stellt die erste wirtschaftliche Infrastruktur einer neuen Siedlung dar.

Das Kontor belegt 3×3 Felder und steht immer mit seiner Kaiseite zum Wasser (DD-021). Die vordere Reihe
(3 Felder) ist der Steg, die hinteren 2×3 Felder sind das Kontorgebäude (DD-037). Das Gebäude steht ganz auf
bebaubarem Land; jedes Stegfeld ist Strand oder freies Meer, der Steg liegt also immer am Strand. Vor dem Steg liegt
mindestens eine Meerkachel zum Anlegen. Flüsse und Seen zählen nicht. Stegfelder im Wasser sperren den
Schiffsverkehr und erscheinen als Holzsteg auf Pfählen (DD-022). Beim Gründen rastet das Kontor
an der nächsten passenden Küstenstelle ein und dreht sich automatisch zum Wasser; an Landspitzen wechselt R zwischen
den möglichen Wasserseiten. Schiffe legen vor der Kaiseite an.

Der Platz darf beliebig weit vom Schiff entfernt sein: Das Schiff fährt selbst hin und gründet, sobald es höchstens
12 Felder entfernt ist. Jeder andere Befehl an das Schiff bricht das ab. Fehlen Taler oder Baumaterial an Bord, meldet
das Spiel die fehlenden Mengen sofort und das Schiff fährt nicht los (DD-109).

Es ermöglicht:

- Warenlagerung
- Warenimport
- Warenexport
- Be- und Entladen von Schiffen
- Gebäudebau
- Territoriale Kontrolle

Ein Kontor lässt sich abreißen, sobald auf der Insel keine anderen eigenen Gebäude mehr stehen. Damit gibt der Spieler die Insel auf (DD-026).

## 4.3 Territory Expansion

Der kontrollierte Baubereich wird durch Kontore und Marktplätze erweitert.

Gebäude können grundsätzlich nur innerhalb des eigenen kontrollierten Bereichs errichtet werden.

Die territoriale Expansion erfolgt durch die Errichtung weiterer Marktplätze innerhalb beziehungsweise angrenzend an bestehende kontrollierte Gebiete.

Wie in Anno 1602 ist das Gebiet ein Kreis um die Mitte des Gebäudes: Kontor Reichweite 16, Marktplatz 15, nie über die eigene Insel hinaus (DD-035, DD-036).

Für einen neuen Marktplatz reichen 3 Felder seines Grundrisses im eigenen Gebiet. Die übrigen Felder müssen frei und unbeansprucht sein (DD-106).

## 4.4 Shared Islands

Mehrere Spieler können unterschiedliche Gebiete derselben Insel kontrollieren. Generierte Karten können riesige Inseln enthalten, auf denen bis zu 4 Spieler nebeneinander bauen und auch gemeinsam starten können (DD-018).

Jeder Spieler besitzt dabei:

- Eigene Gebäude
- Eigene Lagerbestände
- Eigene Bevölkerung
- Eigene wirtschaftliche Infrastruktur
- Eigene territoriale Grenzen

Waren werden nicht automatisch zwischen verschiedenen Spielern geteilt.

## 4.5 Territory Conflict

Überlappende territoriale Ansprüche müssen durch eindeutige Spielregeln verhindert oder aufgelöst werden.

Militärische Konflikte können zur Zerstörung oder Eroberung territorial relevanter Gebäude führen.

Eroberung geschieht durch Einnahme des Kontors (DD-073): Im Krieg füllen eigene Landeinheiten in 4 Feldern Umkreis eine Einnahme-Leiste (0–100); Verteidiger in 6 Feldern oder ein intakter Wachturm, eine Burg oder Festung des Verteidigers in 12 Feldern blockieren sie, und sie fällt dann wieder. Bei 100 wechselt die ganze Siedlung mit Gebäuden, Bewohnern, Lager, Marktplätzen, Marktwagen und Handelsangeboten den Besitzer und damit auch ihr Territorium. Nicht im Friedensmodus, nie bei Piraten. Vollständige Regeln in [MilitarySystem.md](design/MilitarySystem.md).

---

# 5. Population System

## 5.1 Population Model

Die Bevölkerung wird primär auf Ebene einzelner Wohnhäuser simuliert.

Jedes Wohnhaus besitzt:

- Population Tier
- Current Residents
- Maximum Residents
- Happiness
- Tax Income
- Goods Supply
- Service Coverage
- Upgrade Eligibility

Einwohner müssen nicht als vollständig eigenständige Simulationseinheiten existieren.

Visuell dargestellte Einwohner dienen primär der Präsentation einer lebendigen Stadt.

Wie in Anno 1602 hat jeder Betrieb eine feste Arbeiterzahl. Sie zählt zur angezeigten Gesamt-Einwohnerzahl, beeinflusst aber weder die Produktion noch Freischaltungen, Steuern oder Siegbedingungen (DD-032).

Wirtschaftlich relevante Transporteinheiten, Schiffe und Militäreinheiten werden hingegen als eigenständige Gameplay-Entitäten simuliert.

## 5.2 Population Growth

Neue Einwohner ziehen automatisch in verfügbare Wohnhäuser ein, sofern ihre grundlegenden Bedürfnisse ausreichend erfüllt werden.

Bevölkerungswachstum wird beeinflusst durch:

- Verfügbaren Wohnraum
- Nahrungsmittelversorgung
- Zufriedenheit
- Steuern
- Öffentliche Dienstleistungen
- Bevölkerungsstufe

Eine unzureichende Versorgung kann zu Bevölkerungsverlust führen.

Auswanderung und Verfall (DD-059): Liegt die Zufriedenheit eines Hauses 120 s lang unter 30, ziehen pro Bevölkerungsintervall (60 s) 10 % der Bewohner aus (aufgerundet, mindestens 1), bis auf 0. Ein leeres Haus verfällt nach 300 s zur Ruine. Häuser mit Pest und Siedlungen ohne fertigen Marktplatz sind ausgenommen.

## 5.3 Population Tiers

Das Spiel besitzt fünf Bevölkerungsstufen.

| Tier | English Name | German Name |
|---|---|---|
| 1 | Pioneers | Pioniere |
| 2 | Settlers | Siedler |
| 3 | Citizens | Bürger |
| 4 | Merchants | Kaufleute |
| 5 | Aristocrats | Aristokraten |

Ein Haus fasst wie in Anno 1602 höchstens 2 Pioniere, 6 Siedler, 15 Bürger, 25 Kaufleute oder 40 Aristokraten (DD-045).

### Tier 1 – Pioneers

Die erste Bevölkerungsstufe.

Pioniere benötigen eine grundlegende Nahrungsmittelversorgung und Zugang zur wirtschaftlichen Infrastruktur der Siedlung.

Sie ermöglichen den Aufbau einer einfachen Grundwirtschaft.

### Tier 2 – Settlers

Siedler besitzen zusätzliche Bedürfnisse und ermöglichen den Aufbau weiterführender Produktionsketten.

Neue wirtschaftliche Möglichkeiten umfassen unter anderem die Herstellung zusätzlicher Baumaterialien, Werkzeuge und Konsumwaren.

### Tier 3 – Citizens

Bürger stellen höhere Anforderungen an Warenversorgung, Bildung, Unterhaltung und öffentliche Dienstleistungen.

Die Stadt entwickelt sich zu einem bedeutenden wirtschaftlichen Zentrum.

### Tier 4 – Merchants

Kaufleute benötigen hochwertige Konsumwaren und eine zuverlässige öffentliche Infrastruktur.

Ihre Versorgung erfordert in der Regel mehrere spezialisierte Inseln und funktionierende Handelsrouten.

### Tier 5 – Aristocrats

Aristokraten stellen die höchste Bevölkerungsstufe dar.

Sie benötigen komplexe Luxuswaren, umfangreiche Dienstleistungen und eine hochentwickelte Wirtschaft.

Sie ermöglichen die Errichtung repräsentativer Gebäude und monumentaler Bauwerke.

## 5.4 Population Needs

Jede Bevölkerungsstufe besitzt unterschiedliche Bedürfnisse.

Bedürfnisse werden in folgende Kategorien unterteilt:

- Basic Goods
- Consumer Goods
- Luxury Goods
- Religion
- Education
- Entertainment
- Healthcare
- Public Infrastructure

## 5.5 Progression Requirements

Die folgende Tabelle beschreibt das vorläufige Progressionsmodell.

Die angegebenen Waren und Dienstleistungen sind kumulative Voraussetzungen für die jeweilige Entwicklung.

| Tier | Progression Goods | Progression Services |
|---|---|---|
| Pioneers | Food | Marketplace |
| Settlers | Cloth | Chapel |
| Citizens | Alcohol, Spices or Tobacco Products | Tavern, School |
| Merchants | Spices, Tobacco Products, Cocoa | Church, Public Bath |
| Aristocrats | Fine Clothes, Jewellery | College, Theatre |

Es wird zwischen dauerhaften Versorgungsbedürfnissen und zusätzlichen Aufstiegsvoraussetzungen unterschieden.

Die Stufen 4–5 folgen Anno 1602 (DD-046): Bürger steigen mit Kakao, Kirche und Badehaus zu Kaufleuten auf; Kaufleute mit Kleidung, Schmuck, Hochschule und Theater zu Aristokraten. Kaufleute verbrauchen Nahrung, Stoffe, Alkohol, Gewürze, Tabakwaren und Kakao; Aristokraten Nahrung, Alkohol, Gewürze, Tabakwaren, Kakao, Kleidung und Schmuck. Hausaufstieg kostet Baumaterial wie Anno (Kaufleute 3 Holz, 9 Ziegel, 3 Werkzeug; Aristokraten 3/12/3). Alle Freischaltungen folgen der Anno-1602-Tabelle. Mengen und Steuern stehen in `Content/Data/tiers.json`.

Stufe 3 ist festgelegt (DD-040): Siedler steigen zu Bürgern auf mit Alkohol, mindestens einer der Waren Gewürze oder Tabakwaren, Wirtshaus und Schule (zusätzlich zu Nahrung, Stoffen, Marktplatz, Kapelle). Bürger verbrauchen Nahrung, Stoffe, Alkohol, Tabakwaren und Gewürze.

Das Wirtshaus ist wie in Anno 1602 ein reines Versorgungsgebäude ohne eigenen Alkoholverbrauch; Alkohol bekommen die Bewohner über den Marktplatz. Freigeschaltet ab 50 Siedlern, Reichweite 12 (DD-043).

## 5.6 Residence Upgrades

Wohnhäuser können zur nächsten Bevölkerungsstufe aufsteigen.

Voraussetzungen:

- Ausreichende Warenversorgung
- Ausreichende Service Coverage
- Definierte Mindestzufriedenheit
- Geeignete Steuereinstellungen
- Verfügbare Baumaterialien
- Gegebenenfalls weitere Fortschrittsbedingungen

Der Spieler kann automatische Hausaufwertungen aktivieren oder deaktivieren.

Einzelne Wohnhäuser können bei erfüllten Voraussetzungen auch manuell aufgewertet werden.

## 5.7 Residence Downgrades

Werden wichtige dauerhafte Bedürfnisse über einen längeren Zeitraum nicht erfüllt, können Wohnhäuser Einwohner verlieren oder auf eine niedrigere Bevölkerungsstufe zurückfallen.

Kurzfristige Lieferengpässe sollen nicht unmittelbar zu einer irreversiblen wirtschaftlichen Abwärtsspirale führen.

Geeignete Toleranzzeiten werden im Balancing definiert.

Festgelegt (DD-047): Fehlt einem Haus ab Stufe 2 eine Ware oder ein Versorgungsgebäude, das für den Aufstieg in seine Stufe nötig war, länger als die Toleranzzeit der Stufe, steigt es eine Stufe ab; die Bewohner werden auf die Höchstzahl der niedrigeren Stufe gekürzt.

## 5.8 Population Unlocks

Die Anzahl der Einwohner einer bestimmten Bevölkerungsstufe schaltet neue Inhalte frei.

Freischaltbare Inhalte:

- Produktionsgebäude und ihre Felder (DD-121)
- Öffentliche Gebäude
- Baumaterialien
- Militärgebäude
- Schiffstypen
- Lagerhaus-Upgrades
- Dekorationen
- Monumente

Es wird zwischen spielerweiten und siedlungsbezogenen Freischaltungen unterschieden.

Für Gebäude und ihre Felder genügt es, die Bevölkerungsschwelle einmal zu erreichen (DD-145). Pro Spieler zählt der bisherige Höchststand je Mindeststufe über alle eigenen Inseln einschließlich höherer Stufen. Die Freischaltung bleibt bei Bevölkerungsverlust und nach dem Laden bestehen.

Die konkreten Freischaltbedingungen werden datengetrieben definiert.

---

# 6. Happiness and Needs System

## 6.1 Happiness

Die Zufriedenheit der Bevölkerung beeinflusst:

- Bevölkerungswachstum
- Bereitschaft zur Aufwertung
- Steuereinnahmen
- Bevölkerungsverlust
- Risiko von Unruhen

## 6.2 Happiness Factors

Die Zufriedenheit wird unter anderem beeinflusst durch:

- Nahrungsmittelversorgung
- Verfügbarkeit benötigter Konsumwaren
- Luxuswaren
- Öffentliche Dienstleistungen
- Steuerbelastung
- Krankheiten
- Katastrophen
- Militärische Bedrohungen

## 6.3 Goods Consumption

Einwohner konsumieren Waren entsprechend ihrer Bevölkerungsstufe.

Der Warenverbrauch wird anhand der Einwohnerzahl und definierter Verbrauchsraten berechnet.

Verbrauch und Produktion folgen Anno 1602 (DD-048): Ein Anno-Zyklus gilt als eine Minute, Verbrauch pro Bewohner und Minute ist der Anno-Tabellenwert geteilt durch 80 (Nahrung ≈ 0,012), Produktionsmengen pro Minute nach den Anno-Messwerten. Ein Betrieb versorgt damit ungefähr so viele Einwohner wie in Anno (z. B. Fischer 63).

Waren werden aus dem verfügbaren Inselbestand entnommen, sofern die jeweilige Siedlung über eine funktionierende Marktversorgung verfügt.

Der Spieler muss erkennen können, welche Waren fehlen und wie lange die aktuellen Vorräte voraussichtlich ausreichen.

## 6.4 Service Coverage

Öffentliche Gebäude versorgen Wohnhäuser innerhalb eines definierten Einflussbereichs.

Vorgesehene Dienstleistungen:

- Market Supply
- Religion
- Education
- Entertainment
- Healthcare
- Fire Protection

Der Einflussbereich kann abhängig vom Gebäudetyp durch Entfernung und Strassenanbindung bestimmt werden.

Ein Haus ist versorgt, sobald mindestens ein Feld seines Grundrisses im angezeigten Einflussbereich liegt und es am selben Straßennetz hängt. Das gilt für alle Gebäude mit Einflussbereich (DD-099).

Die Versorgung muss innerhalb der Gebäudeplatzierungsvorschau sichtbar sein: Versorgte Häuser sind beim Platzieren und beim Anklicken des Gebäudes grün markiert (DD-099).

Waren erreichen die Wohnhäuser nur über einen Marktplatz in Reichweite. Kontor und Lagererweiterungen versorgen Häuser nicht direkt (DD-033).

---

# 7. Economy System

## 7.1 Economic Model

Die Wirtschaft besteht aus miteinander verbundenen Produktions-, Lager-, Verbrauchs- und Transportsystemen.

Jede Ware besitzt eine definierte Funktion innerhalb der Wirtschaft.

Waren können:

- Produziert
- Verarbeitet
- Gelagert
- Transportiert
- Verbraucht
- Verkauft
- Gekauft

werden.

## 7.2 Resource Categories

| Category | Resources |
|---|---|
| Construction Materials | Wood, Bricks, Tools |
| Agriculture | Grain, Wool, Cotton, Cattle |
| Plantation Goods | Sugarcane, Tobacco, Spices, Cocoa |
| Intermediate Goods | Flour, Iron Ore, Iron, Gold |
| Basic Consumer Goods | Food, Cloth |
| Advanced Consumer Goods | Alcohol, Tobacco Products |
| Luxury Goods | Fine Clothes, Jewellery |
| Military Goods | Swords, Muskets, Cannons |
| Currency | Coins |

Coins werden spielerweit verwaltet.

Alle anderen Waren befinden sich in einem konkreten wirtschaftlichen Bestand.

## 7.3 Island Inventories

Jede Wirtschaft eines Spielers auf einer Insel besitzt einen eigenen gemeinsamen Warenbestand.

Kontore und Marktplätze dienen als Zugangspunkte zum Inselbestand.

Produktionsgebäude besitzen zusätzlich lokale Eingangs- und Ausgangslager.

Waren gelten erst dann als Teil des gemeinsamen Inselbestandes, wenn sie durch einen gültigen Logistikprozess eingelagert wurden.

Innerhalb derselben Wirtschaft können angeschlossene Lagerzugangspunkte auf den gemeinsamen Bestand zugreifen.

Dieser Ansatz abstrahiert einen Teil der innerstädtischen Warenverteilung.

Zwischen verschiedenen Inseln findet jedoch kein automatischer gemeinsamer Lagerzugriff statt.

Waren müssen zwischen Inseln physisch durch Schiffe transportiert werden.

## 7.4 Storage Capacity

Jede Inselwirtschaft besitzt eine begrenzte Lagerkapazität pro Warentyp.

Die Lagerkapazität kann durch geeignete Gebäude und Gebäude-Upgrades erweitert werden.

Der Kontor-Ausbau I–IV hebt die Grundkapazität pro Ware und Insel auf 30 / 50 / 75 / 100, jede Lagererweiterung addiert +50 (DD-028, DD-034). Kontor II ist ab 50 Siedlern verfügbar, III ab 150, IV ab 300; die Kosten folgen Anno 1602.

Produktionsgebäude stoppen oder reduzieren ihre Produktion, wenn:

- Das lokale Ausgangslager voll ist.
- Der Inselbestand keine weiteren Waren aufnehmen kann.
- Eingangswaren fehlen.
- Die notwendige Transportinfrastruktur nicht funktioniert.

## 7.5 Production Buildings

Produktionsgebäude verfügen über:

- Input Inventory
- Output Inventory
- Production Recipe
- Production Duration
- Production Efficiency
- Operating Costs
- Building State
- Resource Requirements
- Fertility Requirements

Die Produktion erfolgt automatisch, solange sämtliche Voraussetzungen erfüllt sind.

## 7.6 Production Efficiency

Die Effizienz eines Produktionsgebäudes kann beeinflusst werden durch:

- Verfügbare Anbauflächen
- Natürliche Ressourcen
- Fruchtbarkeit
- Eingangswaren
- Transportanbindung
- Lagerkapazitäten
- Gebäudestatus

Die aktuelle Effizienz wird in Prozent angezeigt.

---

# 8. Production Chains

Die nachfolgenden Produktionsketten bilden die Grundlage der Wirtschaft.

Die konkreten Mengen, Produktionszeiten, Gebäudekosten und optimalen Gebäudeverhältnisse werden separat definiert.

## 8.1 Wood Production

Forest → Forester → Wood

Der Arbeiter des Försters läuft zu einem ausgewachsenen Baum in seinem Umkreis, fällt ihn und trägt das Holz zurück. Der Baum bleibt stehen, bis er fertig gefällt ist, dasselbe gilt für Felder bei der Ernte (DD-124). Die Baumkachel wächst danach von selbst nach, egal ob natürlicher Wald oder vom Spieler gepflanzt. Der Spieler kann Bäume auf freien Gras- und gerodeten Waldkacheln pflanzen, nicht auf Strand (DD-011, DD-020).

Holz wird benötigt für:

- Gebäudebau
- Schiffsbau
- Weiterverarbeitung
- Bestimmte militärische Waren

## 8.2 Brick Production

Steinbruch im Berg → Abbau durch Steinmetze → Verarbeitung in der Werkstatt → Ziegel

Ein Steinbruch bietet zwei Arbeitsplätze. Steinmetze gehen von einer nahen Werkstatt zum Abbau und tragen den Stein zurück. Karren holen die fertigen Ziegel bei der Werkstatt ab (DD-008).

Ziegel werden für weiterentwickelte Gebäude benötigt.

## 8.3 Basic Food Production

Fish → Fisherman's Hut → Food

Die Fischerhütte steht an der Küste. Direkt neben ihr (nicht diagonal) liegt immer mindestens ein normales Landfeld
(Gras oder Wald, kein Strand), auf dem eine normale Straße gebaut werden kann; Strandecken mit nur Strand und Wasser
ringsum sind gesperrt (DD-038).

Wildlife → Hunting Lodge → Food

Die Jagdhütte (1×1) jagt Wild im Wald ihres Einzugsbereichs und ist ab Spielbeginn verfügbar. Sie braucht genug Waldfelder in der Nähe und liefert weniger Nahrung als ein Fischer (DD-044). Als Waldfeld zählt jede Kachel mit einem Baum: natürlicher Wald, selbst gepflanzte Bäume und Bäume, die nach dem Fällen nachwachsen. Felder zählen nicht (DD-105).

Cattle Farm → Cattle → Butcher → Food

Verschiedene Produktionsketten erzeugen die gemeinsame Konsumware Food.

## 8.4 Advanced Food Production

Grain Farm → Grain

Grain → Mill → Flour

Flour → Bakery → Food

Mühle ist die Windmühle oder die Wassermühle (gleiches Rezept, gleiche Kosten und Freischaltung); die Wassermühle muss an ein Flussfeld grenzen, Seen zählen nicht (DD-057).

Diese Produktionskette ermöglicht eine alternative Versorgung grösserer Bevölkerungsmengen.

## 8.5 Cloth Production

Sheep Farm → Wool

Cotton Plantation → Wool

Wool → Weaver → Cloth

Wie in Anno 1602 liefert die Baumwollplantage Wolle; es gibt keine eigene Ware Baumwolle (DD-044).

Schafhaltung und Baumwollanbau stellen alternative Quellen für die Textilproduktion dar.

## 8.6 Fine Clothes Production

Cloth → Tailor → Fine Clothes

Hochwertige Kleidung wird von der höchsten Bevölkerungsstufe benötigt. Bis diese Stufe existiert, ist Kleidung nur an den Händler verkaufbar (DD-044).

## 8.7 Alcohol Production

Sugarcane Plantation → Sugarcane

Sugarcane → Distillery → Alcohol

Alternative Produktionskette:

Vineyard → Alcohol

Das Weingut erntet Rebfelder und liefert wie in Anno 1602 direkt Alkohol, ohne Brennerei (DD-044).

Beide Produktionsketten erzeugen dieselbe konsumierbare Warenkategorie.

## 8.8 Tobacco Production

Tobacco Plantation → Tobacco

Tobacco → Tobacco Workshop → Tobacco Products

## 8.9 Spice Production

Spice Plantation → Spices

## 8.10 Cocoa Production

Cocoa Plantation → Cocoa

## 8.11 Iron Production

Iron Mine → Iron Ore

Iron Ore + Wood → Iron Smelter → Iron

Holz dient im vorgesehenen Produktionsmodell als Brennstoff.

Erzminen bauen den endlichen Vorrat ihres Berges ab (DD-056, §3.4); bei 0 stehen sie mit Status „Erschöpft“ und alle Besitzer erhalten eine Meldung. Ausbau im Gebäudefenster, sofort und am selben Platz: Erzmine → große Erzmine (ab 250 Bürgern, 1400 Taler, 25 Holz, 8 Ziegel, 12 Werkzeug; erhöht den Vorrat einmal pro Berg um 50 %) → tiefe Erzmine (nur auf erschöpftem Berg, ab 450 Bürgern, 1800 Taler, 30 Holz, 7 Ziegel, 15 Werkzeug; unbegrenzt, 1,4 t pro Minute). Auf einem erschöpften Berg lassen sich keine neuen Erzminen bauen. Die mittlere KI baut erschöpfte Minen aus oder reißt sie ab.

## 8.12 Tool Production

Iron → Tool Smith → Tools

Werkzeuge stellen eine zentrale Voraussetzung für die wirtschaftliche Expansion und den Gebäudebau dar.

Werkzeuge sollen zu Beginn einer Partie zusätzlich durch Handel beschafft werden können.

## 8.13 Jewellery Production

Gold Mine → Gold

Gold → Goldsmith → Jewellery

Gold gibt es selten in Bergen, wie Eisen als markiertes Vorkommen, das die Erkundung sichtbar macht. Die Goldmine steht wie die Eisenmine im Berg. Die Goldschmiede macht aus 1 Gold 2 Schmuck (DD-044).

## 8.14 Sword Production

Iron → Swordsmith → Swords

## 8.15 Musket Production

Iron + Wood → Gunsmith → Muskets

## 8.16 Cannon Production

Iron + Wood → Cannon Foundry → Cannons

Kanonen werden für bestimmte militärische Gebäude und Schiffstypen benötigt.

Bis Militär und die Stufen 4–5 existieren, sind Kakao, Kleidung, Schmuck und Waffen nur an den Händler verkaufbar; Gebäude, die Anno 1602 mit Kaufleuten freischaltet, werden vorläufig über eine Bürgerzahl freigeschaltet (DD-044).

## 8.17 Production Chain Management

Der Spieler erhält eine verständliche Übersicht über:

- Verfügbare Rohstoffe
- Produktionsmengen
- Warenverbrauch
- Produktionsüberschüsse
- Produktionsdefizite
- Fehlende Produktionsgebäude
- Ausgelastete Lager
- Unterbrochene Transportverbindungen

Die Benutzeroberfläche soll dem Spieler helfen, wirtschaftliche Zusammenhänge zu verstehen, ohne die Wirtschaft automatisch vollständig zu optimieren.


## 8.18 Felder und Bäume

Ackerbaubetriebe (Getreidefarm, Zuckerrohrplantage, Tabak-, Baumwoll-, Gewürz- und Kakaoplantage, Weingut) arbeiten nur auf Feldern, die der Spieler im Umkreis des Betriebs anlegt. Ein Feld gehört zu einer Pflanze und lässt sich nur anlegen, wenn die Insel für diese Pflanze fruchtbar ist und der Spieler den Betrieb freigeschaltet hat, der sie erntet (DD-121). Der Bauer läuft zu einem reifen Feld, erntet es und trägt die Ware zum Betrieb. Danach wächst das Feld nach. Schaf- und Rinderfarm weiden auf freiem Gras und brauchen keine Felder.

Die Getreidefarm erntet nur Felder genau 1 Feld neben dem Gebäude, also den Ring aus 12 Feldern um die Farm mit Ecken (DD-101). Die anderen Ackerbaubetriebe ernten im Umkreis von 3 Feldern.

Felder auf braunem Boden brauchen 1,5-mal so lange zum Reifen (DD-057, §3.4); Bäume wachsen überall gleich. Der Client tönt braunen Boden und zeigt den Einfluss in der Bauvorschau.

Auf generierten Karten sind zu Beginn keine Felder angelegt. Wälder sind natürlich vorhanden. Nur Szenarien dürfen fertige Felder enthalten (DD-011).

Natürliche Bäume im eigenen Gebiet kann der Spieler mit Abreißen kostenlos roden. Gerodete Kacheln wachsen nicht nach, können aber neu bepflanzt werden. Gebäude und Straßen dürfen auf Wald gebaut werden und räumen die Bäume weg (DD-012). Gerodeter Wald wird zu Gras: Er sieht so aus, trägt Felder und zählt als Weide. Ein neu gepflanzter Baum macht die Kachel wieder zu Wald (DD-014).

Arbeiter aller Spieler sind für jeden sichtbar, auch auf nicht erkundeten Inseln. Im Multiplayer sehen alle Spieler dieselben Arbeiter, Bäume und Felder (DD-013).

---

# 9. Logistics and Road System

## 9.1 Road Network

Strassen bilden die grundlegende landbasierte Transportinfrastruktur einer Siedlung.

Sie verbinden:

- Wohnhäuser
- Produktionsgebäude
- Marktplätze
- Kontore
- Öffentliche Gebäude

Im Gegensatz zu Settlement RTS ist ein funktionierendes Strassennetz ein zentraler Bestandteil der Wirtschaft.

Produktionsgebäude brauchen eine Strasse nur, wenn Karren ihre Ware ins Lager bringen. Erzeuger, die ausschliesslich Verarbeiter beliefern, kommen ohne Strasse aus (DD-009, §9.5).

## 9.2 Road Types

Vorgesehene Strassentypen:

| Road Type | Purpose |
|---|---|
| Dirt Road | Grundlegende Verbindung, Tempo 1× |
| Pflasterstraße (Paved) | Ab 15 Siedlern, 5 Taler und 1 Ziegel je Feld, Tempo 1,5× (DD-058) |
| Platz I / II / III (Plaza) | Ab 200 Siedlern (I) bzw. 250 Bürgern (II, III), je 10 Taler und 2 Ziegel je Feld, Tempo 1,5× wie Pflaster, nur das Muster unterscheidet sich (DD-058, DD-150) |
| Holzbrücke (Bridge) | Entsteht, wo ein Feldweg oder Kai einen Fluss quert; zählt im Wegenetz wie eine Straße; 10 Taler und 2 Holz je Feld (DD-016, DD-093) |
| Steinbrücke (PavedBridge, PlazaBridge) | Entsteht, wo Pflaster oder ein Platz einen Fluss quert; 15 Taler und 2 Ziegel je Feld, Tempo und Freischaltung des Straßentyps (DD-093) |
| Kai | Uferweg auf Strandkacheln, zählt im Wegenetz wie eine Straße (DD-015); dargestellt als Steinkai auf Inselhöhe mit Kaimauer zum Meer (DD-095), der ohne Lücke an alle Gebäude am Ufer anschliesst (DD-160) |

Eigene Wege führen auch unter eigenen Toren hindurch; ein geschlossenes Tor unterbricht den Weg (DD-161, §17.6).

Brücken liegen ebenerdig auf Inselhöhe; der Weg davor schließt ohne Stufe an, ein gemauertes Widerlager fängt das Ufer ab (DD-096). Brücken haben kein eigenes Werkzeug: Jede Straße baut sie auf den Flussfeldern ihres Pfads mit (DD-093). Pflaster oder Platz über eine bestehende andere Brücke ersetzt sie zum vollen Preis, ein Feldweg über eine Steinbrücke ändert nichts.

Pflaster und Plätze liegen nicht auf Strand. Ein eigener Feldweg wird durch Überbauen zum vollen Preis gepflastert; Abriss erstattet nichts. Das Tempo gilt für Lagerkarren, Marktwagen und Träger der Verarbeiter (nicht für Erntearbeiter und Steinmetze); ein Schritt zählt mit dem langsameren seiner beiden Felder, und die Wegesuche bevorzugt schnelle Wege, sobald es welche gibt (DD-058). Servicebereiche bleiben unverändert. Alle Beläge sind in den Boden gemalt und wachsen am Rand in Gras und Erde (DD-149).

## 9.3 Transport Units

Waren werden durch autonome Transporteinheiten zwischen Produktionsgebäuden und Lagerzugangspunkten transportiert.

Vorgesehene Transporteinheiten:

- Workers
- Handcarts
- Transport Carts

Transporteinheiten werden abhängig von der Gebäude- und Logistikdefinition automatisch bereitgestellt.

Ein manuelles Zuweisen einzelner ziviler Arbeiter ist nicht vorgesehen.

Tempo und Ladung wie in Anno 1602: Lagerkarren fahren 1,5 Kacheln pro Sekunde auf dem Feldweg und laden bis zu 6 Tonnen, Träger gehen 1,1 Kacheln pro Sekunde und tragen bis zu 4 Tonnen (DD-092).

## 9.4 Transport Jobs

Transportaufträge enthalten:

- Job ID
- Resource Type
- Resource Amount
- Source
- Destination
- Assigned Transport Unit
- Priority
- Current State

Waren und Zielkapazitäten werden reserviert, um doppelte Transportzuweisungen zu verhindern.

Ungültig gewordene Transportaufträge müssen sicher abgebrochen oder neu zugewiesen werden.

## 9.5 Direct Production Transfers

Geeignete Produktionsgebäude können Waren direkt von nahegelegenen Zulieferern abholen.

Dadurch müssen nicht sämtliche Waren zuerst über den gemeinsamen Inselbestand transportiert werden.

Direkte Lieferungen sollen Vorteile für sinnvoll geplante Produktionsstandorte schaffen.

Die erlaubten Transportwege werden pro Gebäudetyp definiert.

Wie in Anno 1602 schickt jeder Verarbeiter einen Träger zu Fuß zu einem Erzeuger in seinem quadratischen Einzugsgebiet. Der Träger trägt die Ware zurück. Ist kein Erzeuger mit Ware in Reichweite, holt er sie aus Marktplatz oder Kontor in Reichweite (DD-009).

| Verarbeiter | Einzugsgebiet (Kacheln) | Holt von |
|---|---|---|
| Weberei | 15 | Schaffarm |
| Windmühle | 10 | Getreidefarm |
| Bäckerei | 15 | Windmühle |
| Fleischer | 10 | Rinderfarm |
| Brennerei | 12 | Zuckerrohrplantage |
| Erzschmelze | 10 | Eisenmine, Förster |
| Werkzeugschmied | 15 | Erzschmelze |
| Steinmetz | 10 (Laufweg, DD-107) | Steinbruch (Abbau durch den Steinmetz, DD-008) |

Erzeuger, deren Ware ein Verarbeiter holt, brauchen keine Straße. Das gilt für Schaffarm, Getreidefarm, Rinderfarm, Zuckerrohrplantage, Windmühle und Erzschmelze. Eine Straße ist nur für die Abholung durch Karren ins Lager nötig, also bei Weber, Bäcker, Fleischer, Brennerei, Werkzeugschmied und Förster. Erzeuger mit Straßenanschluss können zusätzlich von Karren abgeholt werden.

Träger und Steinmetze laufen über freies Feld in acht Richtungen. Diagonal geht es nur, wenn beide angrenzenden Kacheln frei sind. Ein Diagonalschritt dauert 1,4-mal so lange wie ein gerader. Gewählt wird der Weg mit der kürzesten Laufzeit (DD-010).

## 9.6 Logistics Bottlenecks

Mögliche wirtschaftliche Engpässe:

- Fehlende Strassenverbindungen
- Zu lange Transportwege
- Ausgelastete Transporteinheiten
- Volle Lager
- Fehlende Eingangswaren
- Zu geringe Produktionskapazitäten
- Fehlende Schiffskapazitäten
- Unterbrochene Handelsrouten

Der Spieler muss die Ursachen dieser Probleme identifizieren können.

---

# 10. Construction System

## 10.1 Building Placement

DD-005 unterscheidet zwischen Baufläche und bewirtschafteter Umgebung. Die Fischerhütte belegt eine Küstenkachel. Weiden, Wald und Anbauflächen bestimmen die Leistung der zugehörigen Betriebe. Seit DD-011 zählen als Anbauflächen nur angelegte Felder und als Wald nur ausgewachsene Bäume (§8.18). Die Demo richtet Größen, Materialkosten und Freischaltungen an der [Gebäuderecherche](research/Anno1602.md) aus. Die Produktionsketten in §8 umfassen auch Ziegel als Baumaterial. Für einen Stoff werden zwei Wolle benötigt, für einen Alkohol aus Zuckerrohr zwei Zuckerrohr.

Gebäude werden auf einem festen, quadratischen Kachel-Grid platziert (DD-001), so wie in klassischen Insel-Aufbauspielen.

Die Welt wird dreidimensional dargestellt, während die zugrunde liegende Gebäudelogik rasterbasiert ist.

- Jedes Gebäude belegt einen rechteckigen Footprint aus ganzen Kacheln (z. B. 1×1, 2×2, 3×3).
- Die Bauvorschau rastet auf Kacheln ein und markiert jede Kachel des Footprints als gültig oder ungültig.
- Das Kachelraster ist auf dem Boden nur sichtbar, solange ein Bauwerkzeug aktiv ist, oder dauerhaft per Einstellung (DD-088).
- Straßen belegen jeweils eine Kachel und werden per Drag als Kachel-Linie gezogen.
- Gebiet, Fruchtbarkeit, Küste und Bebaubarkeit werden pro Kachel ausgewertet.
- Strandkacheln sind der Küste vorbehalten (DD-015): Dort stehen nur Küstengebäude (Kontor, Fischerhütte, Kleine Werft) und Kai. Normale Gebäude und Straßen sind auf Strand nicht erlaubt. Ausnahme sind Mauern, Tore, Palisaden und Wachtürme: Sie dürfen bis an den Inselrand gebaut werden und stehen dort auf einem gemauerten Sockel (DD-158). Ein Küstengebäude braucht mindestens eine Kachel direkt am Wasser und darf ins Land ragen.
- Freie, nicht gerasterte Platzierung ist nicht vorgesehen.

Gebäude können abhängig von ihrem Typ in 90°-Schritten gedreht werden.

Die Platzierung berücksichtigt:

- Building Footprint
- Territorial Ownership
- Terrain Type
- Terrain Height
- Existing Buildings
- Road Access
- Coastline
- Fertility
- Natural Resources
- Service Coverage

## 10.2 Construction Costs

Gebäude benötigen abhängig von ihrem Typ:

- Coins
- Wood
- Bricks
- Tools
- Weitere spezialisierte Waren

Baumaterialien werden aus dem Inselbestand der jeweiligen Siedlung entnommen.

Der Spieler benötigt keine individuell steuerbaren Bauarbeiter.

## 10.3 Construction Process

Gebäude werden nach erfolgreicher Platzierung automatisch errichtet.

Die notwendigen Ressourcen werden bei Baubeginn reserviert beziehungsweise verbraucht.

Gebäude brauchen eine Bauzeit von 15–60 s; Kontor und Hausaufstieg sind sofort fertig (DD-029).

Das Bausystem soll schnelle und angenehme Stadtplanung ermöglichen.

## 10.4 Construction Tools

Moderne Bauwerkzeuge sollen die Stadtplanung vereinfachen.

Vorgesehene Funktionen:

- Building Preview
- Building Rotation
- Road Drag Placement
- Multiple Residence Placement
- Blueprint Mode
- Building Copy Tool
- Demolition Tool
- Service Coverage Preview
- Fertility Preview
- Construction Cost Preview

Der genaue Umfang erweiterter Planungswerkzeuge wird vor der ersten Veröffentlichung festgelegt.

## 10.5 Building States

Gebäude können folgende Zustände besitzen:

- Planned
- Under Construction
- Operational
- Missing Resources
- Missing Road Connection
- Output Storage Full
- Missing Fertility
- Depleted (Erzmine auf erschöpftem Berg, DD-056)
- Disabled
- Damaged
- On Fire
- Destroyed

Steuerung im Gebäudefenster (DD-055): Stilllegen (Ruhekosten, §12.5), Abholsperre für die Lagerkarren (Träger der Verarbeiter holen weiter ab) und Anzeige der Auslastung in Prozent. Am Kontor und Marktplatz lässt sich das Baumaterial der Siedlung für Hausaufstiege sperren.

---

# 11. Building Definitions

## 11.1 Residential Buildings

- Pioneer Residence
- Settler Residence
- Citizen Residence
- Merchant Residence
- Aristocrat Residence

Wohnhäuser verändern ihre visuelle Erscheinung abhängig von ihrer Bevölkerungsstufe (§25.3).

Pro Stufe gibt es fünf Hausformen. Welche gebaut wird, ist zufällig, aber für alle Spieler einer Partie und nach dem Laden gleich. Das Aussehen hat keinen Einfluss auf die Regeln (DD-120).

## 11.2 Economic Infrastructure

- Trading Post
- Marketplace
- Trading Post Upgrades
- Marketplace Upgrades
- Storage Extension
- Harbour Infrastructure

## 11.3 Basic Production

- Forester
- Fisherman's Hut
- Hunting Lodge
- Sheep Farm
- Weaver
- Cattle Farm
- Butcher

## 11.4 Agriculture

- Grain Farm
- Windmill
- Watermill
- Bakery
- Vineyard

## 11.5 Plantations

- Sugarcane Plantation
- Tobacco Plantation
- Spice Plantation
- Cotton Plantation
- Cocoa Plantation

## 11.6 Manufacturing

- Distillery
- Tobacco Workshop
- Advanced Weaver
- Tailor
- Tool Smith
- Iron Smelter
- Goldsmith

## 11.7 Mining and Construction Materials

- Quarry
- Stonemason
- Iron Mine
- Advanced Iron Mine
- Gold Mine

## 11.8 Public Buildings

Im Einzugsbereich einer Kirche brauchen Wohnhäuser keine zusätzliche Kapelle. Eine Hochschule ersetzt ebenso die Schule. Die Kathedrale deckt Kirche und Kapelle ab. Umgekehrt erfüllen die kleineren Gebäude den höheren Bedarf nicht. Für beide Leistungen gelten dieselbe Reichweite und derselbe Straßenanschluss (DD-143).

- Chapel
- Church
- Cathedral
- Tavern
- School
- College
- Theatre
- Public Bath
- Doctor
- Fire Station

## 11.9 Maritime Buildings

- Small Shipyard
- Large Shipyard
- Harbour Facilities

## 11.10 Military Buildings

- Castle (`castle`, Burg), Large Castle (`large_castle`, Große Burg), Fortress (`fortress`, Festung): Ausbildung und Heilen, schießen nicht (DD-071)
- Watchtower (Spieler-Wachturm, Werte in §17.6, DD-069; auch im Inland und gegen Landeinheiten, DD-076)
- Coastal Defense Tower
- Walls (`wall`, `palisade`)
- Gates (`gate`, `city_gate`, `wooden_gate`)
- Swordsmith
- Gunsmith
- Cannon Foundry

## 11.11 Decorative Buildings

- Squares
- Gardens
- Fountains
- Trees
- Statues
- Decorative Walls
- Decorative Objects

Umgesetzt: Plätze I–III als Wegebelag (§9.2, DD-058) und der Zierbaum (1×1, 15 Taler, 5 s, kein Unterhalt, keine Straße, ab 250 Bürgern, brennt nicht; DD-058).

## 11.12 Monumental Buildings

- Palace
- Cathedral
- Large Public Squares

Umgesetzt (DD-063):

- Denkmal (2×2, 500 Taler, 10 Ziegel, kein Unterhalt, keine Straße, brennt nicht): baubar, sobald ein Spieler 30 Spielminuten ohne Unterbrechung mindestens 200 Bürger oder höher in Häusern mit Zufriedenheit ab 70 hatte (über alle Inseln, je Bevölkerungsintervall geprüft); bleibt danach freigeschaltet.
- Schloss (5×7, 5000 Taler, 20 Holz, 50 Ziegel, 15 Werkzeug, Betrieb 40, ab 1500 Aristokraten) und Kathedrale (4×6, 7500 Taler, 25 Holz, 70 Ziegel, 25 Werkzeug, Betrieb 90, ab 2500 Aristokraten; deckt Kirche und Kapelle im Umkreis 22 ab): je einmal pro Spieler (Baustellen zählen, Ruinen nicht). Nach Fertigstellung dulden Aristokraten 20 Punkte Steuerabzug, linear abklingend über 30 Minuten, stapelbar.
- Triumphbogen (DD-077; 1×3, 1000 Taler, 20 Ziegel, 5 Werkzeug, kein Unterhalt): Wird ein Spieler besiegt, erhält jeder, der eine seiner Siedlungen erobert hat, einen Anspruch; höchstens so viele Bögen wie Ansprüche (Baustellen zählen, Neubau nach Abriss erlaubt). +100 Punkte je fertigem Bogen in der Komponente „Siege“.

Die endgültige Gebäudeliste und ihre Freischaltbedingungen werden in BuildingDefinitions.md definiert.

---

# 12. Financial System

## 12.1 Currency

Coins stellen die zentrale Währung des Spiels dar.

Die Währung wird spielerweit verwaltet und kann für sämtliche eigenen Inselwirtschaften verwendet werden.

## 12.2 Income

Einnahmen können entstehen durch:

- Population Taxes
- Passive Trade
- Active Trade
- Verkauf überschüssiger Waren
- Weitere wirtschaftliche Spielereignisse

## 12.3 Expenses

Ausgaben können entstehen durch:

- Construction Costs
- Building Maintenance
- Ship Maintenance
- Military Maintenance
- Imported Goods
- Public Services
- Käufe aus fremden Handelsmenüs per Schiff oder Marktwagen (DD-061, DD-062)

Stillgelegte Gebäude zahlen ihre Ruhekosten (§12.5, DD-055).

## 12.4 Taxes

Der Spieler kann die Steuerbelastung seiner Bevölkerung konfigurieren.

Die Steuersätze sollen mindestens pro Bevölkerungsstufe einstellbar sein.

Höhere Steuern erhöhen kurzfristig die Einnahmen, reduzieren jedoch die Zufriedenheit der Bevölkerung.

Niedrigere Steuern unterstützen Bevölkerungswachstum und Aufwertungen.

## 12.5 Operating Costs

Produktionsgebäude verursachen regelmässige Betriebskosten.

Stillgelegte Gebäude zahlen ihre Ruhekosten nach Anno 1602 (DD-055): Erz- und Goldminen 20 statt 60, kleine Werft 20 statt 100, große Werft 30 statt 150, Kanonengießerei 25 statt 40, Steinmetz 0; ohne festgelegten Wert 25 % der Betriebskosten. Werften ohne Bauauftrag zahlen weiter voll. Betriebe zeigen ihre Auslastung in Prozent.

Dadurch entsteht die Notwendigkeit, Produktionskapazitäten an den tatsächlichen Bedarf anzupassen.

Überproduktion darf wirtschaftlich nachteilig sein.

## 12.6 Financial Balance

Der Spieler erhält eine Übersicht über:

- Current Treasury
- Tax Income
- Trade Income
- Trade Expenses
- Building Maintenance
- Ship Maintenance
- Military Maintenance
- Net Income

Regelmässige Einnahmen und Ausgaben sollen getrennt von einmaligen Transaktionen dargestellt werden.

Steuern und laufende Kosten werden alle 10 s gebucht und pro 60 s angezeigt (DD-031).

## 12.7 Financial Difficulties

Ein Spieler mit dauerhaft negativer Bilanz gerät in wirtschaftliche Schwierigkeiten.

Mögliche Konsequenzen:

- Einschränkung weiterer Bauvorhaben
- Einschränkung des Warenimports
- Notwendigkeit zur Deaktivierung von Gebäuden
- Wirtschaftliche Niederlage

Die Regeln für Verschuldung, finanzielle Erholung und Insolvenz werden separat definiert.

Eine kurzfristig negative Bilanz soll nicht automatisch zur Niederlage führen.

---

# 13. Ship System

## 13.1 Maritime Gameplay

Schiffe stellen das zentrale Transport- und Erkundungsmittel des Spiels dar.

Sie ermöglichen:

- Erkundung
- Inselbesiedlung
- Warentransport
- Handel
- Automatisierte Handelsrouten
- Militärische Operationen
- Schutz eigener Handelsverbindungen

## 13.2 Ship Types

| Ship Type | Role |
|---|---|
| Small Trading Ship | Früher Warentransport und Erkundung |
| Large Trading Ship | Effizienter Transport grosser Warenmengen |
| Small Warship | Schutz und frühe maritime Kämpfe |
| Large Warship | Fortgeschrittene maritime Kriegsführung |

Umgesetzt sind beide Handelsschiffe (DD-060) und beide Kriegsschiffe (DD-065): kleines Handelsschiff (4 × 50 t, max. 2 Kanonen), großes Handelsschiff (6 × 50 t, 76 % Tempo, 160 HP, Unterhalt 22,5, max. 4 Kanonen), kleines Kriegsschiff (2 × 50 t, 220 HP, Tempo 3,3, Unterhalt 25, max. 8 Kanonen) und großes Kriegsschiff (3 × 50 t, 380 HP, Tempo 2,5, Unterhalt 45, max. 16 Kanonen). Ein Schiff wird mit der Ladung langsamer, voll beladen um 20 % (linear). Schiffe lassen sich zum Verkauf an andere Spieler stellen (§15.3, DD-061).

Flottenlimit (DD-060): 4 Schiffe, jede fertige Hafenmeisterei (2×2 an der Küste, 400 Taler, 4 Holz, 6 Ziegel, 2 Werkzeug, Betrieb 10, ab 120 Siedlern, keine Straße) +4, höchstens 20. Bauaufträge zählen mit; eine Flotte über dem Limit bleibt erhalten, nur neue Bauaufträge werden abgelehnt. Entwickler-Schiffe ignorieren das Limit.

Dazu kommen der Truppentransporter (DD-072) sowie Piratenschiff und Piraten-Siedlerschiff (DD-069). Jeder Typ hat ein eigenes Modell, das am Umriss zu erkennen ist. Ladung (leer, teilweise, voll), montierte Kanonen und Truppen an Bord sind an Deck zu sehen, für alle Spieler (DD-126).

Weitere Schiffstypen können später ergänzt werden.

## 13.3 Ship Properties

Jedes Schiff besitzt definierbare Eigenschaften:

- Ship ID
- Owner
- Health
- Movement Speed
- Cargo Slots
- Cargo Capacity
- Construction Costs
- Maintenance Costs
- Attack Damage
- Attack Range
- Attack Cooldown
- Current Command
- Assigned Trade Route

## 13.4 Cargo System

Schiffe verfügen über begrenzte Frachtkapazitäten.

Fracht wird in konfigurierbaren Cargo Slots verwaltet.

Jeder Slot kann abhängig von den definierten Laderegeln eine bestimmte Warenmenge aufnehmen.

Das kleine Handelsschiff hat 4 Laderäume zu je 50; größere Schiffe bekommen mehr oder größere Laderäume (DD-030).

Waren bleiben während des gesamten Transports Bestandteil des Schiffsinventars.

## 13.5 Ship Construction

Schiffe werden in Werften gebaut.

Der Schiffsbau benötigt abhängig vom Schiffstyp:

- Coins
- Wood
- Cloth
- Tools
- Cannons

Werften besitzen eine Produktionswarteschlange.

Nach der Fertigstellung wird das Schiff an einer geeigneten Wasserposition gespawnt.

Werften (DD-060): Die kleine Werft baut das kleine Handelsschiff. Die große Werft (4×4 an der Küste, 2800 Taler, 25 Holz, 6 Ziegel, 10 Werkzeug, Betrieb 150, Ruhe 30, ab 500 Kaufleuten) baut beide, das kleine etwa 1,8-mal so schnell. Großes Handelsschiff: 1600 Taler, 45 Holz, 10 Werkzeug, 5 Stoffe, 90 s.

## 13.6 Ship Repair

Beschädigte Schiffe werden an einer eigenen Werft repariert, wenn sie in Anlegeweite liegen (DD-060). Eine volle Reparatur kostet die halben Bautaler plus Bauholz und -stoffe (kein Werkzeug), anteilig zum fehlenden Zustand und aufgerundet, und dauert den fehlenden Anteil der Bauzeit der Werft. Der Auftrag steht in der Werft-Warteschlange, ruht, solange das Schiff außer Reichweite ist, zählt nicht zum Flottenlimit und erstattet beim Abbruch wie ein Bauauftrag.

## 13.7 Ship Destruction

Wird ein Schiff zerstört, geht seine Fracht grundsätzlich verloren.

Ein versenktes Schiff neigt sich und geht in rund 3 Sekunden unter (DD-126, reine Darstellung).

Ob ein Teil der Fracht geborgen werden kann, wird später definiert.

Der Verlust von Handelsschiffen kann erhebliche wirtschaftliche Auswirkungen haben.

---

# 14. Trade Route System

## 14.1 Design Goal

Automatisierte Handelsrouten sind eines der wichtigsten Spielsysteme.

Spieler sollen mehrere Inseln wirtschaftlich miteinander verbinden können, ohne jeden einzelnen Warentransport manuell steuern zu müssen.

## 14.2 Trade Route Definition

Eine Handelsroute besteht aus:

- Route ID
- Route Name
- Owner
- Assigned Ships
- Ordered Harbour Stops
- Cargo Instructions
- Route State

Jede Route kann mehrere Hafenstationen enthalten.

## 14.3 Harbour Stops

Ein Hafenstopp enthält:

- Destination Harbour
- Load Instructions
- Unload Instructions
- Resource Types
- Resource Amounts
- Minimum Stock Rules
- Maximum Stock Rules
- Waiting Behaviour

Ein Hafenstopp kann auch das Kontor eines anderen Spielers sein (DD-061). Dort bedeutet Laden Kaufen aus dessen Verkaufsangeboten und Entladen Verkaufen in dessen Kaufangebote, so viel Angebot, Fracht und Geld erlauben; Waren ohne Angebot meldet die Route als Warnung. Mindest- und Höchstbestand gelten zusätzlich.

## 14.4 Cargo Instructions

Vorgesehene Ladeaktionen:

- Load Resource
- Unload Resource
- Load Up To
- Unload Up To
- Maintain Minimum Island Stock
- Skip Unavailable Resource
- Wait for Cargo

Beispiel:

Island A:

- Load 30 tons of Tobacco.
- Maintain 10 tons of Tobacco in storage.

Island B:

- Unload up to 30 tons of Tobacco.
- Load 20 tons of Tobacco Products.

Island C:

- Unload Tobacco Products.

Anschliessend beginnt die Route erneut.

## 14.5 Multiple Ships per Route

Mehrere Schiffe können derselben Handelsroute zugewiesen werden.

Das System soll unnötige gegenseitige Blockierungen an Häfen vermeiden.

## 14.6 Route Execution

Die Ausführung einer Handelsroute erfolgt vollständig innerhalb der Spielsimulation.

Ein Schiff:

1. Identifiziert den nächsten Hafen.
2. Navigiert zum Hafen.
3. Wartet auf einen verfügbaren Ladeplatz.
4. Entlädt konfigurierte Waren.
5. Lädt konfigurierte Waren.
6. Aktualisiert seinen Routenstatus.
7. Fährt zum nächsten Hafen.

## 14.7 Route Failures

Mögliche Fehlerzustände:

- Harbour Destroyed
- Harbour Unreachable
- Missing Cargo
- Destination Storage Full
- Ship Destroyed
- Trade Permission Revoked
- Enemy Territory or Blockade

Fehler sollen dem Spieler verständlich angezeigt werden.

Ein temporärer Warenmangel soll eine Handelsroute nicht unnötig vollständig deaktivieren.

## 14.8 Trade Route Interface

Der Spieler erhält eine zentrale Handelsroutenübersicht.

Diese zeigt:

- Route Name
- Assigned Ships
- Harbour Stops
- Transported Resources
- Current Ship Locations
- Route Status
- Estimated Travel Time
- Recent Transport Performance
- Warnings

Handelsrouten sollen über eine interaktive Weltkarte erstellt und bearbeitet werden können.

---

# 15. Trading System

## 15.1 Trade Participants

Handel kann stattfinden zwischen:

- Menschlichen Spielern
- KI-Spielern
- Neutralen Händlern

Zwischen Spielern und KI wird ohne Handelsvertrag über die Handelsmenüs der Siedlungen gehandelt (DD-061); das Geld geht direkt zwischen den Spielern.

## 15.2 Internal Trade

Waren können zwischen eigenen Inseln transferiert werden.

Dabei findet keine finanzielle Transaktion statt.

Der Transport erfolgt über eigene Schiffe. Auf derselben Insel kann ein Marktwagen Waren zwischen eigenen Lagern fahren (DD-062): ihn fordern Marktplatz oder Kontor für 50 Taler an (einer je Gebäude, kein Unterhalt, 2 × 10 t). Er fährt mit 2 Feldern/s über Straßen aller Spieler (Pflaster schneller) und mit 60 % über offenes Gras, Strand oder Wald, lädt und entlädt innerhalb von 2 Feldern um ein fertiges eigenes Lager und geht samt Ladung verloren, wenn sein Heimatgebäude verschwindet. Die KI nutzt keine Marktwagen.

## 15.3 Active Trade

Spieler können mit einem Schiff einen geeigneten Handelshafen besuchen und dort Waren kaufen oder verkaufen.

Eine Transaktion benötigt:

- Verfügbare Waren
- Ausreichende Lager- beziehungsweise Frachtkapazität
- Verfügbare Coins
- Gültige Handelsberechtigung
- Einen gültigen Handelspartner

Umgesetzt (DD-061, DD-062): am neutralen Händler per Schiff; an fremden Kontoren per Schiff (Anlegen an fremden Kontoren ist erlaubt, Hafenplätze werden geteilt) oder per Marktwagen innerhalb von 2 Feldern um deren Marktplatz oder Kontor, jeweils nach deren Handelsmenü. Einzelkäufe gelten ganz oder gar nicht: Angebot über der Grenze, Fracht- bzw. Lagerplatz und Geld beider Seiten (keine Schulden) müssen reichen. Freie Schiffe (keine Route, Befehle oder Reparatur) lassen sich für 1 bis 1 000 000 Taler zum Verkauf stellen und von Spielern mit freiem Flottenplatz kaufen; Ladung, Zustand und Position gehen mit.

## 15.4 Passive Trade

Spieler können an ihren Kontoren automatische Kauf- und Verkaufsangebote definieren.

Umgesetzt als Handelsmenü der Siedlung (DD-061): pro Ware ein Angebot, Kaufen bis zu einem Höchstbestand oder Verkaufen über einem Mindestbestand (0 bis Lagerkapazität), mit eigenem Preis. Plätze nach Kontorstufe I–IV: 4/6/8/10. Der Preis startet beim Händlerpreis derselben Richtung und liegt zwischen 50 % von dessen Verkaufspreis und 200 % von dessen Kaufpreis; Waren ohne Händlerpreis sind nicht handelbar. Bedient werden die Angebote von Schiffen und Marktwagen anderer Spieler und der KI sowie vom Freier-Händler-Schiff (DD-066). Die mittlere KI pflegt ihr Menü alle 3 Minuten zu Händlerpreisen: Verkauf über 80 % Lagerfüllung (behält 60 %), Kauf von Mangelwaren (bis 50 t) auf höchstens der Hälfte der Plätze.

Jedes eigene Angebot zeigt, wie viele Tonnen darüber verkauft oder gekauft wurden, für wie viele Taler und wann das letzte Geschäft war (DD-108). Neuer Preis oder neue Grenze ändern die Zählung nicht, ein Wechsel zwischen Kaufen und Verkaufen beginnt sie neu.

Das Handelsmenü nennt seine Insel im Titel und wechselt im Fensterkopf direkt zu einer anderen eigenen Insel, mit belegten und verfügbaren Plätzen pro Insel (DD-112).

Beispiele:

- Buy Tools until stock reaches 30 tons.
- Sell Wood above a stock of 50 tons.
- Buy Food when stock falls below 20 tons.

Neutrale Händler oder andere berechtigte Handelspartner können diese Angebote bedienen.

## 15.5 Trade Prices

Waren besitzen definierte Kauf- und Verkaufspreise.

Vorgesehene Einflussfaktoren:

- Resource Type
- Supply
- Demand
- Trade Partner
- Configured Trade Price

Ein statisches Preismodell ist für die erste Implementierung ausreichend.

Die Handelsfenster zeigen pro Ware den Marktkurs (DD-100): den mengengewichteten Durchschnitt der letzten 100 t, die in den letzten 30 Spielminuten über Kontor-Angebote gehandelt wurden. Ohne solche Geschäfte stehen dort die Preise des Freien Händlers. Der Kurs ist eine Orientierung und ändert keine Preise.

Eine komplexere dynamische Marktwirtschaft kann später ergänzt werden.

## 15.6 Neutral Traders

Neutrale Händler ermöglichen den Kauf und Verkauf grundlegender Waren.

Sie dienen insbesondere zu Beginn einer Partie als wichtige Quelle für Werkzeuge und fehlende Baumaterialien.

Neutrale Händler besitzen sichtbare Schiffe und führen eigenständige Handelsbewegungen aus.

Die Schiffe wählen ihre Ziele mit etwas Zufall (DD-125): Kontore mit passendem Angebot zuerst, sonst eher nahe und lange nicht besuchte Kontore. Sie meiden Kontore, die schon ein anderer Freier Händler ansteuert, bleiben unterschiedlich lange und fahren ohne Angebot in leichten Bögen.

Ihre Warenverfügbarkeit und Besuchsfrequenz werden im Balancing definiert.

Das Händlerlager kehrt von selbst zur Hälfte des Höchstbestands zurück (DD-104): Darunter füllt es sich auf, darüber baut es Verkauftes langsam ab. So hat der Händler Ware und zugleich Platz zum Ankaufen.

---

# 16. Diplomacy System

## 16.1 Diplomatic States

Zwischen Spielern können unterschiedliche diplomatische Beziehungen bestehen.

Vorgesehene Zustände:

- Peace
- Trade Agreement
- Alliance
- War

Handelsberechtigungen und militärische Beziehungen werden separat von festen Match-Teams verwaltet.

## 16.2 Diplomatic Actions

Spieler können:

- Handelsabkommen anbieten
- Handelsabkommen annehmen oder ablehnen
- Frieden anbieten
- Bündnisse anbieten
- Krieg erklären
- Bestehende Abkommen beenden

## 16.3 AI Diplomacy

KI-Spieler bewerten diplomatische Beziehungen anhand ihres Spielzustands.

Mögliche Einflussfaktoren:

- Economic Strength
- Military Strength
- Territorial Conflicts
- Existing Trade
- Previous Diplomatic Actions
- Strategic Goals

## 16.4 Team Restrictions

Feste Teams können abhängig von den Match-Regeln nicht durch diplomatische Aktionen aufgelöst werden.

Freundlicher Beschuss zwischen Teammitgliedern ist standardmässig deaktiviert.

Die genauen Regeln für gemeinsame Sicht, Handel und wirtschaftliche Unterstützung werden separat definiert.

---

# 17. Military System

## 17.1 Design Goal

Das Militärsystem dient der Verteidigung wirtschaftlicher Interessen, der Kontrolle strategischer Positionen und der Durchführung militärischer Konflikte.

Militärische Stärke soll nicht unabhängig von der Wirtschaft entstehen.

Rekrutierung, Schiffsbau und Unterhalt benötigen wirtschaftliche Ressourcen.

## 17.2 Land Military Units

Einheitentypen wie in Anno 1602 mit Konterkreis (DD-071, Werte in `units.json`):

| Unit | ID | Role | Stärke |
|---|---|---|---|
| Infanterie | `infantry` | Nahkampf, günstiger Allrounder | 3 Schwerter, ab 200 Siedlern |
| Kavallerie | `cavalry` | Schnelle Nahkampfeinheit | ×2,0 gegen Kanoniere; 3 Schwerter, ab 200 Siedlern |
| Musketiere | `musketeer` | Fernkampf | ×1,75 gegen Kavallerie; 4 Musketen, ab 400 Kaufleuten |
| Kanoniere | `cannoneer` | Belagerung | ×3,0 gegen Gebäude, ×0,4 gegen Einheiten; 2 Kanonen, ab 300 Kaufleuten |

Höchstens 99 Landeinheiten pro Spieler. Einheiten heilen beim eigenen Arzt oder in einer eigenen Burg (4 % HP pro Sekunde) und können entlassen werden (50 % der Waffen zurück im eigenen Gebiet). Vollständige Werte und Regeln in [MilitarySystem.md](design/MilitarySystem.md).

Infanterie und Kavallerie kämpfen sichtbar mit dem Schwert und ohne Schild. Laufen und Angriff folgen der Strecke und dem Angriffstakt der Simulation (DD-152).

## 17.3 Recruitment

Militärische Einheiten werden in geeigneten militärischen Gebäuden rekrutiert.

Die Rekrutierung benötigt:

- Coins
- Military Goods
- Population Requirements
- Recruitment Capacity

Der Spieler muss Waffen und militärische Ausrüstung wirtschaftlich produzieren oder erwerben.

Ausgebildet wird in Burg (3 Einheiten pro Auftrag, 60 s pro Einheit), Großer Burg (5, 45 s) und Festung (8, 30 s) mit Waffen und Talern aus dem Lager der Insel; die Kosten werden beim Auftrag abgezogen, ein Abbruch erstattet die noch nicht fertigen Einheiten (DD-071). Der Unterhalt von Einheiten, Burgen und Wachtürmen steht in der Finanzzeile `Military`.

## 17.4 Naval Combat

Kriegsschiffe (und bewaffnete Handelsschiffe) können gegnerische Schiffe angreifen (DD-065). Kanonen werden als Ware aus dem Laderaum montiert/demontiert und bestimmen den Schaden pro Salve. Liegt das Schiff am eigenen Kontor, kommen fehlende Kanonen beim Montieren direkt aus dem Insellager (DD-111). Schiffe anderer Teams gelten als feindlich, auch die von KI-Spielern (gleiches Team verbündet, DD-067); neutrale Schiffe wie der herumfahrende Freie Händler (DD-066) sind nie feindlich. Die mittlere KI montiert nach Angriffen oder Schiffsverlust Kanonen und baut ihre Flotte wieder auf; bewaffnete Schiffe feuern automatisch in Reichweite und unterstützen explizite Angriffs- und Patrouillenbefehle. Untätige Kriegsschiffe greifen feindliche Schiffe in Sicht an und kehren danach zu ihrem Posten zurück; vier Haltungen und die Angriffsbewegung steuern das (DD-155). Handelsschiffe und Schiffe auf einer Route verfolgen nie von selbst. Bei 0 HP sinkt das Schiff samt Ladung und montierten Kanonen.

Kanonenkugeln machen ihren Schaden dort, wo sie einschlagen (DD-156). Der Schütze hält auf fahrende Schiffe vor; wer nach dem Schuss abdreht oder anhält, kann ausweichen. Jede der 1 bis 4 Kugeln einer Salve zählt einzeln. Der kleine Flächenschaden trifft nur Feinde und nimmt nach außen ab.

Man sieht, was getroffen wurde und wie es um ein Schiff steht (DD-157): Schiffe, Wasser, Gebäude und Boden haben eigene Einschlagseffekte. Ein beschädigtes Schiff zeigt zuerst Rußflecken, unter 75 % Leben Löcher, unter 50 % zerfetzte Segel und Rauch, unter 25 % Flammen und Schlagseite. Eine Reparatur nimmt alles wieder weg.

Das Kampfsystem berücksichtigt:

- Attack Range
- Attack Damage
- Attack Cooldown
- Ship Position
- Movement
- Target Selection
- Health
- Defensive Structures

## 17.5 Land Combat

Landeinheiten können:

- Gegnerische Einheiten angreifen
- Militärische Gebäude angreifen
- Gebäude verteidigen
- Strategische Positionen kontrollieren
- Auf geeignete Schiffe verladen werden
- Auf anderen Inseln an Land gehen

Kampf gibt es nur bei Feindschaft (Krieg oder Piraten, `DiplomacyRules.AreHostile`). Schaden = Grundschaden × Multiplikator, ohne Zufall. Kugeln der Kanoniere fliegen sichtbar, können verfehlen und haben einen kleinen Flächenschaden (DD-156); Musketen und Nahkampf treffen sofort. Einheiten greifen feindliche Einheiten, Gebäude mit Lebenspunkten (Türme, Burgen, Mauern, Tore, Piratengebäude) und – als Musketiere und Kanoniere – Schiffe an; bewaffnete Schiffe beschießen Einheiten mit halbem Schaden. Per Rechtsklick auf ein feindliches Schiff laufen Musketiere und Kanoniere zum nächsten Uferpunkt in Reichweite und folgen dem Schiff entlang der Küste (`attackShipUnits`, DD-077). Einheiten kämpfen weiter, solange Feinde in Sicht sind, und bleiben danach stehen; vier Haltungen (Aggressive, Defensive, Stand ground, No attack) steuern das (DD-154). Spieler-Kontore, Wohnhäuser und Betriebe sind nicht angreifbar; eine Siedlung wird durch Einnahme des Kontors erobert (§4.5, DD-073). Ein Spieler ohne Siedlung, Schiff und Landeinheit ist besiegt.

Truppen fahren mit dem Truppentransporter (`troop_transport`, 12 Plätze) oder mit Kriegsschiffen (klein 4, groß 8 Plätze); Handelsschiffe tragen keine Truppen. Ein Rechtsklick genügt: Schiff und Einheiten suchen die Verladestelle selbst, Ausladen geht ebenso; sinkt das Schiff, sterben die Truppen an Bord (DD-072). Die KI verteidigt sich und greift ab Mittel im Krieg an (DD-133). Details in [MilitarySystem.md](design/MilitarySystem.md).

## 17.6 Defensive Structures

Defensive Gebäude umfassen:

- Watchtowers
- Coastal Defense Towers
- Walls
- Gates
- Castles
- Forts

Küstenverteidigung ermöglicht den Schutz wichtiger Hafenanlagen.

Als erstes Verteidigungsgebäude kommt der Spieler-Wachturm (DD-069): küstennah, 2×2, 600 Taler, 8 Holz, 12 Ziegel, 4 Werkzeug, 2 Kanonen, freigeschaltet ab 100 Siedlern. Er hat 300 Lebenspunkte, Reichweite 9 und schießt automatisch auf feindliche Schiffe (Piraten und Kriegsgegner). Ein intakter Wachturm am Anleger verhindert Piratenüberfälle. Schiffe können verteidigte Gebäude beschießen; zerstört wird der Turm zur Ruine, beschädigt lässt er sich gegen Taler und Ziegel reparieren. Die Piraten bauen mit dem Palisadenturm eine eigene, hölzerne Variante ([PirateSystem.md](design/PirateSystem.md)).

Seit DD-076 darf der Wachturm auch im Inland stehen und schießt auch auf feindliche Landeinheiten, zuerst auf den letzten Angreifer im eigenen Gebiet. Ab dem 9. eigenen Turm steigt der Unterhalt aller Türme um 10 % je weiterem Turm. Burgen schießen nicht. Mauern, Tore und Palisaden sperren Wege; offene Tore lassen Besitzer und Verbündete durch, geschlossene niemanden (DD-071). Auch die Kugeln der Türme wirken erst beim Einschlag. Gebäude selbst nehmen nur bei direkten Treffern Schaden (DD-156).

Mauern, Tore, Palisaden und Wachtürme dürfen auch direkt am Ufer stehen, damit sich jeder Bauplatz einer Insel nutzen lässt. Der Wachturm steht auf einer Bastion in Mauerhöhe und wird so Teil der Mauer (DD-158). Zerstörte Mauern, Tore und Palisaden sind eine Bresche, durch die jeder gehen und landen kann. So bleibt auch eine rundum ummauerte Insel eroberbar (DD-159).

Tore stehen über eigenen Wegen, und Wege lassen sich durch eigene Tore ziehen. Karren, Träger und Arbeiter gehen durch offene Tore wie die eigenen und verbündeten Einheiten. Ein geschlossenes Tor sperrt auch sie und unterbricht den Weg. Das Stadttor ist 3×2 Felder gross, der Weg führt durch die Mitte (DD-161).

## 17.7 Economic Warfare

Militärische Konflikte können wirtschaftliche Auswirkungen besitzen.

Beispiele:

- Zerstörung von Handelsschiffen
- Unterbrechung von Handelsrouten
- Zerstörung von Hafenanlagen
- Verlust wichtiger Produktionsstandorte
- Blockade strategischer Seewege
- Verlust von Rohstoffvorkommen

## 17.8 Military Balance

Militärische Konflikte sollen relevant sein, ohne das wirtschaftliche Gameplay vollständig zu verdrängen.

Die Möglichkeit militärischer Auseinandersetzungen kann abhängig vom Spielmodus eingeschränkt werden.

Ein friedlicher Spielmodus ohne Krieg zwischen Spielern soll verfügbar sein.

---

# 18. Unit Control System

## 18.1 Responsiveness

Schiffe und militärische Einheiten werden direkt durch den Spieler gesteuert.

Die Steuerung soll sich präzise und responsiv anfühlen.

Die primäre Referenz für die direkte Einheitensteuerung ist Age of Empires II.

Eine responsive Steuerung bedeutet nicht, dass grosse Schiffe unrealistisch schnell wenden oder beschleunigen müssen.

Entscheidend ist, dass Befehle unmittelbar angenommen und vorhersehbar ausgeführt werden.

## 18.2 Selection System

Unterstützte Funktionen:

- Single Selection
- Drag-box Selection
- Shift Selection
- Select Units of Same Type
- Control Groups
- Camera Focus
- Select Fleet

## 18.3 Unit Commands

| Command | Description |
|---|---|
| Move | Bewegung zu einer Position |
| Attack | Angriff auf ein Ziel |
| Attack Move | Bewegung mit automatischem Angriff |
| Stop | Aktuellen Befehl abbrechen |
| Hold Position | Position halten |
| Patrol | Patrouillieren |
| Escort | Andere Einheiten begleiten |
| Load | Einheiten oder Waren aufnehmen |
| Unload | Einheiten oder Waren absetzen |
| Dock | Hafen anfahren |
| Assign Trade Route | Schiff einer Handelsroute zuweisen |
| Queue Command | Befehl in Warteschlange einfügen |

Für Landeinheiten gilt die Steuerung nach Age of Empires II (DD-071): Kontext-Rechtsklick (Boden bewegen, Feind angreifen, feindliches Schiff mit Musketieren oder Kanonieren angreifen, eigenes Schiff einsteigen, eigener Arzt oder Burg heilen, mit gewähltem Transporter auf Land ausladen), Tasten A (Angriffsbewegung), S (Stopp), H (Halten), F (Formation `block`/`line`), Shift hängt Befehle an (höchstens 16), Rechtsklick-Ziehen legt Breite und Richtung der Formation fest, Doppelklick wählt alle sichtbaren Einheiten gleichen Typs. Einheiten und Schiffe lassen sich gemeinsam auswählen. Rechtsklick auf Minimap oder große Karte befehligt die Auswahl wie ein Bodenklick (DD-077). Lebensbalken zeigen den Zustand von Einheiten, Schiffen und beschädigten Gebäuden; belagerte Kontore zeigen die Einnahme-Leiste. Details in [MilitarySystem.md](design/MilitarySystem.md).

## 18.4 Command Priority

Explizite Spielerbefehle besitzen grundsätzlich Vorrang vor automatischen Entscheidungen.

Ein Schiff, welches manuell gesteuert wird, muss seine Handelsroute kontrolliert unterbrechen können.

Der Spieler kann die Handelsroute anschliessend wieder aufnehmen.

## 18.5 Movement and Navigation

Land- und Wassereinheiten benötigen getrennte Navigationsregeln.

Das Bewegungssystem berücksichtigt:

- Terrain
- Coastlines
- Buildings
- Natural Obstacles
- Other Units
- Harbour Access
- Unit Size

Schiffe dürfen sich nicht dauerhaft gegenseitig an Häfen blockieren.

Militärische Einheiten müssen zuverlässig in Gruppen navigieren können.

Landeinheiten und der Marktwagen bewegen sich frei auf kontinuierlichen Positionen mit Radius (DD-074): Wegsuche per 8-Nachbar-A* auf dem Kachelraster, geglättet zu geraden Linien ohne Treppen; Gruppen laufen in Formation mit dem Tempo der langsamsten Einheit und halten über ihre Radien Abstand. Gebäude, Fels, Flüsse ohne Brücke, Wasser, Mauern und geschlossene Tore sperren, offene Tore sperren nur Feinde. Einheiten, Marker, Auswahlringe und Klicks folgen der Geländehöhe. Details in [LandNavigation.md](design/LandNavigation.md).

## 18.6 Animation and Feedback

Animationen dürfen die Befehlsverarbeitung nicht unnötig verzögern.

Spielerbefehle erhalten unmittelbar sichtbares Feedback.

Die Präsentation repräsentiert den Zustand der Simulation und ist nicht die autoritative Quelle für Bewegung oder Kampfberechnung.

---

# 19. Events and Disasters

## 19.1 Fire

Jedes fertige Wohnhaus kann zufällig in Brand geraten. Der Zufall ist deterministisch (Match-Seed). Ein Brand kann erst ausbrechen, wenn der Besitzer die Feuerwehr freigeschaltet hat und die betroffene Siedlung selbst deren Bevölkerungsanforderung erfüllt. Aktuell sind dafür mindestens 15 Einwohner der Stufe Siedler oder höher in der jeweiligen Siedlung nötig (DD-051).

Andere brennbare Gebäude (Produktion, öffentliche Gebäude wie Feuerwehr und Arzt) brennen nur, wenn ein angrenzendes Gebäude brennt und das Feuer übergreift (DD-081). Kontor, Straßen, Brücken, Kai, Felder, Denkmal und Zierbaum brennen nie.

Ein Brand springt nach etwa 30 Sekunden auf benachbarte Gebäude über. Nach etwa 60 Sekunden brennt das Gebäude ab und wird zur Ruine. Bewohner und Waren darin gehen verloren. Die Ruine blockiert ihre Felder, bis der Spieler sie kostenlos abreißt.

Eine Feuerwehr (2×2, Reichweite 15, ab 15 Siedlern) schickt einen Löschkarren zu jedem Brand in ihrer Reichweite, der per Straße erreichbar ist. Das Löschen dauert 5 Sekunden. Solange hält das Feuer an: Es springt nicht über und das Gebäude brennt nicht ab. Danach fährt der Karren direkt zum nächsten Brand und erst heim, wenn keiner mehr offen ist. (DD-049, DD-129)

Das Feuer besteht aus runden, gemalten Flammen, die aus der Glut aufsteigen und oben verschwinden: gelb im Kern, aussen orange, an den Spitzen rot. (DD-176)

## 19.2 Diseases

Die Pest bricht zufällig in einem Wohnhaus aus und greift auf Wohnhäuser in der Nähe über. Sie trifft nur Spieler, die den Arzt bereits freigeschaltet haben, und dort nur Häuser ab der Stufe Bürger. Nach der Genesung ist ein Haus 15 Minuten immun (DD-050).

Infizierte Häuser verlieren laufend Bewohner und Zufriedenheit. Ohne Arzt klingt die Pest erst nach längerer Zeit ab.

Ein Arzt (2×2, Reichweite 16, ab 50 Bürgern) schützt Wohnhäuser in seiner Reichweite vor Ansteckung; infizierte Häuser in seiner Reichweite heilen nach kurzer Zeit. Raten, Zeiten und Verluste sind Balancewerte in den Content-Daten. (DD-049)

## 19.3 Population Unrest

Unzureichende Versorgung und hohe Steuerbelastung können Unzufriedenheit und gegebenenfalls Unruhen auslösen.

Umgesetzt ist die Folge aus Anno 1602: Auswanderung und Verfall unzufriedener Häuser (§5.2, DD-059). Das Gebäudefenster zeigt den Countdown, die mittlere KI senkt die Steuer der betroffenen Stufe, sobald ein Haus unter 30 fällt. Aufstände gibt es nicht.

## 19.4 Pirates

Piraten sind eine optionale Bedrohung für Handelsschiffe und Nebeninseln, die sich wie in Anno 1602 anfühlt, aber fair bleibt (DD-069, Reviere DD-070). Alle Regeln und Startwerte stehen in [PirateSystem.md](design/PirateSystem.md) und [PirateRevier.md](design/PirateRevier.md), die Werte in `pirates.json`.

- **Crews:** Jede Piratencrew ist eine eigene, systemgesteuerte Fraktion (negative Besitzer-ID, kein Spieler) mit Namen, Farbe, Wappen, eigener Kasse, eigenem Lager, Nest und Revier. Anzahl nach Kartenseite (< 400: 1, 400–519: 2, ≥ 520: 3; Modus „Plage“ +1, max. 4), Ankunft gestaffelt.
- **Nichts aus dem Nichts:** Nur eine neue Welle bringt eine feste Startladung mit. Gebäude, Schiffe, Kanonen und Reparaturen bezahlen die Piraten aus Beute, Handel mit dem Freien Händler (Hehlerfahrt) und eigener Produktion.
- **Welle und Nest:** Erste Welle ab 250 Einwohnern eines Spielers und 30 Spielminuten. Das Siedlungsschiff gründet ein Piratenkontor auf einer unbesiedelten Insel, möglichst ≥ 60 Felder von allen Heimatinseln und außerhalb fremder Reviere; bei Platzmangel lockert eine feste Abstufung die Bedingungen, nie auf besiedelte Inseln oder eine fremde Nestinsel. Findet eine Crew keinen Platz, wartet sie und meldet den Grund (`PirateNoNestSite`). Das Nest wächst mit eigenen Gebäuden (Bewohnerstufe `pirates`) über die Stufen Lager, Versteck und Festung, aber nur mit echten Ressourcen.
- **Revier (DD-070):** die Gewässer der Nestinsel und ihrer Nachbarinseln (jedes Wasserfeld gehört zur nächsten Insel, bis 30 Felder vor der Küste; offene See gehört zu keinem Revier), begrenzt durch Wasserbudget und Reichweite. Es wächst mit jeder Ausbaustufe des Nests. Reviere verschiedener Crews dürfen sich überschneiden („umkämpfte Gewässer“). Piraten handeln nur dort und brechen am Rand ab. Spieler sehen es erst als Gerücht, nach Erkundung der Nestinsel genau mit küstenfolgender Grenze.
- **Angriffe:** Piraten jagen Spielerschiffe im Revier und überfallen Spielerkontore auf Revierinseln (Warnung vorher, Plünderung eines Teils des Lagers), bevorzugt schwach verteidigte Nebeninseln. Heimatinseln nur bei einem Auftrag oder wenn keine ungeschützte Nebeninsel in Frage kommt und die Crew Rohstoffe braucht, dann mit 12 Minuten Cooldown pro Spieler. Andere Küstengebäude beschießen sie nicht.
- **Spieler-Optionen:** weiße Flagge (Ladung gegen Leben), garantiertes Schutzgeld, Auftrag gegen einen anderen Spieler, Hehlerware am Nest, Wachtürme (§17.6) und Seekampf. Wer das Nest zerstört, erhält die echte Piratenkasse.
- **Rückkehr:** Nach vollständiger Vernichtung kommt eine Crew frühestens nach 45 Minuten mit neuem Nestplatz zurück, je nach Lobby-Einstellung immer wieder oder nur begrenzt oft (§20.6).

Piraten können über die Match-Konfiguration aktiviert oder deaktiviert werden (Lobby: Aus, Normal, Plage; im Friedensmodus immer aus). Stand 21.12.2026 umgesetzt; Waren über Bord werfen und das Umfahren von Revieren bei der Wegsuche kommen später.

## 19.5 Event Configuration

Katastrophen und neutrale Bedrohungen sollen konfigurierbar sein. Die Lobby-Option „Katastrophen“ schaltet Feuer und Pest ab; standardmäßig ist sie an (DD-049). Piraten haben eigene Lobby-Optionen (§20.6, DD-069) und sind im Friedensmodus aus. Die Anzahl der Eingeborenenstämme ist ebenfalls einstellbar (§19.6, DD-083).

Spieler müssen friedliche Aufbaupartien ohne zufällige militärische Bedrohungen spielen können.

Der genaue Umfang der Ereignisse in Version 1.0 ist noch zu definieren.

## 19.6 Natives (Eingeborene)

Eingeborene sind friedliche, systemgesteuerte Dörfer auf fremden Inseln, mit denen Spieler Tauschhandel treiben, wie in Anno 1602, aber ohne dessen Schwächen (DD-083). Alle Regeln stehen in [NativeSystem.md](design/NativeSystem.md), die Werte in `natives.json`.

- **Stämme und Platzierung:** Jeder Stamm ist eine eigene Fraktion (negative Besitzer-ID, kein Spieler), höchstens einer pro Insel, nie auf Start- oder Händlerinseln. Lobby-Option `NativeMode` Aus / Wenige / Normal / Viele; die Anzahl richtet sich nach der Zahl geeigneter Inseln (mindestens mittelgroß, passende Fruchtbarkeit, Nahrungsquelle). Die Platzwahl ist deterministisch, mit Abstand zu den Startinseln, guter Verteilung und bevorzugt küstennah. Das Dorf liegt am Inselrand und sperrt mit kleinem Territorium (Radius 7, Platz für ein volles Dorf mit 6 Hütten) nur seine Umgebung.
- **Eigene Dorfwirtschaft:** Bewohnerstufe `natives` (Hütte 2×2, 4 Bewohner, 3 bis 6 Hütten). Fischer, Jagdhütte, Holzsammler, Tabak- oder Gewürzfelder, Tabakdreher, Bastfeld mit Webhütte und Brauhütte arbeiten mit echten Arbeitern und Inselressourcen; nichts entsteht aus dem Nichts. Nahrung ist Grundbedürfnis, Stoffe und Alkohol lassen das Dorf wachsen. Es stellt sie selbst nur zu etwa einem Drittel her, deshalb wächst es mit Handel deutlich schneller. Bau, Reparatur und Krieger kosten nur Holz und Nahrung.
- **Tauschhandel:** Spieler liefern Stoffe oder Alkohol und erhalten Tabakwaren (Nord) oder Gewürze (Süd) zu einem festen, sichtbaren Kurs von 1 : 1,5, der mit der Freundschaft (Fremd, Bekannt, Freund, Vertraut) bis 1 : 2 steigt. Gutschriften werden mit Bruchteilen als Guthaben gespeichert; Abholen ist durch Guthaben und echten Dorfbestand begrenzt. Handel per Schiff (küstennahes Häuptlingshaus), Marktwagen und automatischen Routen für Marktwagen und Schiffe.
- **Konflikt:** Eingeborene greifen nie selbst an. Angriffe auf sie brauchen eine Bestätigung, sind im Friedensmodus gesperrt und bedeuten Krieg nur mit diesem Stamm. Wer das Häuptlingshaus zerstört, wird 15 Spielminuten verflucht (Dürre auf einer eigenen Produktionsinsel mit Farmen und Plantagen bei 50 %, mit Katastrophen mehr Brand- und Pestgefahr), das Goldvorkommen der Insel verschwindet.
- **Umsiedlung:** Ab Freundschaftsstufe Freund zieht ein Stamm gegen Waren friedlich um, das alte Territorium wird frei.

Stand 22.12.2026 beschlossen, noch nicht umgesetzt.

---

# 20. Game Modes

## 20.1 Continuous Game

Das Endlosspiel ist der zentrale Spielmodus für langfristigen Siedlungsaufbau.

Es besitzt standardmässig keine zwingende zeitliche Begrenzung und keine obligatorische militärische Siegbedingung.

Spieler können ihre Städte beliebig weiterentwickeln, solange sie wirtschaftlich bestehen.

Das Endlosspiel unterstützt sowohl Einzelspieler als auch Multiplayer.

## 20.2 Skirmish

Der Skirmish-Modus unterstützt Partien mit konfigurierbaren Siegbedingungen.

Menschliche Spieler und KI-Spieler können gemeinsam innerhalb derselben Inselwelt spielen.

Zur Wahl stehen Wirtschafts-Skirmish (Siedler), Bevölkerung, Aristokraten, Vermögen, Punktzahl und Militär (DD-134, §20.7).

## 20.3 Supported Match Types

| Match Type | Supported |
|---|---|
| Singleplayer Sandbox | Yes |
| Singleplayer vs AI | Yes |
| Online Continuous Game | Yes |
| Online Player vs Player | Yes |
| Cooperative vs AI | Yes |
| Team vs Team | Yes |
| Free for All | Yes |
| Mixed Human and AI Teams | Yes |
| Peaceful Multiplayer | Yes |

## 20.4 Cooperative Multiplayer

Spieler können gemeinsam gegen KI-Spieler antreten.

Jeder menschliche Spieler kontrolliert seine eigene Wirtschaft, Bevölkerung, Inselgebiete und Schiffe.

Verbündete können sich gegenseitig mit Waren versorgen und strategisch unterstützen.

Die gemeinsame Steuerung derselben Wirtschaft durch mehrere menschliche Spieler ist nicht Bestandteil der ersten Version.

## 20.5 Peaceful Mode

Im friedlichen Spielmodus sind militärische Angriffe zwischen Spielern deaktiviert.

Wirtschaftliche Konkurrenz bleibt möglich.

Spieler können sich auf Stadtentwicklung, Handel und Bevölkerungswachstum konzentrieren.

## 20.6 Match Configuration

Konfigurierbare Optionen:

- Map
- Map Seed, if supported
- Player Count
- Player Slots
- Player Colors
- Teams
- AI Difficulty
- Starting Resources
- Starting Treasury
- Island Fertilities
- Resource Availability
- Military Enabled
- Pirates (`PirateMode`: Aus / Normal / Plage, Standard Normal; im Friedensmodus aus, DD-069)
- Piraten kehren zurück (`PirateReturns`: Immer wieder / Begrenzt mit Anzahl 1–10, Standard Begrenzt 3, DD-069)
- Natives (`NativeMode`: Aus / Wenige / Normal / Viele, Standard Normal, DD-083)
- Disasters Enabled
- Game Speed
- Victory Conditions

## 20.7 Victory Conditions

Vorgesehene Siegbedingungen:

| Condition | Description |
|---|---|
| Population Victory | Definierte Einwohnerzahl erreichen |
| Development Victory | Definierte Anzahl Einwohner einer hohen Bevölkerungsstufe erreichen |
| Economic Victory | Definiertes Vermögen oder wirtschaftliches Ziel erreichen |
| Military Victory | Alle gegnerischen Spieler besiegen |
| Score Victory | Definierte Punktzahl erreichen |
| None | Endlosspiel ohne festes Spielende |

Mindestens eine wirtschaftliche und eine militärische Siegbedingung sollen in der ersten Version vollständig implementiert sein.

Weitere Siegbedingungen können ergänzt werden.

Umsetzung (DD-134): Bevölkerung 1.000, Aristokraten 500, Vermögen 100.000 Taler und Punktzahl 20.000 als einstellbare Standardziele. Im Militärsieg scheidet aus, wer seine letzte Siedlung verliert. Ein Lobby-Team gewinnt gemeinsam, die Zielwerte gelten pro Spieler. Die KI richtet sich nach dem gewählten Ziel.

## 20.8 Match Results

Nach Abschluss einer Partie werden Statistiken angezeigt. Der Ergebnisbildschirm beschriftet Kennzahl und Rangliste nach der gewählten Siegbedingung (DD-134).

Vorgesehene Statistiken:

- Match Duration
- Winner
- Total Population
- Population by Tier
- Settled Islands
- Buildings Constructed
- Total Production
- Goods Consumed
- Trade Volume
- Total Income
- Treasury Development
- Ships Built
- Ships Lost
- Military Units Recruited
- Military Units Lost

Bestenliste (DD-063): Der Client speichert lokal die 12 besten Endpunktzahlen (Name, Punkte, Karte, Seed, Spielzeit, Sieg), eingetragen bei Spielende oder „Partie verlassen“ (nicht in Smoke- und Szenariotests), erreichbar aus dem Hauptmenü.

---

# 21. Artificial Intelligence

## 21.1 AI Design Goal

Die KI muss eine vollständige Partie selbstständig spielen können.

Sie verwendet dieselben grundlegenden Wirtschaftssysteme und Spielregeln wie menschliche Spieler.

Sie soll:

- Inseln erkunden
- Geeignete Inseln auswählen
- Siedlungen gründen
- Produktionsketten aufbauen
- Wohnhäuser errichten
- Bevölkerungsbedürfnisse erfüllen
- Höhere Bevölkerungsstufen erreichen
- Finanzen verwalten
- Weitere Inseln besiedeln
- Handelsrouten erstellen
- Schiffe bauen
- Handel betreiben
- Diplomatie betreiben
- Militärische Konflikte führen

## 21.2 Difficulty Levels

Die erste Version unterstützt vier KI-Schwierigkeitsgrade.

| Difficulty | Behaviour |
|---|---|
| Easy | Langsame Entwicklung, einfache Wirtschaft und geringe Aggressivität |
| Medium | Vollständige aktuell modellierte Wirtschaft, Aufstieg bis zur höchsten Bewohnerstufe sowie bedarfsorientierte Expansion über beliebig viele Produktionsinseln; ausgeglichene Planung und grundlegende Handelsstrategien |
| Hard | Effiziente Stadtplanung, optimierte Produktionsketten und strategische Expansion |
| Unbeatable | Höchste Planungseffizienz, starke Anpassungsfähigkeit und optimierte wirtschaftliche sowie militärische Entscheidungen |

Unbeatable beschreibt die höchste Schwierigkeitsstufe und keine Garantie, dass die KI nicht besiegt werden kann.

Alle vier Stufen sind umgesetzt (DD-133). Leicht bleibt bei Bürgern und greift nicht an, Mittel greift im Krieg an, Schwer und Unschlagbar halten eine stehende Armee und Kriegsschiffe und erklären bei Landmangel Krieg. Die Werte stehen in `ai_difficulties.json`.

## 21.3 Difficulty Scaling

Schwierigkeitsgrade werden unter anderem beeinflusst durch:

- Decision Frequency
- Economic Planning Quality
- Construction Planning
- Resource Forecasting
- Expansion Timing
- Trade Route Efficiency
- Financial Management
- Military Aggression
- Tactical Complexity
- Strategic Adaptability

Versteckte Ressourcenboni sollen grundsätzlich vermieden werden.

## 21.4 AI Subsystems

### Exploration AI

- Erkundung der Inselwelt
- Bewertung möglicher Startinseln
- Identifikation strategischer Ressourcen

### Settlement AI

- Stadtplanung
- Gebäudeplatzierung
- Strassenplanung
- Territoriale Expansion

### Economy AI

- Produktionsplanung
- Ressourcenmanagement
- Identifikation wirtschaftlicher Engpässe
- Optimierung von Produktionskapazitäten
- Nutzung aller derzeit modellierten Produktionsketten und Rohstoffvorkommen
- Verteilung nicht gemeinsam auf einer Insel verfügbarer Ketten auf mehrere Produktionsinseln
- Auslagerung flächenintensiver Ketten (weitere Nahrung, Genussmittel) auf Kolonien, damit die Heimatinsel Platz für Wohnhäuser und Dienste behält (DD-054)

### Population AI

- Wohnungsbau
- Erfüllung von Bevölkerungsbedürfnissen
- Bevölkerungsentwicklung
- Planung öffentlicher Dienstleistungen
- Fortschritt bis zur höchsten verfügbaren Bewohnerstufe, sofern die benötigte Wirtschaft versorgt werden kann
- Zweite Stadt auf einer freien Insel mit Wohnhäusern, Diensten und Aufstiegen, sobald die Heimatinsel voll ist; sie übernimmt Stoffkette und Verarbeiter ohne Platz in der Heimat, die Route bringt ihr Baustoffe, Bedarfsgüter und Rohstoffe und nimmt ihre Waren mit nach Hause (DD-054)
- In der vollen Heimat Abriss eines Blocks aus Wohnhäusern, doppelt abgedeckten Diensten oder ausgelagerten Stoffbetrieben für einen fehlenden Stufendienst (DD-054)

### Financial AI

- Steuerverwaltung
- Budgetplanung
- Kontrolle von Betriebskosten
- Vermeidung wirtschaftlicher Krisen

### Trade AI

- Bewertung von Warenbedarf
- Erstellung von Handelsrouten
- Verwaltung von Handelsflotten
- Kauf und Verkauf von Waren

### Diplomacy AI

- Bewertung anderer Spieler
- Handelsabkommen
- Bündnisse
- Krieg und Frieden

### Military AI

- Militärproduktion
- Flottenmanagement
- Verteidigung
- Angriffe
- Schutz wichtiger Handelsrouten

Angriffe laufen in Phasen: Truppe sammeln, einschiffen, landen, belagern, zurückziehen (DD-133, [MilitarySystem.md](design/MilitarySystem.md)).

### Strategic AI

- Übergeordnete strategische Planung
- Koordination der AI-Subsysteme
- Anpassung an den Spielverlauf

## 21.5 AI Commands

Die KI verwendet dieselbe Command-Schnittstelle wie menschliche Spieler.

Sie darf keine direkten Änderungen am Spielzustand vornehmen, welche die regulären Spielregeln umgehen.

---

# 22. Online Multiplayer

## 22.1 Platform

Die gesamte Online-Multiplayer-Funktionalität der ersten Version wird über Steam bereitgestellt.

Ein zusätzliches Benutzerkonto ist nicht erforderlich.

Für lokale Tests unterstützt der Prototyp zusätzlich Direktverbindungen ohne Steam, auch mit zwei Clients auf einem Rechner (DD-002).

## 22.2 Steam Integration

Vorgesehene Steam-Funktionalitäten:

- Steam Identity
- Steam Authentication
- Steam Matchmaking
- Steam Lobbies
- Steam Friends
- Steam Invitations
- Steam Networking Sockets
- Steam Rich Presence

## 22.3 Cross-platform Multiplayer

Windows, macOS und Linux sind gleichwertige Zielplattformen.

Spieler unterschiedlicher Betriebssysteme müssen gemeinsam spielen können.

Es existieren keine betriebssystemspezifischen Multiplayer-Pools.

Jedes unterstützte Betriebssystem muss sowohl als Host als auch als Client funktionieren.

| Host | Supported Clients |
|---|---|
| Windows | Windows, macOS, Linux |
| macOS | Windows, macOS, Linux |
| Linux | Windows, macOS, Linux |

## 22.4 Multiplayer Features

Die erste Version unterstützt:

- Public Lobbies
- Private Lobbies
- Lobby Browser
- Friend Invitations
- Join Friends
- Gemeinsame Lobby vor dem Spielstart für TCP und Steam, mit Lobby-Chat (DD-079)
- In-Game-Chat mit den Kanälen Alle, Team und Privat (DD-078)
- Wiederverbinden mit reserviertem Spielerplatz (DD-078)
- Platzwahl in der Lobby: Beitretende sind zuerst Zuschauer, freie Plätze werden automatisch zugewiesen und können gewechselt werden (DD-079)
- Der Host kann Zuschauer auf einen freien Platz setzen; der Lobbyname des Hosts erscheint bei allen Gästen (DD-087)
- Zuschauer ohne Befehle, auch in laufenden Partien; max. Verbindungen legt der Host fest (DD-079)
- Player Slots
- Player Colors
- Team Configuration
- AI Configuration
- Map Configuration
- Game Mode Configuration
- Victory Condition Configuration
- Synchronized Match Start
- Synchronized Gameplay
- Match Results

## 22.5 Hosting

Für die erste Version wird ein spielerbasierter Hosting-Ansatz bevorzugt.

Ein Spieler übernimmt die Rolle des Hosts.

Steam stellt die Infrastruktur für Lobby-Verwaltung und Netzwerkverbindungen bereit.

Eigene Dedicated Server sind nicht Bestandteil der ersten Version.

Direct Connect und Steam verwenden die hybride Synchronisation aus §28.7 (DD-004).

## 22.6 Match Lifecycle

1. Lobby erstellen (Host legt die max. Verbindungen fest).
2. Spieler einladen oder beitreten lassen; Beitretende sind Zuschauer und wählen einen freien Spielerplatz (DD-079).
3. Karte auswählen.
4. Spielmodus konfigurieren.
5. KI-Spieler hinzufügen.
6. Teams konfigurieren.
7. Host startet die Partie; Mitglieder ohne Platz schauen zu.
8. Spielwelt laden.
9. Synchronisierten Spielstart durchführen.
10. Partie spielen.
11. Partie speichern oder beenden.
12. Ergebnisübersicht anzeigen, sofern eine Partie abgeschlossen wurde.
13. Zur Lobby zurückkehren.

## 22.7 Multiplayer Game Speed

Das Spiel unterstützt synchronisierte Spielgeschwindigkeiten.

Vorgesehene Optionen:

- Pause
- Normal Speed
- Fast Speed
- Very Fast Speed

Die Spielgeschwindigkeit betrifft die gesamte autoritative Simulation.

Die Regeln für Änderungen der Spielgeschwindigkeit werden durch die Lobby-Konfiguration beziehungsweise definierte Zustimmungsregeln bestimmt.

Einzelne Spieler dürfen keine voneinander abweichenden Simulationsgeschwindigkeiten verwenden.

## 22.8 Multiplayer Save Games

Da Aufbaupartien mehrere Stunden oder mehrere Spielsitzungen dauern können, müssen Multiplayer-Partien gespeichert und später fortgesetzt werden können.

Gespeichert werden unter anderem:

- World State
- Player State
- Island Ownership
- Buildings
- Population
- Inventories
- Ships
- Trade Routes
- Military Units
- AI State
- Diplomatic Relations
- Match Configuration
- Simulation Tick

Der Host verwaltet den autoritativen Spielstand.

Beim erneuten Laden einer Partie öffnet der Host dieselbe Lobby wie für neue Partien, mit gesperrten Einstellungen (DD-079). Die gespeicherten menschlichen Spieler sind die Plätze. Spieler werden über die Steam-ID, sonst über den Namen automatisch ihrem ursprünglichen Platz zugeordnet und können wechseln. Beim Start übernimmt der Platz Name und Steam-ID des neuen Spielers; leere Plätze bleiben reserviert.

Die Unterstützung von Ersatzspielern oder der Übernahme durch KI wird separat definiert.

## 22.9 Connection Handling

Das Multiplayer-System muss folgende Situationen behandeln:

- Player Disconnect
- Host Disconnect
- Connection Timeout
- Packet Loss
- Network Latency
- Invalid Commands
- Synchronization Errors
- Incompatible Game Versions
- Incompatible Save Game Versions

Bei Verbindungsproblemen muss ein kontrolliertes Speichern beziehungsweise Beenden möglich sein, soweit der autoritative Spielzustand verfügbar ist.

Wiederverbinden (DD-078): Verliert ein Spieler die Verbindung, bleibt sein Platz reserviert und der Client verbindet sich automatisch neu. Ein Token (TCP) oder die Steam-ID ordnet ihn genau seinem Platz zu. Die Lobby-Option „Bei Verbindungsabbruch“ legt fest, ob die Partie pausiert (Standard, sichtbarer Countdown von 90 Sekunden, danach entscheidet der Host über weiteres Warten oder Fortsetzen) oder weiterläuft. Vom Host entfernte Spieler können nicht automatisch zurück.

Host Migration ist für die erste Version nicht zwingend erforderlich.

---

# 23. Save and Load System

## 23.1 Save Requirements

Das Speichern und Laden vollständiger Partien ist ein grundlegendes Feature.

Unterstützt werden:

- Manual Save
- Autosave
- Save Game Loading
- Singleplayer Saves
- Multiplayer Saves

## 23.2 Save Game Architecture

Spielstände enthalten den autoritativen Zustand der Spielsimulation.

Visuelle Objekte, Animationen und UI-Zustände müssen nicht vollständig serialisiert werden.

Die Spielwelt wird anhand des gespeicherten Simulationszustands wiederhergestellt.

## 23.3 Save Game Versioning

Jeder Spielstand besitzt eine definierte Version.

Die Architektur soll spätere Migrationen von Spielständen ermöglichen.

Inkompatible Spielstände müssen mit einer verständlichen Fehlermeldung behandelt werden.

## 23.4 Autosave

Das Spiel unterstützt konfigurierbare Autosave-Intervalle.

Mehrere rotierende Autosave-Dateien sollen verhindern, dass ein einzelner beschädigter Spielstand sämtliche Fortschritte unbrauchbar macht.

## 23.5 Cross-platform Save Compatibility

Spielstände sollen unabhängig vom Betriebssystem verwendbar sein.

Ein unter Windows gespeicherter Spielstand soll beispielsweise unter macOS oder Linux geladen werden können.

Steam Cloud kann später für die Synchronisierung persönlicher Spielstände ergänzt werden.

---

# 24. Camera System

## 24.1 Camera Perspective

Das Spiel verwendet eine erhöhte, isometrisch angelehnte 3D-Kameraperspektive.

Die Spielwelt soll klar lesbar sein und einen gemütlichen Miniaturwelt-Charakter besitzen.

## 24.2 Camera Controls

Vorgesehene Kamerafunktionen:

- WASD Movement
- Arrow Key Movement
- Edge Scrolling
- Mouse Dragging
- Zoom In
- Zoom Out
- Camera Rotation
- Minimap Navigation
- Focus Selected Ship
- Focus Selected Unit
- Focus Home Island
- Focus Selected Harbour

Die Minimap ist immer wie die Kamera ausgerichtet: Die Blickrichtung zeigt nach oben und die Minimap dreht sich bei Kamerarotation mit (DD-023).

Fährt die Maus auf der großen Karte (M) über eine Insel, zeigt eine Karte neben dem Zeiger ihren Namen, die Städte mit Besitzer (DD-123), die Pflanzen und die Zahl der Eisen- und Goldvorkommen. Unerkundete Inseln zeigen nur den Namen und den Hinweis zum Erkunden (DD-115, DD-116).

Die Kamera arbeitet unabhängig von der Spielsimulation.

## 24.3 Zoom Levels

Unterschiedliche Zoomstufen ermöglichen:

- Betrachtung einzelner Gebäude
- Stadtplanung
- Übersicht einer Insel
- Übersicht mehrerer Inseln
- Verwaltung von Handelsrouten

Die Lesbarkeit von Gebäuden, Schiffen und wichtigen Informationen muss bei allen relevanten Zoomstufen gewährleistet sein.

## 24.4 Photo Mode

Im Fotomodus (DD-170) fliegt jeder Spieler mit einer freien Kamera mit echter Perspektive durch die Welt und sieht einen gemalten Himmel, der zu Tageszeit und Wetter passt. Tageszeit, Wetter, Sonnenrichtung, Brennweite, Bloom und Tiefenunschärfe wählt er nur für seine eigene Ansicht. Kamerafahrten entstehen aus Wegpunkten, lassen sich speichern und für Trailer als Video exportieren. Im Einzelspiel kann die Partie dabei anhalten, im Mehrspieler läuft sie weiter. Befehle sind im Fotomodus nicht möglich.

---

# 25. Art Direction

## 25.1 Visual Style

Das Spiel soll eine eigenständige stilisierte Darstellung einer frühneuzeitlichen Inselwelt besitzen.

Die visuelle Ausrichtung orientiert sich an:

- Cozy Atmosphere
- Stylized Miniature World
- Historical Architecture
- Readable Silhouettes
- Warm Natural Colors
- Detailed but Readable Settlements
- Calm Maritime Landscapes

Die Darstellung soll charmant und lebendig wirken, statt Fotorealismus anzustreben.

Auch kleine Dinge wie Steine, Blumen, Gras und Schilf sitzen sichtbar fest am Boden und wiederholen sich nicht als Muster. (DD-177)

Verbindlicher Stil (DD-088): eine handgemalte Low-Poly-Miniaturwelt wie ein Tisch-Diorama. Warme Sonne mit weichen Schatten, steile Ziegeldächer, cremefarbener Putz, Fachwerk, runde Baumkronen, kantige warmgraue Felsen, gelbgrüne Wiesen, türkises Flachwasser und freundlich blaues Meer. Die Insel liegt deutlich über dem Meer (DD-089): Das Ufer ist eine steile Kante aus Erde und Geröll, kein Sandstrand, damit sofort klar ist, dass dort keine normalen Gebäude stehen können. Kai und Küstengebäude stehen eben auf Inselhöhe; zum Meer hin fällt eine gemauerte Kaimauer ab, Holz nur für Fischersteg und Helling (DD-095). Flüsse und Seen liegen knapp unter ihrem Ufer und stürzen an der Mündung ins Meer. Wasserfälle am Berg und an der Mündung reißen weiß auf, an ihrem Fuß stehen Gischt und spritzende Tropfen in der Luft (DD-169). Berge sind wuchtige Miniaturberge mit abgerundeten Kanten und wenigen großen Flächen in warmem Grau, bis etwa 6 Felder hoch. Der Fels beginnt mit einer klaren Stufe genau am Rand der Felsfelder, auf den Absätzen wachsen Gras und Büsche, selten liegt eine kleine Schneekappe auf dem Gipfel (DD-097). Minen und Steinbruch formen den Berg: Der Fels läuft um sie herum und steigt dahinter ohne Lücke an (DD-097). An der Küste liegen nur wenige Felsbrocken in kleinen Gruppen (DD-089). Kein Glanz, kein Bloom, kein Nebel, keine Tiefenunschärfe, kein feines Rauschen (Bloom und Tiefenunschärfe gibt es dezent nur im Fotomodus, DD-170). Alle Assets nutzen dieselbe Palette, dieselben Oberflächen und denselben Baukasten. Regeln, Maße und Arbeitsablauf: `docs/art-direction/`.

**Grundstimmung und Regionen (DD-167, DD-168):** Kräftiges, lebendiges Grün, warme Erde, türkises Küstenwasser und ein tiefes blaugrünes Meer. Je nach Lage auf der Karte sind Inseln sichtbar anders gefärbt: im Norden kühler und tiefer, im Osten frischer, im Süden goldener, im Westen türkiser. Das hängt nur von der Lage ab, nie vom Klimamodus oder den Ressourcen. Die Farbe des Meeres wandert so sanft über die Karte, dass kein Übergang zu sehen ist. Licht und Kamera sind überall gleich.

**Tag, Nacht und Wetter (DD-117):** Die Tageszeit wandert mit der Spielzeit, ein Tag dauert 40 Minuten bei 1x. Auf den hellen Nachmittag, den bisherigen Look, folgen goldene Stunde, Sonnenuntergang in Rosa, Violett und Orange und eine kurze dunkelblaue Mondnacht mit beleuchteten Fenstern und warmen Lichtinseln. Am Abend sind gut zwei Drittel der Fenster hell, tief in der Nacht nur noch wenige, kurz vor Tagesanbruch wieder ein paar mehr (DD-148). Unabhängig davon gibt es ab und zu Regen mit nassen Flächen, Nebel vor allem am Morgen und selten Sturm mit Blitzen und bewegter See, aber keinen Winter. Alles ist reine Optik ohne Wirkung auf die Regeln, für alle Mitspieler gleich und in den Einstellungen getrennt abschaltbar. Die Karte muss auch nachts und im Nebel lesbar bleiben.

## 25.2 Architecture

Gebäude orientieren sich an europäischer Architektur des frühen 17. Jahrhunderts.

Vorgesehene Materialien:

- Timber
- Plaster
- Brick
- Stone
- Clay Roof Tiles
- Wooden Roof Elements
- Canvas

Die Gebäude sollen ihre Funktion anhand ihrer Form und visuellen Details kommunizieren.

## 25.3 Population Tier Visuals

Jede Bevölkerungsstufe besitzt eine erkennbare architektonische Identität.

| Tier | Visual Direction |
|---|---|
| Pioneers | Kleine Block- und Bretterhütten mit Strohdach und Gemüsebeet |
| Settlers | Fachwerk auf Feldsteinsockel mit braunem Schindeldach und Blumengarten |
| Citizens | Stadthäuser aus Stein und Backstein mit roten Ziegeln, Außentreppen, Rundbögen und Erkern |
| Merchants | Hohe Häuser aus hellem Stein mit Stufen- und Schweifgiebeln, dunkelroten Ziegeln, Waren und Markise |
| Aristocrats | Weiße Palais mit Türmen, Kuppeln und Höfen unter Schiefer und Kupfer, Ziergarten |

Die Häuser werden mit jeder Stufe höher. Die fünf Varianten einer Stufe unterscheiden sich in der Form, nicht in Wandmaterial oder Dachfarbe (DD-120).

## 25.4 Production Visualization

Produktionsgebäude sollen ihre wirtschaftliche Funktion sichtbar darstellen.

Beispiele:

- Rauch aus Schornsteinen
- Arbeiter auf Feldern
- Windmühlen
- Wassermühlen: Das Rad dreht sich nur, während die Mühle mahlt. Dann läuft Wasser von den Schaufeln, es spritzt und schäumt (DD-175)
- Warenstapel
- Fischerboote
- Transportwagen
- Beladene Hafenanlagen
- Handwerker bei der Arbeit
- Schafe und Kühe auf der Weide um ihre Farm: je höher die Weide-Effizienz, desto mehr (höchstens 6 Schafe oder 4 Kühe). Ist die Farm pausiert oder brennt sie, laufen sie heim (DD-091). Darunter sind schwarze Schafe und schwarz-weisse Kühe. Welche Tiere eine Farm hat, ist bei allen Spielern gleich (DD-162)
- Arbeiter, Karren und Einheiten hüpfen vor dem Gebäude aus einem Staubwölkchen heraus und verschwinden davor wieder. Durch Wände läuft niemand (DD-122)
- Jeder Beruf hat eine eigene Bewegung mit passendem Werkzeug. Bäume wackeln bei jedem Axthieb und kippen am Ende um (DD-124)
- Ab und zu schert ein Schäfer ein Schaf und trägt die Wolle heim. Das Schaf ist danach dünn, bis die Wolle nachgewachsen ist (DD-124)
- Bei etwa zwei Dritteln der Fischerhütten rudert der Fischer im kleinen Boot hinaus und angelt dort, bei den übrigen angelt er auf dem Steg. Jede Hütte hat ihren eigenen Ablauf, der bei allen Spielern gleich ist (DD-151). Bei Nacht und Sturm bleiben die Boote am Steg, dann angeln alle vom Ufer aus (DD-153). Kommt ein grosses Schiff, rudern sie ruhig zur Seite und kehren danach zurück (DD-173)
- Der Jäger schiesst am Waldrand und trägt die Beute heim (DD-124). Ist Wild in der Nähe, erlegt er ein sichtbares Tier (DD-163)
- In grösseren Wäldern leben selten kleine Gruppen von Rehen und Wildschweinen am Waldrand und auf Lichtungen. Sie sind scheu und fliehen vor Menschen in den Wald. Der Ertrag der Jagdhütte hängt nicht von ihnen ab (DD-163)
- Zwischen den Wohnhäusern vertreiben sich Männer, Frauen und Kinder die Zeit, gekleidet und beschäftigt nach ihrer Stufe, auch bei Piraten und Eingeborenen. Etwa eine Szene pro 10 Häuser, nachts und bei Regen fast niemand. Ab und zu rennt ein Hund herum. Alle Spieler sehen dasselbe (DD-165)
- Selten streift eine Katze gemütlich über die Felder einer Farm oder schläft dort am Feldrand. Kommt ein Bauer zum Ernten nahe heran, steht sie auf und läuft weiter. Alle Spieler sehen dasselbe (DD-178)
- Ganz selten läuft ein Bigfoot kurz durch sehr dichten Wald, etwa einmal pro Spieltag irgendwo auf der Karte. Alle Spieler sehen dasselbe (DD-171)

## 25.5 Maritime Environment

Das Meer stellt einen grossen Teil der Spielwelt dar.

Die Darstellung umfasst:

- Animated Water
- Coastal Waves
- Ship Wakes
- Dunkler Wasserrand an jedem Rumpf, bei ruhenden Schiffen dazu ein dünner Schaumsaum und sanfte Wellenringe, die beim Losfahren im Wasser zurückbleiben. Im Sturm schlägt stattdessen die Dünung als Schaum an die Luvseite (DD-128)
- Animated Sails, sichtbare Ladung, Kanonen und Truppen an Deck (DD-126)
- Harbour Activity
- Ambient Sea Life
- Felsen im offenen Meer stehen auf dem Meeresgrund und haben verschiedene Formen: Türme, flache Klippen, Felsbogen, Tafelfels mit Gras, Platten, Zwillinge und Nadel. Alle Spieler sehen dieselben (DD-174)
- Ebenso selten taucht weit draussen ein Ungeheuer wie das von Loch Ness auf und wieder ab (DD-171)
- Reflexionen von Sonne und Mond, Regenringe, Seegang bei Sturm (DD-117)

Die visuelle Darstellung des Meeres darf die Performance und Lesbarkeit nicht unverhältnismässig beeinträchtigen.

## 25.6 Visual Identity

Das Spiel verwendet ausschliesslich eigene oder entsprechend lizenzierte Assets.

Originalassets, Gebäudeentwürfe, Benutzeroberflächen und Marken anderer Spiele werden nicht übernommen.

---

# 26. User Interface

## 26.1 Main Menu

Vorgesehene Menüpunkte:

- Continue
- Singleplayer
- Multiplayer
- Load Game
- Settings
- Credits
- Exit

Umgesetzt (DD-087): Continue lädt den neuesten ladbaren Stand (ohne Stand wird Singleplayer zur Primäraktion, bei laufender Mehrspielerpartie steht dort Rejoin), dann Singleplayer, Quick play, Multiplayer, Load game, Records, Settings und Quit to desktop. Jeder Eintrag nennt rechts, wohin er führt. Credits gibt es noch nicht, Entwickler-Szenarien nur in Debug-Builds.

Beim Programmstart und während eine Partie lädt, erscheint eine handgezeichnete alte Seekarte. Beim Laden zeigt ein Schiff auf seiner Route den Fortschritt (DD-119).

## 26.2 Ingame HUD

Das HUD enthält:

- Global Treasury
- Financial Balance
- Current Island
- Island Resource Overview
- Total Population
- Population Tiers
- Construction Menu
- Selection Panel
- Minimap
- Score Ranking (DD-053)
- Notifications
- Game Speed Controls
- Fleet Overview

Umgesetzt (DD-087), Anordnung bei 1920 × 1080: obere Leiste (48 px) mit Siedlungswahl (Tab), Kasse mit Bilanz pro Minute, Bevölkerung mit Stufen, angehefteten Waren der Insel unter der Kamera, „All goods“, Fensterknöpfen (Economy G, Fleet L, Diplomacy Y, Events N mit Zähler), Uhr, Tempo und Menü. Meldungen oben rechts, Auswahlpanel unten links (420 breit), Bauleiste und Baumenü unten mittig, Kartenbereich unten rechts mit Ziel, Punkteliste, Minimap und Ebenen-Schaltern (Territorium, Routen, Piraten; die Fruchtbarkeits-Icons schaltet man auf der großen Karte, DD-115). Die Minimap zeigt einen Ausschnitt von etwa 160 Feldern um die Kamera, das Mausrad zoomt bis zur ganzen Karte, M öffnet die große Karte mit der ganzen Welt. Fenster öffnen bei 240,140 mit 1440 × 800 und lassen Leiste, Bauleiste und Karte frei. Die frühere dauerhafte Tastenhilfe entfällt, Tastenkürzel stehen in Tooltips und unter Settings, Controls.

Das Score Ranking steht rechts über der Minimap und listet alle Spieler live, sortiert nach Punkten, in Spielerfarbe (der eigene Eintrag etwas größer, Tooltip mit Aufschlüsselung). Punkte (DD-053): fertige Gebäude 1 Punkt je 50 Baumünzen (mindestens 1); Bewohner Pioniere 1, Siedler 2, Bürger 3, Kaufleute 5, Aristokraten 8; jede hergestellte Ware 1 Punkt; dazu Geld (abgerundet 1 Punkt je 1000 Taler, Schulden 0) und Siedlungsfläche (1 Punkt je 100 Territoriumsfelder, DD-063). Die Punkte beeinflussen den Sieg nicht.

Zahlenfelder in Menüs und Fenstern sind tippbar. Das Mausrad ändert den Wert nur, wenn das Feld den Fokus hat (DD-113).

F10 blendet das HUD mit allen Fenstern und Markierungen in der Welt aus und wieder ein. Solange es weg ist, gehen nur Kamera und Tempo, und bei Mausbewegung zeigt ein kleiner Hinweis unten rechts die Taste. Esc, das Ergebnis der Partie, Verbindungsprobleme und Dialoge holen es ebenfalls zurück (DD-131).

## 26.3 Construction Interface

Das Baumenü wird nach Gebäudekategorien und Bevölkerungsstufen organisiert.

Gebäude zeigen:

- Construction Costs
- Maintenance Costs
- Required Population Tier
- Production Recipe
- Service Range
- Fertility Requirements
- Unlock Requirements

Noch nicht freigeschaltete Gebäude können angezeigt werden, sofern ihre Freischaltbedingungen verständlich kommuniziert werden.

Darstellung (DD-086): Das Baumenü ist ein Panel unten in der Bildschirmmitte über der Bauleiste. Es lässt sich mit „Offen lassen“ (Taste P) anheften und bleibt dann nach jedem Platzieren und nach Esc offen; ein anderes Gebäude wird direkt per Klick gewählt. Es verdeckt höchstens etwa 10 % eines 1080p-Bildschirms (umgesetzt 1000 × 212 px) und überlappt weder Auswahlpanel noch Minimap. Inhalt: Kategorie-Reiter, Suche, Gebäudekarten mit Name, Produkt-Icon und Münzkosten, nach Bevölkerungsstufe gruppiert, gesperrte Gebäude mit Bedingung und eigenem Stand (Stufen-Icon und „42 / 75“, im Tooltip als Balken, DD-127), fehlende Baustoffe rot. Rezept, Unterhalt, Größe und Platzierungsregeln stehen im Tooltip; bei vielen Gebäuden scrollt die Kartenreihe seitlich.

Platzieren (DD-087): Das Werkzeug bleibt nach jedem Platzieren aktiv, eine Moduszeile nennt Gebäude und Steuerung. Der Fußabdruck ist grün, bei blockiertem Feld rot und bei verletzter Regel (Küste, Fluss, Bergrand) gelb, der Grund steht in der ersten Zeile der Infokarte. Diese Karte hat einen festen Platz oben links unter der oberen Leiste, damit sie den Bauplatz nie verdeckt (DD-098). Der Trägerradius ist gestrichelt umrandet, Rohstoff-Erzeuger darin zeigen ein Plus, zu weit entfernte ein Kreuz. Bei Versorgungsgebäuden sind die versorgten Häuser grün eingefärbt, bei der Feuerwehr alle geschützten Gebäude; Häuser im Bereich ohne gemeinsame Straße sind orange. Dieselbe Markierung erscheint, wenn das fertige Gebäude ausgewählt ist (DD-099). Die Karte zeigt außerdem Kosten (Fehlendes rot), Lieferanten in Reichweite, Zahl der versorgten Häuser, Straßenanschluss und die erwartete Leistung pro Minute.

## 26.4 Population Interface

Der Spieler erhält eine Übersicht über:

- Population by Tier
- Current Residents
- Maximum Residents
- Happiness
- Goods Needs
- Service Needs
- Tax Rates
- Upgrade Eligibility

## 26.5 Production Statistics

Das Spiel besitzt eine zentrale Produktionsübersicht.

Diese zeigt pro Ware:

- Production Rate
- Consumption Rate
- Import Rate
- Export Rate
- Current Stock
- Storage Capacity
- Production Surplus
- Production Deficit

Die Übersicht kann nach einzelnen Inseln und der gesamten eigenen Wirtschaft gefiltert werden.

Eine spielerweite Statistik bedeutet nicht, dass Waren zwischen Inseln automatisch verfügbar sind.

Umgesetzt (DD-064, DD-087): Wirtschaftsfenster (Taste G) mit den Reitern Goods, Population, Finance und Statistics, für eine Insel oder alle. Goods zeigt pro Ware Bestand, Kapazität, Produktion, Verbrauch, Import, Export (aus Schiffsladungen abgeleitet), Bilanz und Trend, Defizite zuerst; das Detail nennt Kette, Engpass und Verkäufer, die Primäraktion folgt dem gewählten Defizit. Statistics zeigt Linien-Graphen für Produktion gegen Verbrauch, Lagerbestand, Kasse sowie Einnahmen gegen Ausgaben. Der Client tastet alle 10 Spielsekunden ab und hält 30 Minuten (nicht gespeichert). Produktion und Verbrauch sind Schätzungen: Rezeptrate × Effizienz × Auslastung bzw. Bewohner × Bedarf. Population (Taste C, ersetzt die Städteliste) zeigt Stufenkarten mit Bewohnern, Bedürfnissen in Prozent und Fortschritt zur nächsten Stufe, „Show houses missing X“ markiert die Häuser auf der Karte. Siedlungen werden im Kontorfenster umbenannt.

## 26.6 Financial Overview

Die Finanzübersicht zeigt:

- Current Treasury
- Tax Income
- Building Maintenance
- Ship Maintenance
- Military Maintenance
- Trade Income
- Trade Expenses
- Net Income
- Historical Financial Development

Umgesetzt (DD-087) als Reiter Finance im Wirtschaftsfenster: Verlauf der letzten 30 Minuten (alle 10 s abgetastet, Werte beim Überfahren), sechs Finanzzeilen plus Baukosten, Steuerregler mit Vorschau auf Taler pro Minute und Zufriedenheit, wirksam erst mit Apply, dazu Reset. Schulden erscheinen rot mit „In debt“, das Limit von -5000 im Tooltip.

## 26.7 Fleet Management

Neue Schiffe erhalten einen zeittypischen Namen aus zwei Wörtern (DD-146). Handelsschiffe, Kriegsschiffe, Truppentransporter, freie Händler und Piraten haben jeweils eigene Namenslisten. Die Vorgabe gilt nur für automatisch vergebene Namen.

Unter den Piratennamen kann auch „Black Pearl“ ausgelost werden (DD-147).

Der Spieler erhält eine zentrale Übersicht sämtlicher eigener Schiffe.

Informationen:

- Ship Name
- Ship Type
- Health
- Cargo
- Current Location
- Assigned Trade Route
- Current Command
- Maintenance Costs

Umgesetzt (DD-064, DD-087): Flottenfenster (Taste L) mit Flotte x/Limit, Name, Typ, Status mit Grund im Tooltip, Route, Fracht, Zustand, Unterhalt und Sprung zum Schiff, dazu ein Reiter für Handelsrouten. Klick wählt das Schiff und schließt, das Fadenkreuz springt ohne zu schließen, Doppelklick benennt um. Primäraktion „Assign route to X“ für ein freies Schiff, sonst New route. Schiffe und Marktwagen lassen sich umbenennen (1–32 Zeichen).

## 26.8 Trade Route Editor

Handelsrouten werden über eine eigenständige Benutzeroberfläche erstellt.

Der Editor ermöglicht:

- Auswahl von Inseln und Häfen
- Sortierung von Hafenstopps
- Konfiguration von Waren
- Konfiguration von Lademengen
- Zuweisung mehrerer Schiffe
- Aktivierung und Deaktivierung von Routen
- Visualisierung der Route auf der Weltkarte

Umgesetzt (DD-087): Der Editor dockt links (600 px) an, die Karte bleibt bedienbar. Ein Klick auf ein Kontor fügt einen Stopp hinzu, Stopps tragen nummerierte Marken und gestrichelte Strecken auf der Karte. Stoppkarten lassen sich verschieben und entfernen, Warnungen (z. B. Piratenrevier) stehen direkt am Stopp. Änderungen sind Entwürfe bis Save route, Revert verwirft sie, Schließen fragt einmal nach.

„Assign route“ am Schiff öffnet den Editor direkt mit einer neuen Route, solange der Spieler keine Schiffsroute hat, sonst zuerst die Liste der Routen. Eine so angelegte Route übernimmt die ausgewählten Schiffe beim Speichern (DD-114).

## 26.9 Diplomacy Interface

Die Diplomatieübersicht zeigt:

- Available Players
- Diplomatic Relations
- Trade Agreements
- Alliances
- War States
- Available Diplomatic Actions

## 26.10 Notifications

Benachrichtigungen informieren über:

- Missing Consumer Goods
- Production Bottlenecks
- Full Storage
- Financial Problems
- New Population Tiers
- Building Unlocks
- Trade Route Failures
- Ships Under Attack
- Fires
- Diseases
- Diplomatic Events

Benachrichtigungen sollen priorisiert werden, damit der Spieler bei grossen Städten nicht mit unwichtigen Meldungen überflutet wird.

Ereignisliste (DD-064, Taste N): sammelt die Meldungen der Simulation (Schiff fertig oder verkauft, Mine erschöpft, Brand, Pest, Auswanderung, Verfall, Handel u. a.) mit Spielzeit und Sprung zum Ort; höchstens 100 Einträge, gleiche Meldungen innerhalb von 60 s zusammengefasst. Seit DD-087 stehen ungelöste Meldungen oben und nur sie zählen am HUD-Knopf; Prioritäts-Chips, Themen-Reiter, Show resolved, Stummschalten pro Art, ein Detail mit Lösungsschritten und die passende Lösung als Primäraktion. Neue Meldungen erscheinen oben rechts als höchstens 3 Karten (dringend, Warnung, Info), der Rest sammelt sich in einem Chip; dringende bleiben bis zur Lösung, andere verblassen nach 12 s in die Ereignisliste.

Brände sind dringend, solange es brennt, abgebrannte Gebäude, bis die Ruine weg ist (DD-103). Zusammengefasste Meldungen bleiben offen, bis alle betroffenen Gebäude gelöst sind. Brände und Pestfälle, die beim Start oder nach dem Laden schon laufen, werden sofort gemeldet.

## 26.11 Quality of Life

Vorgesehene Funktionen:

- Configurable Hotkeys
- Building Copy Tool
- Blueprint Mode
- Multi-building Placement
- Production Chain Tooltips
- Island Switching Shortcuts
- Ship Control Groups
- Searchable Building Menu
- Resource Forecasting
- Trade Route Warnings
- Adjustable Game Speed
- Pause Functionality
- Autosave
- Movable Windows: Spielfenster an der Kopfzeile verschieben, Doppelklick setzt den Platz zurück (DD-102)
- Hide UI: Oberfläche mit F10 ausblenden (DD-131)
- Photo Mode: freie Kamera mit gemaltem Himmel, Taste F6 (DD-170, §24.4)

## 26.12 Accessibility

Grundlegende Anforderungen:

- Skalierbare Benutzeroberfläche
- Gut lesbare Typografie
- Konfigurierbare Tastaturbelegung
- Anpassbare Audio-Lautstärken
- Verständliche Farbcodierung
- Informationen nicht ausschliesslich durch Farbe kommunizieren
- Unterstützung unterschiedlicher Bildschirmauflösungen
- Unterstützung von High-DPI-Displays

## 26.13 Bildschirmformate und Menü-Gestaltung (DD-084)

- Das Spiel muss auf normalen 16:9-Bildschirmen (z. B. 1920×1080) und auf Widescreen 21:9 (z. B. 2560×1080, 3440×1440) funktionieren. Inhalte dürfen auf breiten Bildschirmen nicht unlesbar gestreckt werden.
- Die Oberfläche ist für ein ernstzunehmendes Desktop-Spiel gedacht: professionell, gut lesbare Schrift, jedes Element hat einen Nutzen für den Spieler.
- Jede Ansicht hat genau eine klar erkennbare Primäraktion, die den Spieler führt.
- Spielmechaniken werden über Tooltips erklärt statt über Fliesstext in der Ansicht, damit die Oberfläche nicht überladen wird.
- Keine typischen KI-Design-Muster (z. B. Karten mit farbigem Rand links), keine Dekoration ohne Funktion.
- Neue Menü-Funktionen (DD-085): Bereit-Status für Gäste, eigene Farbwahl für Gäste, Lobby-Details im Browser, Natives-Schalter in der Lobby, Anzeige-Einstellungen (Fenstermodus, Auflösung, Bildschirm, VSync, Bildratenbegrenzung, 3D-Renderskalierung, UI-Skalierung, Breitbild-Layout).
- Dynamische Inhalte dürfen nie über den Bildschirmrand laufen: Listen scrollen innerhalb ihres Panels, lange Namen werden gekürzt und per Tooltip vollständig gezeigt, Dialoge haben eine maximale Höhe mit scrollbarem Inhalt und festem Fuß. Die genauen Regeln stehen im Penpot-Entwurf (Seite Design System, „Dynamic content and overflow“).
- Entwurf der gesamten Oberfläche (Menü, Lobby, In-Game): Penpot-Datei „Island Economy Rts“, exportiert nach `docs/ui-design/` (Frames, exakte Maße, Notizen je Ansicht). Seit DD-087 ist der Entwurf samt seiner „New“-Vorschläge verbindlich und wird vollständig umgesetzt.

## 26.14 Einsteiger-Guide (DD-118, DD-130, DD-132)

- Am Anfang einer neuen Partie fragt das Spiel jeden Spieler für sich, ob er den Guide will, mit „Don't show this again“. Die Einstellungen schalten die Frage wieder ein, das Match-Menü startet und beendet den Guide jederzeit.
- Der Guide läuft in der normalen Partie mit und sperrt nichts. Im Einzelspieler steht das Spiel, solange die Frage offen ist, im Mehrspieler läuft es weiter.
- Eine Karte rechts zeigt den Teil und „Schritt x von y“, die Aufgaben mit Zählern und Hinweise bei Problemen. Pointer markieren das nächste Bedienelement oder den Ort in der Welt. Eingeklappt zeigt die Karte nur den Schritt, die Pointer ruhen dann.
- Teil 1: Siedlung gründen, Holz, Nahrung, Marktplatz, 10 Pionierhäuser, Steuern, Werkzeug vom Freien Händler (Kaufangebot im Kontor oder Fahrt zu seinem Hafen), Aufstieg eines Hauses, neue Bedürfnisse der Siedler.
- Teil 2 bis zum ersten Bürgerhaus: Stoff, Kapelle, 15 Siedler, Feuerwache, Ziegel, mehr Bauland, 50 Siedler, Taverne, Inseln erkunden, Kolonie gründen, Alkohol und Tabak oder Gewürze, Handelsroute, Schule mit 100 Siedlern, Aufstieg. Wächst alles zu Hause, entfallen Erkunden, Kolonie und Route.
- Bauvorschlag: Solange der Guide läuft, zeigt jedes gewählte Gebäude einen Platz mit vollem Nutzen samt Strasse zum Kontor, das Strassen-Werkzeug die Strecke für ein Gebäude ohne Anschluss. Reine Anzeige, der Spieler baut selbst.
- Der Vorschlag bleibt stehen, bis er gebaut oder verbaut ist (DD-132). Nach dem Bauen ist nur noch die fehlende Strasse markiert, das Gebäude bleibt in der Hand. Ein neuer Platz kommt erst, wenn die Strasse steht und der Guide noch eines verlangt oder der Spieler das Gebäude neu wählt. Von einer angefangenen Strasse bleiben die restlichen Felder markiert. Häuser kommen in Gruppen von bis zu 4 festen Plätzen, dann ihre Strasse, dann die nächste Gruppe.
- Geld: Ein Gebäude ist erst dran, wenn die Steuern seinen Unterhalt tragen und eine Reserve bleibt. Sonst kommt zuerst eine Aufgabe, die Geld bringt.
- Wird das Bauland knapp, kommt zuerst ein weiterer Marktplatz.
- Beim Erkunden zeigt der Guide die nächste unbekannte Insel, ohne zu verraten, was dort wächst.
- Erledigte Schritte bleiben erledigt. Nach Laden oder Wiederverbinden geht der Guide beim letzten Schritt weiter.

---

# 27. Audio Design

## 27.1 Environmental Audio

Umgebungsgeräusche sollen eine ruhige und lebendige Inselwelt erzeugen.

Beispiele:

- Ocean Waves
- Wind
- Birds
- Seagulls
- Forest Ambience
- Harbour Ambience
- City Ambience

## 27.2 Production Audio

Produktionsgebäude erhalten passende Soundeffekte.

Beispiele:

- Woodcutting
- Farming
- Milling
- Smithing
- Construction
- Market Activity

## 27.3 Maritime Audio

- Ship Movement
- Sailing
- Harbour Bells
- Cargo Loading
- Cannon Fire
- Ship Selection
- Command Confirmation

## 27.4 Music

Die Musik soll den historischen und gemütlichen Charakter des Spiels unterstützen.

Die musikalische Ausrichtung soll langfristige Spielsitzungen ermöglichen, ohne aufdringlich zu wirken.

## 27.5 Umsetzung (DD-135)

Ein kurzer, weicher Impuls begleitet Warnungen. Beim Platzieren und Ausbauen von Gebäuden erklingt ein gedämpftes Holzklopfen (DD-141). Die Auswahl von Gebäuden, Schiffen und Truppen klingt wie ein sanft abgelegtes Buch und ist etwas leiser als der Bauton (DD-142).

Beim Öffnen der großen Karte mit M hört man einmal das Entrollen der Karte mit hellem Papierrascheln und einem leisen Luftzug (DD-144). Der eigens erzeugte Kartenton gehört zu den Oberflächentönen. Beim Schließen bleibt die Karte stumm.

Die übrigen Klänge stammen aus CC0-Aufnahmen. Die Umgebung mischt sich nach dem Kameraausschnitt, Tageszeit und Wetter. Die Vogel-Schleife bleibt; der laute Einzelruf darin ist leiser und seltener, an der Küste kommen Möwen dazu (DD-140). Die Hafenumgebung enthält keine gepfiffene Melodie (DD-138). Einzelgeräusche werden beim Herauszoomen leiser, in der Pause verstummt die Arbeit. Zwischen Musikstücken liegen 1 bis 3 Minuten Pause. Die Lautstärke ist für Gesamt, Musik, Umgebung, Effekte und Oberfläche einstellbar.

---

# 28. Technical Architecture

## 28.1 Technology Stack

| Area | Technology |
|---|---|
| Game Engine | Godot 4 |
| Client | Godot |
| Primary Language | C# / .NET, proposed |
| Rendering | Godot 3D |
| Camera | Orthographic |
| Simulation | Fixed-Tick Simulation |
| Steam Integration | Steamworks-compatible integration |
| Lobby Management | Steam Matchmaking and Lobbies |
| Network Transport | Steam Networking Sockets |
| Networking Model | Host-authoritative or alternative, TBD |
| Content Definitions | Data-driven Architecture |
| Save System | Versioned Simulation Serialization |
| CI/CD | GitHub Actions |

Die konkreten Versionen und Bibliotheken werden anhand ihrer technischen Eignung und plattformübergreifenden Kompatibilität ausgewählt.

## 28.2 Architectural Principles

- Separation of Simulation and Presentation
- Multiplayer-first Architecture
- Cross-platform-first Development
- Command-based Player Interaction
- Data-driven Game Content
- Testable Simulation
- Versioned Network Protocol
- Modular Gameplay Systems
- Performance-oriented Entity Management
- Serializable Game State

## 28.3 Simulation Layer

Die Spielsimulation wird unabhängig von der visuellen Darstellung implementiert.

Sie verwaltet:

- Players
- Islands
- Territory
- Buildings
- Road Networks
- Population
- Population Needs
- Production
- Resource Inventories
- Transport Jobs
- Finances
- Ships
- Ship Navigation
- Trade Routes
- Trading
- Diplomacy
- Military Units
- Combat
- AI
- Match Rules
- Victory Conditions
- Save Game State

Die Simulation stellt die autoritative Quelle des Spielzustands dar.

## 28.4 Presentation Layer

Die Godot-Präsentationsschicht ist verantwortlich für:

- Rendering
- Animation
- Camera
- User Interface
- Audio
- Visual Effects
- Input Processing
- Selection
- World Visualization
- Command Feedback

Die Präsentationsschicht darf keine eigenständigen autoritativen Änderungen am Spielzustand vornehmen.

## 28.5 Command System

Sämtliche spielrelevanten Aktionen werden als Commands an die Simulation übergeben.

Beispiele:

- FoundSettlementCommand
- PlaceBuildingCommand
- DemolishBuildingCommand
- PlaceRoadCommand
- UpgradeResidenceCommand
- SetTaxRateCommand
- SetBuildingEnabledCommand
- BuildShipCommand
- MoveShipCommand
- LoadCargoCommand
- UnloadCargoCommand
- CreateTradeRouteCommand
- UpdateTradeRouteCommand
- AssignShipToRouteCommand
- BuyGoodsCommand
- SellGoodsCommand
- SetTradeOfferCommand
- ProposeAgreementCommand
- DeclareWarCommand
- RecruitUnitCommand
- AttackTargetCommand
- SetGameSpeedCommand

Commands werden validiert und entsprechend der gewählten Netzwerkarchitektur verarbeitet.

Menschliche Spieler und KI-Spieler verwenden dieselbe grundlegende Schnittstelle.

## 28.6 Fixed-Tick Simulation

Die Simulation wird mit einer definierten Tickrate ausgeführt.

Vorläufiges Ziel:

- 20 Simulation Ticks per Second

Unterschiedliche Subsysteme können mit unterschiedlichen Aktualisierungsintervallen arbeiten.

Beispielsweise benötigen Steuerberechnungen und Bevölkerungswachstum keine Aktualisierung in jedem Simulationstick.

Schiffsbewegung und militärische Einheitensteuerung benötigen hingegen eine höhere Aktualisierungsfrequenz.

## 28.7 Networking Architecture

Der Host validiert die Befehle, bestimmt ihre Reihenfolge und gibt die Simulationsschritte vor. Gäste führen diese Schritte lokal aus. Der Host wartet während der Partie nicht auf die Bestätigung aller Gäste. Eigene Schiffe reagieren beim Gast durch lokale Bewegungsvorhersage sofort (DD-003, DD-004).

Beim Beitritt erhält der Gast einen vollständigen Spielstand. Regelmässige Prüfsummen erkennen Abweichungen. Ein betroffener Gast kann seinen Zustand einzeln vom Host wiederherstellen. Bei wiederholten Problemen erhält er regelmässig vollständige Spielstände. Die Messwerte und das Protokoll sind in [Multiplayer](technical/Multiplayer.md) dokumentiert. Deterministic Lockstep bleibt eine mögliche Alternative für spätere Vergleiche.

Entscheidungskriterien:

- Network Bandwidth
- Simulation Performance
- Cross-platform Compatibility
- Responsiveness
- Multiplayer Stability
- Save and Load Support
- Reconnect Support
- Development Complexity
- Desync Risk

Singleplayer und Multiplayer verwenden dieselben Gameplay-Systeme.

## 28.8 Data-driven Content

Spielinhalte werden möglichst unabhängig von der Implementierung der Gameplay-Systeme definiert.

Dazu gehören:

- Resource Definitions
- Population Tier Definitions
- Population Need Definitions
- Building Definitions
- Production Recipes
- Fertility Definitions
- Island Definitions
- Ship Definitions
- Unit Definitions
- AI Difficulty Definitions
- Event Definitions
- Victory Condition Definitions

Dadurch können Balancing und Content-Erweiterungen ohne grundlegende Änderungen der Gameplay-Systeme vorgenommen werden.

## 28.9 Entity Management

Die Architektur muss eine grosse Anzahl wirtschaftlicher und visueller Objekte unterstützen.

Nicht jeder dargestellte Einwohner benötigt:

- Eine eigenständige Gameplay-Entität
- Eine vollständige Godot Node-Hierarchie
- Eine eigene Physiksimulation
- Eine individuelle Netzwerksynchronisation

Die Bevölkerung wird primär aggregiert pro Wohnhaus simuliert.

Visuelle Einwohner können unabhängig davon durch optimierte Präsentationssysteme dargestellt werden.

## 28.10 Navigation Systems

Das Spiel benötigt unterschiedliche Navigationsmodelle.

### Building Grid

Verantwortlich für:

- Building Placement
- Building Footprints
- Territory
- Terrain Validation

### Road Network Navigation

Verantwortlich für:

- Transport Carts
- Economic Transport
- Service Connectivity
- Road-based Movement

### Land Navigation

Verantwortlich für:

- Military Units
- Directly Controllable Land Units
- Market Carts (DD-074)

Umgesetzt als abgeleiteter Cache `LandNavigation` nach dem Vorbild von `WaterNavigation`: Begehbarkeit pro Feld und Besitzer (Tore), Komponenten pro Insel, A* mit Wegtempo und String-Pulling mit Radius; Neuaufbau bei Änderungen des Gebäudelayouts, nicht gespeichert ([LandNavigation.md](design/LandNavigation.md)).

### Maritime Navigation

Verantwortlich für:

- Trading Ships
- Warships
- Trade Routes
- Harbour Access
- Island Avoidance

Die Systeme können gemeinsame Datenstrukturen verwenden, sofern ihre unterschiedlichen Anforderungen berücksichtigt werden.

## 28.11 Time Management

Die Simulation unterstützt unterschiedliche Spielgeschwindigkeiten und Pause.

Eine Veränderung der Spielgeschwindigkeit muss sämtliche zeitabhängigen Gameplay-Systeme konsistent beeinflussen.

Rendering, Kamera und Benutzeroberfläche bleiben unabhängig von der Spielgeschwindigkeit.

## 28.12 Performance Targets

Vorläufige langfristige Entwicklungsziele:

| Metric | Target |
|---|---|
| Players per Match | Up to 10 (DD-094) |
| Islands per Map | 16–32 |
| Buildings per Player | Up to 2,000 |
| Total Buildings | Up to 8,000 |
| Total Simulated Population | 50,000+ aggregated residents |
| Active Ships per Player | Up to 50 |
| Simulation Tickrate | 20 Hz |
| Rendering Framerate | 60 FPS on a dedicated GPU (Medium), 30 FPS late in the match on integrated graphics (Low, 1080p) (DD-094) |
| Local Command Feedback | Within one rendered frame |
| Online Command Latency | TBD |

Die Einwohnerzahl beschreibt aggregierte Bevölkerung und nicht dieselbe Anzahl vollständig simulierter Einzelpersonen.

Sämtliche Performance-Werte sind vorläufig und müssen durch technische Prototypen validiert werden.

## 28.13 Automated Testing

Vorgesehene Testbereiche:

- Resource Inventories
- Resource Conservation
- Production Recipes
- Production Timing
- Population Growth
- Population Needs
- Residence Upgrades
- Financial Calculations
- Tax Calculations
- Building Placement
- Territorial Ownership
- Road Connectivity
- Logistics
- Ship Navigation
- Cargo Transfer
- Trade Routes
- Trading Transactions
- Combat
- AI Behaviour
- Victory Conditions
- Save Game Serialization
- Multiplayer Synchronization

## 28.14 Debugging Tools

Vorgesehene Entwicklungswerkzeuge:

- Simulation Inspector
- Resource Inspector
- Building Inspector
- Population Inspector
- Financial Inspector
- Production Debugger
- Road Network Visualization
- Transport Job Visualization
- Ship Path Visualization
- Trade Route Visualization
- AI Decision Inspector
- Network Statistics
- Performance Metrics
- Simulation Tick Visualization

Umgesetzt: In Dev-Builds öffnet F8 das allgemeine Debug-Panel, F9 ein eigenes Audio-Debugfenster (DD-139). Das Audiofenster zeigt laufende Musik, Umgebungsschichten, Weltschleifen und Busse, protokolliert One-Shots mit Ablehnungsgrund und gibt jedem Sound einen stabilen, kopierbaren Namen (`ambience/harbour`, `ui/click_2`). Ein Sound oder ein Bus lässt sich isoliert hören; „Back to game sound“ stellt die laufende Spielmischung wieder her, ohne die gespeicherten Lautstärken zu ändern. Automatisierte Läufe bleiben stumm.

---

# 29. Cross-platform Requirements

## 29.1 Mandatory Platforms

Das Spiel muss von Beginn an nativ auf Windows, macOS und Linux entwickelt, gebaut und ausgeführt werden können.

Alle drei Betriebssysteme sind gleichwertige Zielplattformen.

macOS und Linux dürfen nicht als spätere optionale Portierungen behandelt werden.

## 29.2 Target Architectures

| Operating System | Architecture |
|---|---|
| Windows | x86_64 |
| macOS | ARM64 – Apple Silicon |
| macOS | x86_64 – Intel, subject to dependency compatibility |
| Linux | x86_64 |

Windows ARM64 und Linux ARM64 sind optionale spätere Erweiterungen.

Die Betriebssystemanforderungen sind verbindlich. Die konkreten CPU-Architekturen werden anhand der verfügbaren nativen Abhängigkeiten finalisiert.

## 29.3 Dependency Requirements

Alle verwendeten Bibliotheken müssen bezüglich folgender Eigenschaften evaluiert werden:

- Windows Compatibility
- macOS Compatibility
- Linux Compatibility
- CPU Architecture Compatibility
- Godot Compatibility
- .NET Compatibility
- Licensing
- Maintenance Status
- Native Library Packaging

Insbesondere die Steamworks-Integration muss frühzeitig auf allen Zielplattformen validiert werden.

## 29.4 Portable Application Design

Die Anwendung verwendet:

- Plattformunabhängige Dateipfade
- Plattformunabhängige Netzwerkprotokolle
- Portable Datenformate
- Plattformunabhängige Spielstände
- Konfigurierbare Eingabesteuerung
- Geeignete plattformübergreifende Rendering-APIs

Betriebssystemspezifische Implementierungen werden hinter klar definierten Schnittstellen gekapselt.

## 29.5 Desktop Export

Für alle unterstützten Plattformen müssen reproduzierbare Godot-Exports verfügbar sein.

| Platform | Package |
|---|---|
| Windows | ZIP containing executable and dependencies |
| macOS | Application Bundle packaged as ZIP |
| Linux | TAR.GZ containing executable and dependencies |

Exports müssen sämtliche benötigten Assets, Content Definitions und nativen Bibliotheken enthalten.

## 29.6 Continuous Integration

GitHub Actions führt automatisierte Builds und Tests für folgende Plattformen aus:

- Windows
- macOS
- Linux

Eine separate Build-Pipeline erzeugt herunterladbare Entwicklungs- und Release-Artefakte.

Die tatsächliche Ausführbarkeit exportierter Anwendungen muss zusätzlich durch Runtime-Tests validiert werden.

## 29.7 Steam Crossplay

Alle Plattformen verwenden:

- Dieselbe Steam App ID
- Dasselbe kompatible Netzwerkprotokoll
- Dieselben Gameplay-Regeln
- Dieselben Content Definitions
- Gemeinsame Multiplayer-Lobbys

Spieler können unabhängig vom Betriebssystem gemeinsam an einer Partie teilnehmen.

## 29.8 Platform Verification

Die Plattformkompatibilität wird in einer Verification Matrix dokumentiert.

Separat erfasst werden:

- Compilation
- Automated Tests
- Export
- Native Application Startup
- Offline Gameplay
- Steam Initialization
- Steam Lobby Management
- Multiplayer Hosting
- Multiplayer Joining
- Cross-platform Save Compatibility

Nicht getestete Funktionalität darf nicht als erfolgreich verifiziert dargestellt werden.

---

# 30. Initial Release Scope

## 30.1 Release Vision

Version 1.0 soll ein vollständig funktionsfähiges Insel-Aufbau-Strategiespiel darstellen.

Spieler müssen eine vollständige Wirtschaft von der Gründung ihrer ersten Siedlung bis zur Entwicklung einer wohlhabenden Stadt mit Aristokraten aufbauen können.

Mehrere Inseln müssen über automatisierte Handelsrouten miteinander verbunden werden können.

Das Spiel muss sowohl alleine als auch online mit anderen menschlichen Spielern und KI-Spielern funktionieren.

## 30.2 Must Have – World

- Island Archipelago
- Multiple Playable Islands
- Natural Resources
- Island Fertilities
- Island Exploration
- Settlement Founding
- Territorial Ownership
- Multiple Settlements per Player

## 30.3 Must Have – Economy

- Five Population Tiers
- Population Growth
- Population Needs
- Residence Upgrades
- Consumer Goods
- Luxury Goods
- Core Production Chains
- Building Construction
- Road Network
- Island Inventories
- Autonomous Logistics
- Storage Capacity
- Tax System
- Financial Balance
- Operating Costs
- Building Unlocks

## 30.4 Must Have – Maritime Gameplay

- Direct Ship Control
- Trading Ships
- Warships
- Ship Construction
- Ship Cargo
- Harbour Management
- Manual Cargo Transfer
- Automated Trade Routes
- Multiple Harbour Stops
- Internal Island Trade
- Player Trading
- Neutral Traders

## 30.5 Must Have – Military and Diplomacy

- Basic Land Military Units
- Naval Combat
- Military Recruitment
- Military Goods Production
- Defensive Buildings
- Responsive Unit Control
- Basic Diplomacy
- Trade Agreements
- Peace and War States

## 30.6 Must Have – Game Modes

- Singleplayer Continuous Game
- Singleplayer vs AI
- Online Continuous Game
- Online Skirmish
- Player vs Player
- Cooperative Multiplayer
- Team-based Multiplayer
- Mixed Human and AI Players
- Peaceful Mode
- Economic Victory Condition
- Military Victory Condition

## 30.7 Must Have – Artificial Intelligence

- Exploration AI
- Settlement AI
- Economy AI
- Population AI
- Financial AI
- Trade AI
- Military AI
- Strategic AI
- Easy Difficulty
- Medium Difficulty
- Hard Difficulty
- Unbeatable Difficulty

## 30.8 Must Have – Multiplayer

- Steam Integration
- Steam Lobbies
- Lobby Browser
- Friend Invitations
- Ready System
- Match Configuration
- Cross-platform Multiplayer
- Synchronized Gameplay
- Connection Error Handling
- Multiplayer Save Games
- Multiplayer Save Restoration

## 30.9 Must Have – Presentation

- Functional User Interface
- RTS Camera
- Minimap
- Resource Overview
- Population Overview
- Production Statistics
- Financial Overview
- Fleet Management
- Trade Route Editor
- Basic Diplomacy Interface
- Building Visualization
- Ship Visualization
- Basic Animations
- Audio Feedback

## 30.10 Must Have – Technical

- Windows Native Build
- macOS Native Build
- Linux Native Build
- Simulation and Presentation Separation
- Fixed-Tick Simulation
- Command System
- Data-driven Content
- Versioned Save Games
- Automated Tests
- Cross-platform CI/CD
- Performance Monitoring

## 30.11 Scope Pending

Folgende Funktionen gehören zur erweiterten Spielvision.

Der genaue Umfang in Version 1.0 muss noch festgelegt werden.

- Procedural Map Generation
- Pirates
- Fire Disasters
- Diseases
- Population Unrest
- Monumental Buildings
- Advanced Military Units
- Advanced Naval Combat
- Advanced Diplomatic Agreements
- Dynamic Market Prices
- Advanced Harbour Infrastructure
- Advanced Blueprint System
- Multiplayer Reconnect
- Steam Cloud Saves
- Historical Statistics
- Additional Victory Conditions

## 30.12 Out of Scope

Folgende Funktionen sind nicht Bestandteil der initialen Version.

- Additional Playable Cultures
- Multiple Historical Eras
- Story Campaign
- Mission System
- Quest System
- Ranked Matchmaking
- Competitive Seasons
- Dedicated Server Infrastructure
- Shared Control of a Single Economy
- Public Map Editor
- Modding Support
- Steam Workshop
- Replay System
- Mobile Platforms
- Console Platforms
- Web Browser Version

---

# 31. Development Roadmap

## Phase 1 – Technical Foundation

Ziel ist eine testbare technische Grundlage.

Deliverables:

- Godot Project Setup
- Cross-platform Project Configuration
- Simulation Architecture
- Command System
- Fixed-Tick Simulation
- Entity Management
- Basic Main Menu
- RTS Camera
- Steam Integration Prototype
- Multiplayer Synchronization Prototype
- Save Game Architecture Prototype
- Automated Tests
- Windows, macOS and Linux CI

## Phase 2 – Island World and Ships

Deliverables:

- Island Map
- Terrain System
- Ocean Rendering
- Building Grid
- Maritime Navigation
- Basic Ship Entities
- Ship Selection
- Direct Ship Control
- Group Movement
- Cargo Inventories
- Island Exploration
- Minimap

Am Ende dieser Phase muss der Spieler bereits eine Inselwelt erkunden und Schiffe direkt steuern können.

## Phase 3 – Settlement and Basic Economy

Deliverables:

- Trading Post
- Territory System
- Road Network
- Marketplace
- Residence
- Island Inventory
- Building Placement
- Wood Production
- Fish Production
- Cloth Production
- Basic Logistics
- Production Buildings
- Construction Costs

## Phase 4 – Population and Finances

Deliverables:

- Population Growth
- Population Needs
- Happiness
- Five Population Tiers
- Residence Upgrades
- Building Unlocks
- Tax System
- Operating Costs
- Financial Overview
- Public Services

## Phase 5 – Trade and Maritime Logistics

Deliverables:

- Shipyards
- Ship Construction
- Harbour Management
- Manual Cargo Transfer
- Automated Trade Routes
- Multiple Harbour Stops
- Inter-island Transportation
- Player Trading
- Neutral Traders
- Trade Route Editor

## Phase 6 – Complete Economy

Deliverables:

- Agricultural Production Chains
- Plantation Production Chains
- Advanced Food Production
- Mining
- Metal Production
- Tool Production
- Luxury Goods
- Island Fertilities
- Population Consumption Balancing
- Production Statistics

## Phase 7 – Military and Diplomacy

Deliverables:

- Military Recruitment
- Military Goods
- Land Units
- Warships
- Land Combat
- Naval Combat
- Defensive Buildings
- Trade Agreements
- Peace and War States
- Military Victory Conditions

## Phase 8 – Artificial Intelligence

Deliverables:

- Exploration AI
- Settlement AI
- Economy AI
- Population AI
- Financial AI
- Trade Route AI
- Diplomacy AI
- Military AI
- Four Difficulty Levels

## Phase 9 – Complete Multiplayer and Game Modes

Deliverables:

- Steam Lobby Management
- Complete Match Configuration
- Human and AI Player Slots
- Team System
- Continuous Game
- Skirmish
- Peaceful Mode
- Victory Conditions
- Singleplayer Save and Load
- Multiplayer Save and Load
- Match Results
- Cross-platform Multiplayer Validation

## Phase 10 – Polish and Optimization

Deliverables:

- Final Art Direction
- Building Models
- Ship Models
- Environment Assets
- Character Animations
- Improved User Interface
- Sound Effects
- Music
- Performance Optimization
- Multiplayer Stability
- Economic Balancing
- AI Balancing
- Bug Fixes
- Steam Release Preparation

---

# 32. Definition of Done – Version 1.0

Version 1.0 gilt als funktional vollständig, wenn:

- Spieler eine Inselwelt erkunden können.
- Spieler eigene Siedlungen gründen können.
- Städte über ein funktionierendes Strassennetz verfügen.
- Produktionsketten vollständig funktionieren.
- Waren produziert, gelagert und transportiert werden.
- Jede Insel eigene wirtschaftliche Bestände besitzt.
- Einwohner automatisch in Wohnhäuser einziehen.
- Sämtliche fünf Bevölkerungsstufen erreicht werden können.
- Bevölkerungsbedürfnisse wirtschaftlich erfüllt werden können.
- Wohnhäuser aufgewertet werden können.
- Steuern und Betriebskosten funktionieren.
- Spieler eine langfristig profitable Wirtschaft aufbauen können.
- Spieler mehrere Inseln besiedeln können.
- Inseln unterschiedliche wirtschaftliche Spezialisierungen ermöglichen.
- Schiffe direkt und responsiv gesteuert werden können.
- Schiffe Waren zwischen Inseln transportieren können.
- Automatisierte Handelsrouten zuverlässig funktionieren.
- Spieler mit anderen Spielern und neutralen Händlern handeln können.
- Militärische Einheiten und Kriegsschiffe gebaut werden können.
- Militärische Konflikte durchgeführt werden können.
- Wirtschaftliche und militärische Siegbedingungen funktionieren.
- Ein vollständiges Endlosspiel verfügbar ist.
- Ein vollständiger Skirmish-Modus verfügbar ist.
- Die KI eine vollständige Partie selbstständig spielen kann.
- Alle vier KI-Schwierigkeitsgrade verfügbar sind.
- Singleplayer-Partien gespeichert und geladen werden können.
- Multiplayer-Partien gespeichert und fortgesetzt werden können.
- Online-Multiplayer über Steam funktioniert.
- Windows-, macOS- und Linux-Spieler gemeinsam spielen können.
- Das Spiel auf allen drei Betriebssystemen nativ gestartet werden kann.
- Sämtliche zentralen Gameplay-Systeme über die Benutzeroberfläche bedienbar sind.
- Die definierten Performance- und Stabilitätsanforderungen erfüllt sind.

---

# 33. Open Design Decisions

| Topic | Status |
|---|---|
| Final Commercial Game Name | Open |
| Final Art Style | Open |
| Exact Godot Version | Open |
| Programming Language | Proposed C# |
| Networking Model | Open |
| Maximum Player Count | Provisional |
| Maximum Island Count | Provisional |
| Maximum Building Count | Provisional |
| Simulation Tickrate | Provisional |
| Target Hardware | Open |
| Final Population Needs | Open |
| Population Consumption Rates | Open |
| Building Unlock Requirements | Open |
| Building Construction Costs | Open |
| Production Recipes | Provisional |
| Production Durations | Open |
| Storage Capacities | Open |
| Ship Cargo Capacities | Open |
| Ship Construction Costs | Open |
| Trade Prices | Open |
| Tax Rates | Open |
| Bankruptcy Rules | Open |
| Combat Formulas | Decided (DD-065, DD-071) |
| Exact Territory Capture Rules | Decided (DD-073) |
| Diplomacy Rules | Open |
| Procedural World Generation | Open |
| Pirates | Decided (DD-069, DD-070) |
| Natives | Decided (DD-083) |
| Natural Disasters | Open |
| Monumental Buildings | Open |
| Multiplayer Game Speed Permissions | Open |
| Multiplayer Reconnect | Decided (DD-078) |
| Intel macOS Support | Dependency validation pending |
| Business Model | Open |

---

# 34. Further Design Documents

Dieses Dokument stellt das übergeordnete Game Design Document des Projekts dar.

Detaillierte Gameplay-Systeme und technische Anforderungen werden in separaten Dokumenten spezifiziert.

## Gameplay Specifications

- EconomySystem.md
- ResourceDefinitions.md
- ProductionChains.md
- BuildingDefinitions.md
- ConstructionSystem.md
- RoadSystem.md
- LogisticsSystem.md
- StorageSystem.md
- PopulationSystem.md
- PopulationNeeds.md
- PopulationProgression.md
- FinancialSystem.md
- TaxSystem.md
- IslandSystem.md
- FertilitySystem.md
- TerritorySystem.md
- ShipSystem.md
- ShipDefinitions.md
- TradeSystem.md
- TradeRouteSystem.md
- DiplomacySystem.md
- MilitarySystem.md
- UnitControlSystem.md
- CombatSystem.md
- EventSystem.md
- ArtificialIntelligence.md

## Game Mode Specifications

- ContinuousGame.md
- Skirmish.md
- CooperativeMultiplayer.md
- MatchConfiguration.md
- VictoryConditions.md

## Technical Specifications

- Architecture.md
- Simulation.md
- EntityManagement.md
- CommandSystem.md
- Networking.md
- SteamIntegration.md
- SaveGameSystem.md
- PlatformSupport.md
- RoadNavigation.md
- LandNavigation.md
- MaritimeNavigation.md
- Performance.md
- Testing.md

## Design Specifications

- ArtDirection.md
- BuildingDesign.md
- PopulationTierDesign.md
- CharacterDesign.md
- ShipDesign.md
- WorldDesign.md
- IslandDesign.md
- UserInterface.md
- AudioDesign.md

---

# 35. Document History

| Version | Description |
|---|---|
| 0.1 | Initial game design, economy, population progression, island settlement, maritime trade and cross-platform Steam multiplayer |
| 0.2 | Kachel-Grid-Platzierung für Gebäude und Straßen festgelegt (DD-001) |
| 0.3 | Direktverbindungen ohne Steam für lokale Multiplayer-Tests im Prototyp (DD-002) |
| 0.4 | Hybride Synchronisation und lokale Vorhersage für gehostete Partien (DD-003, DD-004) |
| 0.5 | Bauflächen, Kosten, Nutzflächen und Produktionsketten der Demo (DD-005) |
| 0.6 | Gebirge, Abbau und Inselerkundung (DD-006) |
| 0.7 | Eisenmine im Berg und Abholung am Stollen (DD-007) |
| 0.8 | Steinbruch mit zwei Arbeitsplätzen für Steinmetze (DD-008) |
| 0.9 | Verarbeiter holen Rohstoffe mit eigenem Träger, Erzeuger ohne Straßenpflicht (DD-009) |
| 0.10 | Fußgänger laufen auch diagonal (DD-010) |
| 0.11 | Bäume und Felder werden angelegt, geerntet und wachsen nach (DD-011); natürliche Bäume im eigenen Gebiet lassen sich roden (DD-012); Arbeiter aller Spieler sichtbar (DD-013); gerodeter Wald wird zu Gras (DD-014) |
| 0.12 | Strandkacheln nur für Küstengebäude und Kai (DD-015) |
| 0.13 | Flüsse auf Inseln mit Holzbrücke, faire und zufällige Karten (DD-016); Flüsse entspringen am Berg, im See oder queren die Insel (DD-017) |
| 0.14 | Spannende Inselformen, Größenklassen in der Lobby, Seen mit Mindestgröße (DD-018) |
| 0.15 | Inselgrößen wie Anno 1602, 1–10 Spieler, Weltgröße über Inselanzahl (DD-019) |
| 0.16 | Kontor steht immer mit dem Kai zum Wasser und dreht sich beim Gründen automatisch (DD-021); Kai darf ins Wasser ragen (DD-022) |
| 0.17 | Entscheidungen zu den Anno-1602-Abweichungen: Startkapital, Getreide-Fruchtbarkeit, Kontor-Abriss, Bewohner pro Haus, Lager, Bauzeit, Laderäume, Abrechnung, Arbeiterzahlen, Marktplatz als Warenquelle, Kontorstufen (DD-024 bis DD-034); Territorium wie Anno 1602: Kreis mit Kontor 16 und Marktplatz 15 (DD-035, DD-036) |
| 0.18 | Kontor 3×3: Gebäude 2×3 auf Land, Steg-Reihe auf Strand oder Meer (DD-037); Fischerhütte braucht normales Land daneben (DD-038) |
| 0.19 | Klimamodus Nord/Süd, zufällig oder fair (DD-039); Aufstieg zu Bürgern (DD-040); keine 50-%-Fruchtbarkeit (DD-041); Bürgerhaus 25 Bewohner (DD-042); Wirtshaus wie Anno 1602 (DD-043) |
| 0.20 | Fehlende Produktionsketten wie Anno 1602: Jagdhütte, Baumwolle als Wolle, Weingut, Kakao, Schneiderei, Gold und Schmuck, Waffen (DD-044) |
| 0.21 | Bewohner pro Haus wie Anno 1602 (DD-045); Kaufleute, Aristokraten, Kirche, Badehaus, Hochschule, Theater und alle Freischaltungen wie Anno 1602 (DD-046); Hausabstieg mit Toleranz (DD-047) |
| 0.22 | Verbrauch und Produktion wie Anno 1602 (DD-048) |
| 0.23 | Feuer und Feuerwehr, Pest und Arzt wie Anno 1602, Lobby-Schalter „Katastrophen“ (DD-049) |
| 0.24 | Pest mit Immunität, schwächerer Ansteckung und erst ab freigeschaltetem Arzt (DD-050) |
| 0.25 | Feuer erst ab freigeschalteter Feuerwehr und ausreichender örtlicher Siedlungsgröße (DD-051) |
| 0.26 | Mittlere KI nutzt die vollständige Wirtschaft, erreicht die höchste Bewohnerstufe und darf beliebig viele wirtschaftlich nötige Produktionsinseln besiedeln (DD-052) |
| 0.27 | Live-Punkteliste aller Spieler über der Minimap (DD-053) |
| 0.28 | Mittlere KI lagert Produktion auf Kolonien aus und baut eine zweite Stadt (DD-054) |
| 0.29 | Piraten mit mehreren Crews, echter Wirtschaft, sichtbarem Revier, Überfällen, Schutzgeld, Lobby-Optionen und Spieler-Wachturm (DD-069) |
| 0.30 | Natürliche Piratenreviere aus Inselgewässern, die pro Ausbaustufe wachsen und sich überschneiden dürfen; robuste Nestplatzwahl; Heimatinsel-Überfälle bei Bedarf; 3 Crews auf großen Karten (DD-070) |
| 0.31 | Landmilitär mit vier Einheiten und Konterkreis, Burgen, Mauern, Toren, Heilen und Entlassen (DD-071); Truppentransporter mit automatischem Verladen (DD-072); Eroberung durch Kontor-Einnahme (DD-073); freie Landnavigation auch für den Marktwagen (DD-074); KI verteidigt nur (DD-075); Wachturm im Inland und gegen Einheiten mit Unterhaltsstaffel (DD-076) |
| 0.32 | Triumphbogen pro besiegtem Gegner, Rechtsklick-Angriff von Musketieren und Kanonieren auf Schiffe, Minimap-Befehle für Einheiten (DD-077) |
| 0.33 | In-Game-Chat mit Alle/Team/Privat, Steam-Lobby-Chat, Wiederverbinden mit reserviertem Platz und Lobby-Option „Bei Verbindungsabbruch“ (DD-078) |
| 0.34 | Gemeinsame Lobby vor dem Spielstart mit Platzwahl, Zuschauern und max. Verbindungen; Spielstände öffnen dieselbe Lobby (DD-079) |
| 0.35 | Zufällige Brände nur bei Wohnhäusern; Produktions- und öffentliche Gebäude brennen nur durch Übergreifen wie in Anno 1602 (DD-081) |
| 0.36 | Eingeborene mit eigener Dorfwirtschaft, Tauschhandel mit festem Kurs und Guthaben, Freundschaft, Krieg pro Stamm, Fluch, friedlicher Umsiedlung, automatischen Marktwagen-Routen und Lobby-Option (DD-083) |
| 0.37 | Bildschirmformate 16:9 und 21:9, Menü-Gestaltung mit einer Primäraktion pro Ansicht und Tooltips für Mechaniken (DD-084, §26.13); neue Menü-Funktionen (DD-085) |
| 0.38 | Baumenü kann offen bleiben und verdeckt wenig (DD-086, §26.3) |
| 0.39 | Gesamte Oberfläche nach dem Penpot-Entwurf, inklusive seiner Vorschläge (DD-087, §26.13) |
| 0.40 | Verbindlicher Grafikstil „handgemalte Miniaturwelt“ (DD-088, §25.1, §25.3) |
| 0.41 | Steilküste statt Sandstrand, Meer sichtbar tiefer als die Insel (DD-089, §25.1) |
| 0.42 | Hohe Gebirge mit geraden Arbeitsflanken, größere Massive, Minen und Steinbruch im Fels (DD-090, §3.4, §25.1) |
| 0.43 | Schafe und Kühe grasen sichtbar um ihre Farmen (DD-091, §25.4) |
| 0.44 | Karren und Träger so schnell wie in Anno 1602 (DD-092, §9.3) |
| 0.45 | Straßen bauen Brücken über Flüsse automatisch, Steinbrücke für Pflaster und Plätze (DD-093, §9.2) |
| 0.46 | Leistungsziele für 10 Spieler, Grafikstufen und sichere Standardwerte (DD-094, §28.12) |
| 0.47 | Steinkai und Küstengebäude auf Inselhöhe (DD-095, §9.2, §25.1) |
| 0.48 | Brücken ebenerdig auf Inselhöhe (DD-096, §9.2) |
| 0.49 | Berge als wuchtige, weiche Miniaturberge mit klarem Felsrand (DD-097, §25.1) |
| 0.50 | Minen und Steinbrüche formen den Berg, weniger Felsbrocken an der Küste (DD-097, DD-089, §25.1) |
| 0.51 | Platzierungs-Infos an festem Platz statt am Mauszeiger (DD-098, §26.3) |
| 0.52 | Ein berührtes Feld reicht für die Versorgung, versorgte Häuser grün markiert (DD-099, §6.4, §26.3) |
| 0.53 | Marktkurs pro Ware aus echten Handelsgeschäften (DD-100, §15.5) |
| 0.54 | Getreidefarm erntet nur direkt neben dem Gebäude (DD-101, §8.18) |
| 0.55 | Fenster lassen sich verschieben (DD-102, §26.11) |
| 0.56 | Feuer-Meldungen bleiben dringend, bis Brand und Ruine erledigt sind (DD-103, §26.10) |
| 0.57 | Freier Händler füllt nur bis zur Hälfte auf und baut Überschuss ab (DD-104, §15.6) |
| 0.58 | Jagdhütte jagt auch in selbst gepflanztem Wald (DD-105, §8.3) |
| 0.59 | Marktplatz darf über die Gebietsgrenze ragen, 3 eigene Felder reichen (DD-106, §4.3) |
| 0.60 | Steinmetz läuft bis zu 10 statt 7 Felder zum Steinbruch (DD-107, §9.5) |
| 0.61 | Handelsangebote zeigen, wie viel darüber gehandelt wurde (DD-108, §15.4) |
| 0.62 | Schiff fährt selbst zum Gründungsplatz, fehlendes Material wird sofort gemeldet (DD-109, §4.2) |
| 0.63 | Zahlenfelder tippbar und per Mausrad änderbar (DD-110, §26.2) |
| 0.64 | Angedockte Schiffe montieren Kanonen direkt aus dem Insellager (DD-111, §17.4) |
| 0.65 | Handelsmenü nennt seine Insel und wechselt zwischen eigenen Inseln (DD-112, §15.4) |
| 0.66 | Mausrad ändert Zahlenfelder nur noch mit Fokus (DD-113, §26.2) |
| 0.67 | „Assign route“ öffnet ohne Routen direkt den Editor, neue Route übernimmt die Schiffe (DD-114, §26.8) |
| 0.68 | Inselkarte beim Überfahren von Minimap und großer Karte, Fruchtbarkeits-Icons nur auf der großen Karte (DD-115, §24.2, §26.2) |
| 0.69 | Inselkarte nur noch auf der großen Karte (DD-116, §24.2) |
| 0.70 | Tag/Nacht-Zyklus und Wetter als reine Optik (DD-117, §25.1, §25.5) |
| 0.71 | Einsteiger-Guide in der normalen Partie (DD-118) |
| 0.72 | Startbild und Ladebildschirm als alte Seekarte (DD-119, §26.1) |
| 0.73 | Wohnhäuser mit klarem Aufstieg und fünf Hausformen pro Stufe (DD-120, §11.1, §25.3) |
| 0.74 | Felder werden mit ihrem Produktionsgebäude freigeschaltet (DD-121, §5.8, §8.18) |
| 0.75 | Insel-Infos nennen die Städte mit Besitzer (DD-123, §24.2) |
| 0.76 | Figuren hüpfen vor dem Gebäude heraus und hinein, statt durch Wände zu laufen (DD-122, §25.4) |
| 0.77 | Freie Händler fahren mit etwas Zufall statt reihum im Konvoi (DD-125, §15.6) |
| 0.78 | Pflanzen ändern sich erst am Ende der Arbeit, jeder Arbeiter mit eigener Bewegung, Schäfer, Fischer und Jäger sichtbar (DD-124, §8.1, §25.4) |
| 0.79 | Sieben eigenständige Schiffsmodelle, Ladung, Kanonen und Truppen an Deck für alle sichtbar (DD-126, §13.2, §13.7, §25.5) |
| 0.80 | Baumenü zeigt den Fortschritt der Freischaltung auf der Karte und als Balken im Tooltip (DD-127, §26.3) |
| 0.81 | Ruhende Schiffe liegen mit Wasserrand, Schaumsaum und Wellenringen im Meer (DD-128, §25.5) |
| 0.82 | Löschkarren fährt von Haus zu Haus und löscht 5 Sekunden (DD-129, §19.1) |
| 0.83 | Guide mit Bauvorschlägen bis zum ersten Bürgerhaus (DD-130, §26.14) |
| 0.84 | UI im Spiel mit F10 ausblenden (DD-131, §26.2, §26.11) |
| 0.85 | Bauvorschläge des Guides bleiben stehen, zuerst die Strasse (DD-132, §26.14) |
| 0.86 | KI-Schwierigkeitsstufen und Angriffe (DD-133, §21), weitere Siegbedingungen (DD-134, §20), Ton und Musik (DD-135, §27) |
| 0.87 | Keine Vogel-Pfeife in der Umgebung (DD-136, §27.1) |
| 0.88 | Vogel-Schleife wieder in der Umgebung (DD-137, §27.1) |
| 0.89 | Hafenumgebung ohne Pfeifmelodie (DD-138, §27.5) |
| 0.90 | Audio-Debugfenster F9 mit stabilen Soundnamen (DD-139, §28.14) |
| 0.91 | Ruhigere Vogelschleife und Möwen an der Küste (DD-140, §27.1, §27.5) |
| 0.93 | Leiserer Auswahlton (DD-142, §27.5) |
| 0.94 | Kirche ersetzt Kapelle, Hochschule ersetzt Schule (DD-143, §11.8) |
| 0.95 | Papierrolle beim Öffnen der großen Karte (DD-144, §27.5) |
| 0.96 | Automatische Schiffsnamen nach Rolle (DD-146, §26.7) |
| 0.97 | Black Pearl als möglicher Piratenname (DD-147, §26.7) |
| 0.98 | Fensterlichter folgen der Nacht (DD-148, §25.1) |
| 0.99 | Straßen, Plätze und Marktplatzboden sind Teil des Bodens, Plätze so schnell wie Pflaster (DD-149, DD-150, §9.2) |
| 1.00 | Fischerboote, jede Fischerhütte mit eigenem Ablauf (DD-151, §25.4) |
| 1.01 | Infanterie und Kavallerie mit Schwert, geerdete Bewegung der Landeinheiten (DD-152, §17.2) |
| 1.02 | Fischerboote bleiben bei Nacht und Sturm am Steg (DD-153, §25.4) |
| 1.03 | Kampfverhalten und Haltungen für Landeinheiten und Schiffe (DD-154, DD-155, §17.4, §17.5) |
| 1.04 | Kanonenkugeln machen Schaden beim Einschlag, können verfehlen und haben Flächenschaden (DD-156, §17.4 bis §17.6) |
| 1.05 | Eigene Einschlagseffekte und sichtbarer Schiffsschaden bis zum Brand (DD-157, §17.4) |
| 1.06 | Mauern und Türme bis ans Ufer, höhere Mauern, Türme als Teil der Mauer (DD-158, §10.1, §17.6) |
| 1.07 | Mauerruinen als Bresche, KI schiesst sich den Landeplatz frei, Holzunterbau unter Palisaden (DD-159, §17.6) |
| 1.08 | Kai schliesst lückenlos an alle Gebäude am Ufer an (DD-160, §9.2) |
| 1.09 | Tore stehen über Wegen, Bewohner gehen hindurch, Stadttor 3×2 (DD-161, §9.2, §17.6) |
| 1.10 | Schwarze Schafe und schwarz-weisse Kühe, bei allen Spielern gleich (DD-162, §25.4) |
| 1.11 | Rehe und Wildschweine in den Wäldern (DD-163, §25.4) |
| 1.12 | Zufällige Karte ist beim Erstellen eines Matches vorausgewählt (DD-164, §3.6) |
| 1.13 | Bewohner und Hunde beleben die Wohngebiete (DD-165, §25.4) |
| 1.14 | Flüsse kommen immer aus See oder Bergquelle, sichtbare Fließrichtung, unregelmäßige Seen (DD-166, §3.4) |
| 1.25 | Katzen auf den Feldern (DD-178, §25.4) |
| 1.24 | Kleine Details sitzen fest am Boden, natürlicher Kies am Ufer (DD-177, §25.1) |
| 1.23 | Feuer aus runden, aufsteigenden Flammen (DD-176, §19.1) |
| 1.22 | Felsen im Meer stehen im Wasser und haben verschiedene Formen (DD-174, §25.5) |
| 1.21 | Wasser am Rad der Wassermühle, das sich nur beim Mahlen dreht (DD-175, §25.4) |
| 1.20 | Fischerboote weichen grossen Schiffen aus (DD-173, §25.4) |
| 1.19 | Bigfoot im Wald und Ungeheuer im Meer, sehr selten (DD-171, §25.4, §25.5) |
| 1.18 | Fotomodus mit gemalten Himmeln und Kamerafahrten (DD-170, §24.4) |
| 1.17 | Wasserfälle mit Gischt und Tropfen (DD-169, §25.1) |
| 1.16 | Kräftigere Farben und stärkere Regionen (DD-168, §25.1) |
| 1.15 | Neue Grundstimmung und regionale Farben von Inseln und Meer (DD-167, §25.1) |
| 0.92 | Weiches Warnsignal und Holzklopfen beim Bauen (DD-141, §27.5) |
