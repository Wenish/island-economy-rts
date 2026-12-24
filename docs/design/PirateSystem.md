# Piratensystem (DD-069, Reviere und Nestplatz: DD-070)

## Ziel und Grundprinzipien

Die Piraten sollen sich wie die Piraten aus Anno 1602 anfühlen. Gleichzeitig sollen sie die bekannten Schwächen des Originals nicht haben: Sie tauchen nicht „aus dem Nichts“ auf, das Schutzgeld ist nicht unzuverlässig und sie jagen nicht über die ganze Karte. Fünf Regeln gelten für alles, was folgt:

- **Nichts aus dem Nichts.**
  - Die Piraten haben eine eigene Kasse und ein eigenes Lager (im Nest und in ihren Schiffen).
  - Jeder Turm, jedes Schiff und jede Reparatur wird aus diesem Bestand bezahlt, mit denselben Regeln wie für Spieler.
  - Nur eine neue Welle bringt eine feste, in den Inhaltsdaten dokumentierte Startladung mit.
- **Kein Allwissen.**
  - Piraten „sehen“ nur, was im Sichtradius ihrer Schiffe und Türme liegt.
  - Sie kennen nur Inseln, an denen sie selbst vorbeigefahren sind (eigene `ExploredIslands`).
- **Festes Revier.**
  - Piratenschiffe handeln nur innerhalb ihres Reviers: der Gewässer um ihre Nestinsel und die Nachbarinseln (DD-070, [PirateRevier.md](PirateRevier.md)).
  - Am Rand brechen sie die Verfolgung ab (Leine).
  - Das Revier ist für einen Spieler sichtbar, sobald er es entdeckt hat. Gefährliche Gebiete lassen sich also gezielt meiden.
- **Gleiche Regeln.**
  - Piratenschiffe nutzen `ShipDefinition`, `NavalCombatSystem`, die Bewegung und die Reparatur wie alle anderen Schiffe.
  - Kanonen müssen im Lager liegen, bevor sie montiert werden können.
- **Berechenbar.**
  - Schutzgeld wirkt garantiert, mit sichtbarem Timer.
  - Vor jedem Überfall gibt es eine Warnung.
  - Zufall kommt nur aus einem eigenen, gesäten RNG-Strom (`PirateRng`).

## Was Anno 1602 hatte und was wir übernehmen oder verbessern

- **Übernommen:**
  - Totenkopfschiffe mit 6–10 Kanonen.
  - Weiße Flagge: Die Piraten nehmen die Ladung und lassen das Schiff leben.
  - Nest mit Kontor und Wachtürmen.
  - Zerstörung bringt Beute.
  - Am Nest anlegen ohne montierte Kanonen.
  - Schutzgeld, „Auftrag“ gegen einen Gegner, Hehlerware zu billigen Preisen.
  - Ein Siedlungsschiff gründet ein zerstörtes Nest neu.
  - Erste Welle ab etwa 250 Einwohnern.
- **Verbessert:**
  - Die Beute für die Zerstörung des Nests sind die echten Piratenbestände statt pauschaler 1000 Taler aus dem Nichts.
  - Die Rückkehr ist in der Lobby einstellbar (immer wieder oder nach N Siegen endgültig vorbei), mit langer Pause zwischen den Wellen.
  - Schutzgeld wirkt immer.
  - Das Revier ist sichtbar.
  - Bevorzugte Ziele sind Nebeninseln; Heimatinseln nur bei einem Auftrag oder bei Rohstoffbedarf mit langem Cooldown (DD-070).
  - Handelsrouten ergeben sich automatisch, statt sinnlos zu kämpfen.
  - Auch die KI reagiert sinnvoll.

## Kreislauf der Piratenwirtschaft

```mermaid
flowchart LR
    Welle["Welle: feste Startladung"] --> Nest["Nest: Kontor plus Lager"]
    Insel["Fischgruende, Wald"] -->|"Arbeiter aus Piratenhuetten"| Betriebe["Fischerkate, Holzfaeller, Schwarzbrennerei, Piratenschmiede"]
    Betriebe -->|"Nahrung, Holz, Rum, Kanonen"| Nest
    Nest -->|"Holz, Werkzeug, Kanonen, Taler"| Tuerme[Palisadentuerme]
    Nest -->|"Holz, Stoffe, Kanonen, Taler"| Schiffe[Piratenschiffe]
    Schiffe -->|"weisse Flagge"| Beute[Beute]
    Schiffe -->|"Ueberfall am Kontor"| Beute
    Beute --> Nest
    Spieler -->|"Schutzgeld, Auftrag, Hehlerkauf"| Nest
    Nest -->|"Ueberschuss"| Haendler["Freier Haendler"]
    Haendler -->|"Taler, fehlendes Material"| Nest
    Spieler -->|"Nest zerstoert"| Pluenderung["Spieler erhaelt Piratenkasse"]
    Nest -->|"kein Nest, aber Siedlungsschiff mit Material"| Nest
```

Verteidigen sich die Spieler gut, gehen den Piraten die Mittel aus. Zahlen sie Schutzgeld, werden die Piraten stärker. Das ist eine bewusste Abwägung für den Spieler.

## Spielregeln (Startwerte, alle in `pirates.json`, als DD-069 festhalten)

### Aktivierung

- Neue Lobby-Option `PirateMode`: Aus / Normal / Plage.
  - Standard: Normal.
  - Aus im Friedensmodus und in den Entwicklerszenarien (außer dem neuen Szenario „pirates“).
- Die erste Welle kommt, wenn ein Spieler mindestens 250 Einwohner hat **und** mindestens 30 Spielminuten vergangen sind.

### Welle

- Sie kommt vom Kartenrand, der dem gewählten Nestplatz am nächsten liegt.
- Normal: 2 Piratenschiffe und 1 Siedlungsschiff.
- Startladung: 40 Holz, 15 Werkzeug, 10 Nahrung, 8 Kanonen und 1500 Taler Kasse. Ziegel sind nicht nötig, weil die Piratengebäude aus Holz sind.
- Eine neue Welle derselben Crew kommt frühestens 45 Minuten nachdem die vorige **vollständig** vernichtet wurde (Nest, Türme und Schiffe).
- **Lobby-Option „Piraten kehren zurück“** (`MatchConfig.PirateReturns`):
  - **Immer wieder:** Nach jeder vollständigen Vernichtung kommt nach der Pause eine neue Welle.
  - **Begrenzt (Standard):** Eine Crew kommt nicht mehr zurück, sobald sie so oft vollständig vernichtet wurde, wie eingestellt ist (Zahl 1–10, Standard 3).
  - Das gilt pro Crew. Im Spielstand steht pro Crew ein Zähler, wie oft sie vernichtet wurde.
  - Ist eine Crew endgültig besiegt, gibt es eine Meldung („Die Roten Haie sind endgültig besiegt“). Ihr Revier verschwindet von der Karte.
- **Neues Revier bei Rückkehr:** Eine zurückkehrende Crew wählt Nestplatz und Revier neu, nach dem aktuellen Stand der Karte, mit denselben Regeln wie unter „Nestplatz“:
  - welche Inseln jetzt besiedelt sind,
  - wo die Heimatinseln liegen,
  - wo die Spielersiedlungen ihren Schwerpunkt haben,
  - wo die Nester anderer Crews stehen.
- Die alte Nestinsel ist dabei nicht gesperrt. Ist sie noch frei und weiterhin am besten geeignet, kann die Crew dorthin zurückkehren.
- **Wissen der Spieler:** Das bisherige Wissen über diese Crew wird für alle Spieler zurückgesetzt. Ihr altes Revier verschwindet von der Karte, und die Spieler müssen das neue Revier erst wieder entdecken (Gerücht, dann bekanntes Revier).
- **Meldung:** „Die Roten Haie sind zurück, ihr Versteck ist unbekannt.“

### Nestplatz (fair und deterministisch)

- Nur unbesiedelte Inseln; nie die Nestinsel (oder die angesteuerte Insel) einer anderen Crew.
- **Abstufung (DD-070), ohne still zu blockieren:** zuerst ≥ 60 Felder von jeder Heimatinsel und außerhalb fremder Reviere, dann ≥ 60 mit Überschneidung, dann 45 und 30 Felder (`nestSite.relaxedHomeDistances`), zuletzt jede freie, bebaubare Insel im erreichbaren Meer. In den gelockerten Stufen gewinnen Inseln außerhalb fremder Reviere, dann die am weitesten von Heimatinseln entfernten.
- Findet die Crew gar keinen Platz, wartet sie, versucht es später erneut und meldet `PirateNoNestSite` mit Grund (`NoFreeIsland`, `NoValidSite`, `NoReachableWater`; Statuszeile im Debug-Menü F8).
- **Spürbar, aber vermeidbar (DD-069, WP-12; Revier seit DD-070):** Unter den erlaubten Plätzen gewinnt der mit der höchsten Beute-Wertung für sein Stufe-I-Revier: je Nebensiedlung eines Spielers auf einer Revierinsel 3 Punkte, je betroffenem Spieler 2 Punkte extra (verteilt die Überfälle), je belebter Seeweg durch das Revier (alle 4 Felder abgetastet) 1 Punkt. Seewege sind die Strecken vom Heimatkontor eines Spielers zu seinen anderen Kontoren und zu jedem Händlerhafen. Heimatkontore zählen nie.
- **Spawnpunkt:** bevorzugt der nächste Kartenrand im selben Gewässer; gibt es keinen, die dem Nest nächste offene See (Wasser ohne Seezone) in dieser Wasserfläche.
- Bei gleicher Wertung: nahe am Schwerpunkt der Spielersiedlungen, damit das Nest bei fairen Karten etwa gleich weit von allen Spielern entfernt liegt. Kein Zufall.
- Wer seine Kolonien außerhalb bekannter Reviere gründet und Händlerfahrten um sie herum legt, bleibt weitgehend verschont.

### Nest

- **Gründung:** Ein Piratenkontor (mit Lebenspunkten) wird aus der Ladung des Siedlungsschiffs gegründet, mit denselben Kosten wie ein Spielerkontor.
- **Ausbau über Zeit (Stufen I–III):** Bleibt ein Nest ungestört **und** hat es genug echte Ressourcen (Beute, Handel, Kasse) gesammelt, baut es sich sichtbar aus:
  - **Stufe I – Piratenlager (Start):** Holzkontor (400 HP), bis zu 2 Hütten, 1 Palisadenturm, Basisbetriebe (Fischerkate, Holzfällerlager), max. 2 Schiffe.
  - **Stufe II – Piratenversteck** (ab 20 min Bestand + 700 Taler, 20 Holz, 6 Werkzeug): Verstärktes Kontor (650 HP, mehr Lager), bis zu 4 Hütten, bis zu 3 Palisadentürme, Schwarzbrennerei & Piratenschmiede, max. 3 Schiffe (Plage: 4). Die Startkasse reicht dafür knapp, ein ungestörtes Nest erreicht Stufe II also nach etwa 20–30 min.
  - **Stufe III – Piratenfestung** (ab 45 min Bestand + 1500 Taler, 30 Holz, 12 Werkzeug, 15 Ziegel aus Beute/Händler): Festungskontor (1000 HP, eigene Hafenkanone), bis zu 6 Hütten, bis zu 4 verstärkte Türme, max. 5 Schiffe (Plage: 6). Das schafft nur eine Crew, die erfolgreich raubt (Ziel: etwa 45–60 min nach der Gründung).
  - **Sofort erkennbar:** Jede Stufe hat ein größeres, wehrhafteres Kontor, mehr Gebäude drumherum und eine eigene Bezeichnung im Tooltip und auf der Karte.
  - **Kein Cheating:** Der Ausbau passiert nie gratis nach Timer – fehlt Material oder Gold, stagniert das Nest.
- **Werft:** Das Kontor dient auch als Werft.
  - Ein Piratenschiff kostet 1000 Taler, 25 Holz, 15 Stoffe und 6 Kanonen.
  - Das Flottenlimit richtet sich nach der aktuellen Nest-Stufe (siehe oben).

### Piratensiedlung und exklusive Gebäude

Piraten bekommen eigene, einfachere Gebäude, damit schon ein kleines Nest mit 6 bis 15 Einwohnern (wie in Anno 1602) funktioniert. Auch diese Gebäude erzeugen nichts aus dem Nichts:
- Jedes braucht Arbeiter aus den Piratenhütten.
- Rohstoffe kommen von der Insel (Fischgründe, Wald) oder aus dem Lager (Beute, Händlerkauf).
- Die Bauregeln, Kosten und Einzugsbereiche sind dieselben wie bei Spielergebäuden, nur mit eigenen Werten.

**Bewohner:** neue Stufe `pirates` in `tiers.json`, die nur für Piraten baubar ist.
- **Piratenhütte** (2×2, 4 Bewohner, 60 Taler, 4 Holz).
- **Bedürfnisse:** nur Nahrung und Alkohol (Rum). Es gibt keinen Marktplatz, keine Kapelle und keinen Aufstieg.
- **Ohne Alkohol:** Die Zufriedenheit sinkt, und alle Piratenbetriebe produzieren 50 % langsamer.
- **Ohne Nahrung:** Bewohner ziehen ab (wie DD-059). Ohne Arbeiter stehen die Betriebe still.
- **Steuern:** Piraten zahlen keine. Es entsteht also kein Geld aus der Bevölkerung.

**Exklusive Gebäude** (vereinfachte Anno-Ketten, Werte als Vorschlag in `buildings.json`):
- **Fischerkate:**
  - Wie die Fischerhütte, braucht dieselben Fischgründe.
  - 1 Arbeiter, liefert Nahrung.
- **Holzfällerlager:**
  - Fällt natürlichen Wald im Umkreis wie der Förster (Bäume wachsen nach denselben Regeln nach).
  - 2 Arbeiter, liefert Holz.
- **Schwarzbrennerei:**
  - Braucht keine Zuckerrohrplantage: 2 Nahrung → 1 Alkohol.
  - 2 Arbeiter.
- **Piratenschmiede** (Ersatz für Erzmine, Schmelze und Kanonengießerei):
  - Gießt Kanonen aus Altmetall: 3 Werkzeug + 1 Holz → 1 Kanone, langsam (etwa 1 pro 4 Minuten).
  - 3 Arbeiter.
  - Werkzeug kommt nur aus Beute oder vom Händler.
- **Palisadenturm** (Piraten-Wachturm):
  - Wie der Wachturm, aber aus Holz.
  - Kosten: 300 Taler, 15 Holz, 4 Werkzeug, 2 Kanonen. Keine Ziegel nötig.
  - Etwas weniger Lebenspunkte (250).

**Bauliste des Nests:** Das `PirateNestSystem` baut deterministisch in dieser Reihenfolge, immer nur, wenn Lager und Kasse reichen:
1. Kontor
2. 2 Hütten
3. Fischerkate
4. Holzfällerlager
5. Palisadenturm
6. Schwarzbrennerei
7. Piratenschmiede
8. weitere Hütten (bis 4), Türme (bis 3) und Schiffe

**Wenn das Nest fällt:**
- Kontor oder Türme fallen: Alle Piratengebäude werden zu Ruinen.
- Das Nest-Kontor beansprucht Territorium wie ein Spielerkontor (Radius 16). Spieler können also nicht mitten ins Nest bauen.

**Anno-Bezug:** Die Hütten und Kleinbetriebe entsprechen den kleinen Piratensiedlungen aus Anno 1602. Die Abkürzungen (Schwarzbrennerei, Altmetall-Schmiede, Palisadenturm) passen zum Thema und brauchen trotzdem echte Rohstoffe und Arbeiter.

### Revier

Seit DD-070 folgt das Revier den Inselgewässern (Details und Messwerte: [PirateRevier.md](PirateRevier.md)):
- **Seezonen:** Jedes schiffbare Wasserfeld gehört zur nächsten Insel, höchstens 30 Felder weit (`revier.zoneMaxDistance`); weiter draußen liegt offene See ohne Revier.
- **Revier:** Nestinsel plus Nachbarinseln (nächste Inselmitte zuerst) bis zum Wasserbudget (`waterBudget` 36.000 Felder × 1,0 / 1,4 / 1,85 je Ausbaustufe) und zur Reichweite (`stageMaxReach` 110 / 140 / 175 Felder).
- Wächst bei jedem Kontor-Ausbau (Meldung „… have extended their waters“ für Spieler, die die Crew kennen).
- Vor der Gründung: Stufe-I-Revier um die angesteuerte Insel.
- Leine: Ein Schiff, das weiter als `leashMargin` (8 Felder) vom nächsten Revierfeld entfernt ist, kehrt um.
- Alte Spielstände ohne Inselliste rechnen das Revier beim Laden neu; `revierRadius` (60) bleibt nur als Rückfall.

### Piratenschiff (`pirate_ship`)

- 3 × 50 t Laderaum, 200 Lebenspunkte, bis zu 10 Kanonen, etwa 10 % schneller als ein kleines Kriegsschiff.
- Wie alle Werte offen in `ships.json` einsehbar.

### Verhalten

- Patrouille im Revier.
- Greift sichtbare Spielerschiffe im Revier an.
- Rückzug zum Reparieren ins Nest bei unter 35 % Lebenspunkten. Die Reparatur kostet Holz und Stoffe aus dem Lager, wie DD-060.

### Hehlerfahrt zum Freien Händler

Piraten verkaufen Beute, die sie nicht brauchen, beim neutralen Händler und kaufen dort fehlendes Baumaterial. Dabei gilt dieselbe Handelslogik und dasselbe begrenzte Händlerlager wie bei Spielern (`traders.json`, `TraderRestockSystem`, Ruhebestand DD-104).

**Was sie behalten:** Die Crew hält eine Reserve für ihre geplanten Bauvorhaben, Schiffe und Reparaturen (z. B. Holz, Werkzeug, Stoffe, Kanonen, Nahrung, Alkohol). Alles darüber gilt als Überschuss.

**Wann eine Fahrt startet:** wenn der Überschuss mindestens 300 Taler wert ist, wenn einem Schiff nach einem Raubzug der Laderaum mit Überschuss vollläuft, oder als reine Einkaufsfahrt, wenn der Einkauf beim Händler das geplante Bauvorhaben bezahlbar macht (Kasse reicht für dessen Taler plus fehlende Waren, der Händler hat davon etwas vorrätig).

**Was geplant ist:** die offenen Einträge der Bauliste der Reihe nach, zusammengezählt bis einschließlich dem ersten, den Lager und Kasse nicht mehr bezahlen. Ein bezahlbarer Eintrag ohne Bauplatz (z. B. Holzfällerlager ohne Wald) verdeckt so nicht den nächsten echten Bedarf.

**Ablauf:**
- Ein freies Piratenschiff, das gerade nicht jagt oder plündert, lädt den Überschuss im Nest und fährt zum nächsten Händlerhafen.
- Es verkauft zum normalen Ankaufspreis des Händlers. Der Händler nimmt nur bis zu seinem Höchstbestand an.
- Die Taler gehen in die Crew-Kasse.
- Fehlt Material für das geplante Bauvorhaben, kauft das Schiff genau diese Menge mit diesen Talern, aber nur, was der Händler wirklich vorrätig hat. Reparaturwaren (Holz, Stoffe) kauft es nur, solange ein Crew-Schiff beschädigt ist, und nur mit Talern über dem Bedarf des Vorhabens. Die Sicherheitsreserve (Nahrung, Alkohol, Kanonen) schützt nur vor dem Verkauf und wird nie zugekauft.
- Danach fährt es mit dem Material zurück ins Nest.

**Regeln unterwegs:**
- Für diese Fahrt darf das Schiff sein Revier verlassen, auf direktem Weg hin und zurück.
- Unterwegs greift es niemanden an und plündert nichts. Es wehrt sich nur, wenn es selbst angegriffen wird.
- Es ist sichtbar als Crew-Schiff mit dem Status „auf Hehlerfahrt“.
- Spieler (und andere Crews) können es abfangen. Das ist eine lohnende Gelegenheit, denn es hat Beute oder Material an Bord.

**Folgen:**
- Spieler sehen die Waren der Piraten später im Händlerlager wieder.
- Die Kasse der Crew wächst nur durch echte Verkäufe.

### Überfall

Ablauf:
- Ziel ist ein Spielerkontor im Revier.
- **Warnung**, sobald ein Piratenschiff mit diesem Ziel 20 Felder vor der Insel ist.
- Das Schiff legt an. Nach 30 Sekunden ungestörtem Plündern nimmt es bis zu 25 % jeder Ware mit, so viel in den Laderaum passt, wertvolle Waren zuerst.
- Eine Crew beginnt höchstens alle 4 Minuten einen neuen Überfall.

Wann ein Überfall nicht stattfindet:
- Ein bewaffnetes eigenes oder verbündetes Schiff ist im Umkreis von 10 Feldern, oder ein intakter Wachturm deckt den Anleger. Dann bricht der Überfall ab.
- Heimatinseln (DD-070) nur, wenn ein Auftrag gegen diesen Spieler läuft, oder wenn keine ungeschützte Nebeninsel im Revier in Frage kommt **und** die Crew Rohstoffe braucht (Rummangel, unerfüllte Hüttenbedürfnisse oder fehlende Waren für das nächste Bauvorhaben). Danach gilt gegen diesen Spieler ein eigener Cooldown von 12 Minuten (`raid.homeRaidCooldownSeconds` 720), ab Beginn des Überfalls.

Wie das Ziel gewählt wird:
- Nur Kontore auf Revierinseln, die die Crew erkundet hat.
- Schwach verteidigte Nebeninseln werden bevorzugt.
- Bei Gleichstand wechseln die Spieler reihum, damit niemand dauerhaft das Ziel ist.

### Weiße Flagge

- Neuer Befehl `surrenderShip`: Das Schiff bleibt stehen, die Piraten nehmen die Ladung, das Schiff ist danach 3 Minuten unantastbar.
- Neue Einstellung pro Schiff „Bei Piraten ergeben“.
  - Standard an für unbewaffnete Schiffe, also auch für Handelsroutenschiffe.
- Ein versenktes Schiff bringt den Piraten **keine** Beute. Deshalb verfolgen sie lieber unbewaffnete Schiffe und bieten ihnen die Kapitulation an.

### Am Nest (nur ohne montierte Kanonen, Schiff in Anlegereichweite)

- **Schutzgeld:**
  - Preis: 300 + 1 Taler je Einwohner.
  - Wirkung: 15 Minuten keine Angriffe auf Schiffe und Inseln dieses Spielers.
  - Der Schutz ist garantiert. Greift der Spieler die Piraten an, verfällt er.
- **Auftrag:**
  - Preis: 800 Taler.
  - Wirkung: 20 Minuten lang bevorzugen die Piraten Schiffe und Kontore eines anderen Spielers im Revier, auch dessen Heimatinsel.
  - Nicht gegen das eigene Team und nicht im Friedensmodus.
  - Das Ziel erfährt, **dass** es angeheuert wurde, aber nicht von wem.
- **Hehlerware:**
  - Kauf aus dem echten Beutelager zu 70 % des Händlerpreises.
  - Nutzt die vorhandenen Handelsangebote (`TradeOfferRules`).
  - Der Erlös geht in die Piratenkasse.

### Zerstörung

- Spielerschiffe und -türme können Piratentürme und das Piratenkontor beschießen.
- Fallen Kontor und Türme, ist das Nest vernichtet.
- Der Spieler mit dem meisten Schaden bekommt die **gesamte Piratenkasse**.
- Waren aus dem Lager gehen bis zur freien Ladung an seine Schiffe in der Nähe. Der Rest geht verloren.

### Neugründung

- Möglich, solange ein Piratenschiff mit genug Material (Kontorkosten) existiert.
- Sonst ist die Welle erst vernichtet, wenn auch das letzte Schiff gesunken ist.

### Mehrere Piratencrews

- **Anzahl nach Kartengröße**, abgeleitet aus der Kartenseite (deterministisch):
  - unter 400 Felder: 1 Crew
  - 400 bis 519 Felder: 2 Crews
  - ab 520 Felder: 3 Crews (DD-070; die große Voreinstellung mit 528² hat damit 3 Crews)
  - Modus „Plage“: +1 Crew, höchstens 4.
  - Der Entwickler-Spawn (`dev.spawnPirateCrew`) darf zum Testen ungenutzte Crews über diese Grenze hinaus aktivieren.
- **Ankunft gestaffelt:**
  - Die erste Crew kommt nach der normalen Schwelle.
  - Jede weitere Crew kommt frühestens 20 Minuten nach der vorigen.
- **Jede Crew ist eine eigene Fraktion** mit eigener Kasse, eigenem Lager, eigenem Nest, eigenem Revier, eigenem Wellenzähler und eigenen Verträgen.
  - Schutzgeld und Aufträge gelten nur für die Crew, bei der man bezahlt hat.
  - Wer sich vor allen schützen will, muss also mehrere Nester finden.
- **Erkennbar:** Jede Crew hat in `pirates.json` einen Namen (z. B. „Rote Haie“, „Schwarze Möwen“, „Knochenbrecher“, „Sturmkrähen“), eine Flaggenfarbe und ein Wappen. Das sieht man an:
  - Segelfarbe und Flagge der Schiffe sowie den Gebäuden des Nests,
  - Farbe und Beschriftung der Revierzone,
  - Tooltip, Nestfenster und Meldungen („Die Roten Haie überfallen …“).
- **Nestabstand (DD-070):**
  - Zwei Crews bauen nie auf derselben Insel; Inseln außerhalb fremder Reviere werden bevorzugt.
  - Reviere dürfen sich frei überschneiden. Wasser in zwei oder mehr Revieren ist „umkämpftes Gewässer“ und wird mit beiden Farben schraffiert.
- **Kampf zwischen Crews:**
  - Treffen sich Schiffe verschiedener Crews in Sichtweite, kämpfen sie mit dem normalen Seekampf.
  - Pirat gegen Pirat ist immer feindlich, auch für die Zielwahl im `NavalCombatSystem`.
- **Niemand wird versenkt:** Pirat gegen Pirat fällt nie unter 20 % Lebenspunkte. Wer diese Grenze erreicht:
  - hisst die weiße Flagge,
  - der Sieger nimmt dessen Ladung, so viel in seinen freien Laderaum passt (die Warenmenge bleibt erhalten, nichts entsteht neu),
  - der Verlierer ist 3 Minuten unantastbar und fährt zum eigenen Nest, wo er auf eigene Kosten repariert.
- **Chance für den Spieler:**
  - Gegen Spieler gilt die 20-%-Grenze **nicht**.
  - Ein angeschlagener Verlierer auf dem Heimweg ist eine gute Gelegenheit, ihn zu versenken.
- **Sichtbarkeit:** Sieht ein Spieler den Kampf (12 Felder Sicht), erhält er eine Meldung. Das zählt auch als Sichtung beider Crews.
- **Auftrag:** Bleibt auf Spieler beschränkt (Crew gegen Crew anheuern ist bewusst später).

### Wachturm für Spieler

- 2×2. Ursprünglich nur küstennah; seit DD-076 auch im Inland, schießt auch auf feindliche Landeinheiten und hat ab dem 9. Turm eine Unterhaltsstaffel (siehe [MilitarySystem.md](MilitarySystem.md#wachturm-dd-076-ersetzt-die-platzierung-aus-dd-069)).
- Kosten: 600 Taler, 8 Holz, 12 Ziegel, 4 Werkzeug, 2 Kanonen.
- 300 Lebenspunkte, Reichweite 9, schießt automatisch auf feindliche Schiffe (Piraten und Kriegsgegner).
- Reparatur gegen Ziegel und Taler.
- Zerstört wird er zur Ruine.
- Freischaltung ab 100 Siedlern (Startwert).

## Sichtbarkeit für Spieler

Was ein Spieler über die Piraten weiß, wird pro Spieler **und pro Crew** gespeichert (`PlayerState.PirateIntel`, Schlüssel ist die Crew-ID).

- **Gerücht:** Sobald ein Piratenschiff in Sichtweite (12 Felder) eines eigenen Schiffs, Turms oder Kontors kommt, oder nach einem Überfall:
  - Ein großer, ungenauer Kreis erscheint.
  - Sein Mittelpunkt ist mit dem gesäten RNG versetzt, enthält aber die Begrenzungsbox des Reviers.
- **Bekanntes Revier:** Sobald ein eigenes Schiff die Nestinsel erkundet (8 Felder, wie `ExplorationRules`):
  - Die genaue, küstenfolgende Reviergrenze und das Nest werden angezeigt.
- **Anzeige:**
  - Rote, schraffierte Zone in der Minimap, der großen Karte und als Overlay in der Welt.
  - Totenkopf-Markierung am Nest.
- **Ein/Aus auf der großen Karte (Taste M):**
  - Ein Schalter „Piratenreviere“ blendet Zonen, Nest-Markierungen und Legende ein oder aus.
  - Die Wahl wird in [client/scripts/Core/AppSettings.cs](../../client/scripts/Core/AppSettings.cs) gespeichert (`user://settings.cfg`, Schlüssel z. B. `map/show_pirate_zones`, Standard: an).
  - Beim erneuten Öffnen der Karte und nach einem Neustart bleibt die Wahl erhalten.
  - Das ist reine Darstellung und betrifft nicht die Simulation.
- **Handelsrouten-Editor:** Warnung, wenn eine Route durch ein bekanntes Revier führt (Strecke feldweise über `IsInRevier` abgetastet).
  - Automatisches Umfahren ist optional und kommt später, siehe unten.

## Technische Umsetzung

### Fraktion

- Jede Crew ist ein Besitzer mit negativer ID (`-1` bis `-4`, Hilfsfunktion `SimConstants.IsPirate(owner)`).
- `GameState.PirateCrews` ist eine nach ID sortierte Liste von `PirateCrewState`:
  - Crew-Definition, Kasse, Lager, Nest-ID, Revier, Wellenzähler, Pausen-Timer, Schutzgeld- und Auftragsverträge, eigene `ExploredIslands`.
- Iteriert wird immer in fester Reihenfolge nach Crew-ID, damit die Simulation deterministisch bleibt.
- Kein `PlayerState`. So bleiben Diplomatie, Punkte und Sieg unberührt.
- Gesteuert wird die Fraktion direkt durch ein System, wie `FreeTraderShipSystem`.
- Alle Mutationen laufen über dieselben Hilfsfunktionen wie bei Spielern: `ConstructionRules`, `ShipyardSystem`, `MaritimeRules.IssueOrder`.

### Feindschaft

- In `DiplomacyRules.AreHostile` gilt:
  - Pirat gegen Spieler ist feindlich, außer bei aktivem Schutzgeld dieser Crew oder einem ergebenen Schiff.
  - Pirat gegen eine andere Crew ist immer feindlich.
- Der Freie Händler (Besitzer 0) bleibt neutral.
- `NavalCombatSystem` begrenzt Schaden zwischen Crews auf 20 % Rest-Lebenspunkte. Danach folgen Kapitulation und Beuteübergabe über dieselbe Logik wie bei `surrenderShip`.

### Kampf gegen Gebäude

- `BuildingDefinition.Defense` (Reichweite, Schaden, Abklingzeit, maximale Lebenspunkte), dazu `BuildingState.Health`.
- Gilt nur für Türme und das Piratenkontor.
- `NavalCombatSystem` wird erweitert um „Schiff gegen Gebäude“ und „Turm gegen Schiff“.
- Zerstörung läuft über die vorhandene Ruinenlogik von `FireRules.BurnDown`.

### Systeme

Neue Schritte in `SystemPipeline` nach der Schiffsbewegung:
- `PirateWaveSystem`
- `PirateNestSystem` (Bau, Werft, Reparatur)
- `PirateShipSystem` (Patrouille, Jagd, Überfall, Rückzug)
- `PirateIntelSystem`

Jedes nutzt einen eigenen RNG-Strom (`GameSimulation.CreatePirateRng`).

### Befehle

Alle mit Prüfung auf dem Host:
- `surrenderShip`
- `setShipAutoSurrender`
- `payPirateTribute`
- `hirePirates`
- `buyPirateGoods` (Hehlerware am Nest; eigene Preisregel statt `TradeOfferRules`, weil der Verkäufer eine Crew ist)
- Wachturm über den normalen Baubefehl `placeBuilding`
- `repairBuilding`
- `attackBuilding`
- `dev.spawnPirateCrew` (für das Debug-Menü F8: spawnt sofort die nächste Piratencrew-Welle ohne auf 30 min / 250 Einwohner oder den 20-min-Abstand zu warten)

### Inhalte

- Neue Datei `Content/Data/pirates.json` mit Wellen, Schwellen, Preisen und Revier.
- `ships.json` um `pirate_ship` und `pirate_settler_ship` ergänzen.
- `buildings.json` ergänzen um:
  - `watchtower`
  - die Piratengebäude `pirate_trading_post`, `pirate_hut`, `pirate_fisher`, `pirate_woodcutter`, `pirate_distillery`, `pirate_forge`, `pirate_tower`
  - alle Piratengebäude mit dem Merkmal `factionOnly: pirates`, damit Spieler und KI sie nicht bauen können.
- `tiers.json` um die Stufe `pirates` ergänzen (Bedürfnisse Nahrung und Alkohol, keine Steuern, kein Aufstieg).
- Die Inhaltsprüfung und die Tests werden entsprechend erweitert.

### Versionen

- Spielstand-Format 13 → 14 in `SaveGameSerializer`.
- Protokoll 17 → 18 in `Messages.cs`.
- Neue `SimEventType`-Werte nur ans Ende anhängen:
  - `PirateWaveArrived`, `PirateRaidWarning`, `PirateRaid`, `PirateNestFounded`, `PirateNestDestroyed`, `PirateIntelUpdated`, `PirateTributePaid`, `PiratesHiredAgainstYou`, `PirateCrewClash`.
  - Bei der Umsetzung dazugekommen: `BuildingAttacked`, `BuildingFired`, `BuildingDestroyed`, `BuildingRepaired`, `PirateWaveDefeated`, `PirateNestUpgraded`, `PirateRaidAborted`, `PirateShipPlundered`, `PirateShipSurrendered`, `PirateTributeVoided`, `PirateShipSunk` (Piraten haben ein Spielerschiff versenkt; die KI zählt Schiff und Ladung als Verlust).
  - Jedes Piratenereignis trägt die Crew-ID in `SimEvent.Value`.

### Client

- Minimap-Ebene und Overlay in der Welt (nach dem Vorbild von `TerritoryRenderer`).
  - Jede Crew in ihrer eigenen Farbe.
  - Überlappungen als umkämpfte Gewässer.
- Totenkopfschiffe und Piratengebäude in der Segel- und Flaggenfarbe der Crew.
- Legende mit allen bisher gesichteten Crews.
- Nestfenster mit Schutzgeld, Auftrag und Hehlerware.
- Schaltfläche für die weiße Flagge im Schiffsfenster.
- Meldungen in der Ereignisliste.
- Lobby-Optionen für den Piratenmodus und „Piraten kehren zurück“ (Immer wieder / Begrenzt mit Anzahl).
- Schalter „Piratenreviere“ auf der großen Karte (M), gespeichert in `AppSettings`.
- Debug-Menü (F8, [`client/scripts/UI/DebugPanel.cs`](../../client/scripts/UI/DebugPanel.cs)): Schaltfläche „Piratencrew spawnen“ (löst sofort die nächste Welle aus, unabhängig von Zeit- und Einwohnerschwelle; zeigt außerdem aktiven Crew-Status an).

### KI (`MediumAi`)

- Baut nach einem Überfall einen Wachturm auf der betroffenen Insel.
- Bewaffnet Routenschiffe im bekannten Revier oder lässt sie sich ergeben.
- Zahlt Schutzgeld, wenn es günstiger ist als die erwarteten Verluste.
- Meidet bekannte Reviere bei der Wahl neuer Kolonien.

## Umsetzung

Arbeitspakete und Stand: `.claude/handoffs/2026-12-21-pirates.md`. Die dort unter „Decisions“ festgehaltenen Details (Startwerte, Reihenfolgen, Grenzfälle) gelten als Verfeinerung dieser Spezifikation.

Stand 21.12.2026: vollständig umgesetzt bis auf „Bewusst später“. Wichtige Verfeinerungen:
- Crews sind Fraktionen mit negativen Besitzer-IDs (−1 … −4) in `GameState.PirateCrews`, keine Spieler; das Nestlager ist das Inventar der Nest-Siedlung.
- Gebäude-HP werden als Schaden gespeichert (`BuildingState.Damage`); Stufen sind eigene Kontor-Gebäude (`pirate_trading_post`, `pirate_hideout`, `pirate_fortress`), der Ausbau tauscht die Definition an Ort und Stelle.
- Piraten bauen schlichte Wege auch auf Strand (keine Kaimauern), damit Nester an schmalen Küsten Fischer und Holzfäller anbinden können.
- Die Wachtürme der Stufe III heißen `pirate_tower_fortified`; vorhandene Palisadentürme werden für die Kostendifferenz verstärkt.
- Spieler legen nie am Nest an; Besuche laufen über Anlegereichweite und Verhandlungsradius (`visit.parleyRadius` 10).
- Prüfung: Entwickler-Szenario `pirates` (Nr. 12, Crew landet 24 Felder vor ihrem Nestplatz) mit Client-Szenariotest; Determinismus und Fortsetzung nach dem Laden (`PirateLongRunTests`). Vier Crews mit 28 Schiffen kosten im Debug-Build etwa 0,35 ms pro Tick.
- Balance-Test (`PirateBalanceTests`, WP-12): Normal-Modus, 4 mittlere KIs auf einer großen Karte (528², 2 Crews), natürliche Aktivierung, 60 Spielminuten nach der ersten Welle. Ziele: jede Crew überfällt oder entert mindestens einmal, mindestens eine Crew erreicht Stufe II, keine KI ist pleite oder ausgelöscht; dazu die Prüfung, dass Piraten weder Waren noch Taler aus dem Nichts bekommen. Gemessen (Seed 11): erste Welle bei Minute 56, Stufe II 20 bzw. 22 min nach der Gründung, Crew 1 mit 2 Überfällen und 6 Enterungen, Crew 2 (kein Kolonie-Ziel im Revier) mit 3 Enterungen. Vorher: Stufe II erst nach 47 min bzw. gar nicht, 0 Überfälle. Seit DD-070 mit 3 Crews und zusätzlichen Prüfungen (Stufe-I-Revier 5–30 % des Kartenwassers, wächst pro Stufe, umkämpftes Wasser < 25 %, höchstens halb so viele Heimat- wie Gesamtüberfälle).
- Mehr-Seed-Messung (`Pirate_balance_over_large_maps`, nur mit `ISLAND_PIRATE_BALANCE=1`, Release): 5 große Karten, 75 Spielminuten nach der ersten Welle; Ergebnisse in [PirateRevier.md](PirateRevier.md#balancing-dd-070).

## Bewusst später (optional, nicht in diesem Plan)

- Automatisches Umfahren von Revieren bei der Wegsuche der Schiffe (die Pfadkosten ändern sich, Folgen für die Leistung prüfen).
- Waren über Bord werfen, um schneller zu fliehen.
- Eine Crew gegen eine andere Crew anheuern.
- Beschuss anderer Küstengebäude (bewusst ausgeschlossen: Plündern statt Zerstören).