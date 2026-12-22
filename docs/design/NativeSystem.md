# Eingeborenensystem (DD-083)

## Ziel und Grundprinzipien

Die Eingeborenen sollen sich wie die Eingeborenen aus Anno 1602 anfühlen: friedliche Dörfer auf fremden Inseln, mit denen man Stoffe und Alkohol gegen Tabakwaren oder Gewürze tauscht. Gleichzeitig sollen sie die bekannten Schwächen des Originals nicht haben: kein versteckter Kurs, kein versehentlicher Krieg, kein Dorf, das man nur durch Zerstören (und Fluch) loswird. Fünf Regeln gelten für alles, was folgt:

- **Nichts aus dem Nichts.**
  - Jede Ware des Dorfs kommt aus einem Betrieb mit Arbeitern und echten Inselressourcen (Fischgründe, Wald, Fruchtbarkeit).
  - Kein Timer füllt Waren nach. Bau, Reparatur und Krieger bezahlt das Dorf aus dem eigenen Lager.
  - Nur die Startausstattung ist fest und in `natives.json` dokumentiert.
- **Gleiche Regeln.**
  - Dorfbetriebe nutzen dieselben Mechaniken wie Spielergebäude: Produktion, Arbeiter, Einzugsbereich, Felder, nachwachsende Bäume. Nur die Werte sind eigene, einfachere.
  - Barter-Nachfrage und -Angebot ergeben sich aus echtem Verbrauch und echtem Bestand.
- **Friedlich und berechenbar.**
  - Eingeborene greifen nie von sich aus an.
  - Der Tauschkurs ist fest und sichtbar, Bruchteile werden gutgeschrieben.
  - Krieg entsteht nur durch einen ausdrücklich bestätigten Angriff, nie durch Nähe, Wagen oder Bäume.
- **Krieg pro Stamm.**
  - Wer einen Stamm angreift, verliert nur diesen Handelspartner. Andere Stämme handeln weiter.
- **Deterministisch.**
  - Platzierung, Bauliste und Wachstum hängen nur vom Seed und vom Spielverlauf ab, mit fester Reihenfolge nach Stamm-ID.

## Was Anno 1602 hatte

Quellen: Anno-1602-Handbuch (Kapitel 7.5 und 8.6), [AnnoZone-Wiki „Eingeborene“](https://www.annozone.de/wiki-anno1602/record/8-eingeborene/), [Tim Howgego: Pirates and Natives](https://timhowgego.wordpress.com/anno_1602/gameplay/pirates_natives/), GameStar-Entwicklertipps 1998.

- **Dörfer:** Eingeborene leben in Dörfern auf einigen Inseln, die man nicht besiedeln kann, solange das Dorf steht. Sie sind meist friedlich.
- **Tauschhandel:** Man liefert Stoffe und Alkohol und bekommt dafür Tabakwaren (nördliche Inseln) oder Gewürze (südliche Inseln). Geld fließt nicht.
- **Angriff und Fluch:** Wer ein Dorf angreift, verliert den Handel mit allen Stämmen. Wer das Häuptlingshaus zerstört, kann verflucht werden; laut GameStar-Tipps mit etwa 50:50 Wahrscheinlichkeit. Der Fluch bringt mehr Dürren (Felder verdorren), Brände und Pest.
- **Krieger:** Die Eingeborenen verteidigen ihr Dorf; die GameStar-Tipps erwähnen auch das Anwerben von Kriegern.

### Kritik aus der Community

- Der Handel lohnt nur ganz am Anfang. Danach sind die gelieferten Mengen zu klein, und eigene Plantagen ersetzen ihn.
- Der Kurs ist versteckt. Spieler nutzen einen Rundungstrick: Wer immer nur 1 t liefert, bekommt durch Aufrunden mehr zurück.
- Kriege entstehen aus Versehen, z. B. durch einen falschen Rechtsklick, und kosten dann den Handel mit allen Stämmen.
- Das Dorf blockiert wertvolle Fläche. Die einzige Lösung ist, es zu zerstören und den Fluch in Kauf zu nehmen.

Anno 1701 hat später Ansehen und Bündnisse mit Eingeborenen eingeführt. Daran lehnt sich die Freundschaft hier an.

### Was wir übernehmen oder verbessern

- **Übernommen:**
  - Höchstens ein Stamm pro Insel, mit Häuptlingshaus, Hütten, Werkstätten und Feldern.
  - Tabakwaren auf Nordinseln, Gewürze auf Südinseln; der Spieler liefert Stoffe oder Alkohol, ohne Taler.
  - Ein kleines Territorium sperrt das Bauen um das Dorf.
  - Eingeborene greifen nie selbst an; wenige schwache Krieger verteidigen das Dorf.
  - Wer das Häuptlingshaus zerstört, wird verflucht (Dürre, mehr Brände und Pest).
- **Verbessert:**
  - Krieg nur mit dem angegriffenen Stamm.
  - Fester, sichtbarer Kurs (Grundkurs 1 : 1,5) mit Guthaben statt Rundung.
  - Freundschaft pro Spieler verbessert den Kurs bis 1 : 2. Mehr Ware gibt es nur, wenn das Dorf wirklich wächst, und Handel lässt es schneller wachsen. So bleibt der Handel auch später interessant.
  - Kein versehentlicher Krieg: Angriffe auf Eingeborene brauchen eine Bestätigung.
  - Der Fluch ist sicher, aber klar begrenzt (15 Spielminuten) und im HUD sichtbar.
  - Friedliche Umsiedlung gegen Waren statt „zerstören und verflucht werden“.
  - Automatische Routen für Marktwagen und Schiffe mit Dorf-Haltestellen.
  - Das Dorf ist eine echte, lebendige Wirtschaft statt Kulisse.

## Kreislauf der Dorfwirtschaft

```mermaid
flowchart LR
    Insel["Fischgruende, Wald, Fruchtbarkeit"] -->|"Arbeiter aus Huetten"| Betriebe["Fischer, Jagdhuette, Holzsammler, Felder, Werkstaetten"]
    Betriebe -->|"Nahrung, Holz, Bast"| Lager["Haeuptlingshaus: Dorflager"]
    Betriebe -->|"Tabakwaren oder Gewuerze"| Lager
    Betriebe -->|"wenig Stoffe, Alkohol"| Lager
    Lager -->|"Nahrung, Stoffe, Alkohol"| Bewohner["Bewohner verbrauchen"]
    Lager -->|"Holz, Nahrung"| Bau["Neue Huetten, Reparatur, Krieger"]
    Spieler -->|"Stoffe, Alkohol (Guthaben)"| Lager
    Lager -->|"Tabakwaren oder Gewuerze gegen Guthaben"| Spieler
    Bewohner -->|"Beduerfnisse erfuellt"| Wachstum["Dorf waechst bis 6 Huetten"]
    Wachstum --> Betriebe
```

Ohne Handel wächst das Dorf langsam, weil es Stoffe und Alkohol nur zu etwa einem Drittel selbst deckt. Mit Handel sind die Bedürfnisse voll erfüllt, das Dorf wächst deutlich schneller und kann dann auch mehr Tabakwaren oder Gewürze abgeben.

## Spielregeln (Startwerte, alle in `natives.json`, festgehalten als DD-083)

### Aktivierung und Anzahl

- Neue Lobby-Option `MatchConfig.NativeMode`: Aus / Wenige / Normal / Viele, Standard Normal, in der Karte „World events“.
- Auch im Friedensmodus vorhanden; Angriffe auf Eingeborene sind dort gesperrt.
- Alte Spielstände ohne diese Option laden mit `NativeMode` Aus.
- **Kandidaten:** besiedelbare Inseln, keine Startinsel, keine Händlerinsel, mindestens Größenklasse „Mittel“.
- **Anzahl** = Kandidaten / 12 (Wenige), / 7 (Normal), / 4 (Viele); mindestens 1, höchstens die Hälfte der Kandidaten. Die Teiler stehen in `natives.json`. Die Anzahl wächst so automatisch mit der Kartengröße.

### Platzierung (fair und deterministisch)

- Höchstens ein Stamm pro Insel, nie auf einer Startinsel oder einer Händlerinsel.
- Nur Inseln mit der passenden Fruchtbarkeit (Tabak im Norden, Gewürze im Süden) und mit Wald oder Fischgründen für die Nahrung.
- **Rangfolge** wie `PirateNestRules.RankSites`:
  1. Mindestabstand zu den Startinseln, mit gelockerten Stufen, falls zu wenige Inseln passen.
  2. Verteilung über die Karte (Abstand zu schon gewählten Dörfern).
  3. Küstennähe des Häuptlingshauses (Schiffshandel möglich).
  4. Gleichstand: Inselindex.
- Das Dorf liegt am Inselrand, damit es eine Insel nie in zwei Hälften teilt.
- Das Ergebnis hängt nur vom Seed ab.

### Dorf und Territorium

- **Gebäude:** Häuptlingshaus (Dorflager, Handelsplatz, Territorium, Verteidigung), Hütten, Werkstätten und Felder. Alle mit `factionOnly: "natives"`, also nicht für Spieler und KI baubar.
- **Territorium:** kleiner Kreis (Radius 7, Platz für ein volles Dorf mit 6 Hütten) um das Dorf. Spieler können darin nicht bauen (über die vorhandene Prüfung `PlacementCheck.TerritoryStatus`). Der Rest der Insel bleibt besiedelbar.
- **Eroberung:** Dörfer lassen sich nicht einnehmen (`ConquestSystem`), nur zerstören.

### Dorfwirtschaft

Nach dem Vorbild der Piratensiedlung (DD-069, [PirateSystem.md](PirateSystem.md#piratensiedlung-und-exklusive-gebäude)).

**Bewohner:** neue Stufe `natives` in `tiers.json`, nur für Eingeborene.
- **Eingeborenenhütte:** 2×2, 4 Bewohner.
- **Start:** 3 Hütten (etwa 12 Bewohner), höchstens 6 Hütten.
- **Grundbedürfnis Nahrung:** Fehlt sie, ziehen Bewohner ab (wie DD-059). Ohne Arbeiter stehen die Werkstätten still.
- **Wachstumsbedürfnisse Stoffe und Alkohol:**
  - Das Dorf stellt beides selbst her, aber langsam: etwa ein Drittel dessen, was ein volles Dorf braucht.
  - Die Bewohner verbrauchen beides wirklich.
  - **Barter-Nachfrage** = Verbrauch − eigene Produktion − Bestand.
- **Wachstum:** Ohne Handel wächst das Dorf langsam bis zur Höchstzahl an Hütten. Mit eingetauschten Stoffen und Alkohol sind die Bedürfnisse voll erfüllt, und es wächst deutlich schneller.
- **Keine Taler:** keine Steuern, keine Kasse. Bau, Reparatur und Krieger kosten nur Holz und Nahrung, beides selbst erzeugt. Kein Dorfgebäude kostet Werkzeug, Ziegel oder andere Waren, die das Dorf nicht herstellen kann.

**Werkstätten** (Werte als Vorschlag in `buildings.json`):
- **Eingeborenen-Fischer:** Fischgründe wie die Fischerhütte, 1 Arbeiter, liefert Nahrung.
- **Jagdhütte:** Wald im Umkreis, 1 Arbeiter, liefert Nahrung.
- **Holzsammler:** fällt Wald wie der Förster, Bäume wachsen nach denselben Regeln nach, 1 Arbeiter, liefert Holz.
- **Tabakfeld oder Gewürzfeld:** Plantage mit angelegten Feldern, 2 Arbeiter, braucht die Fruchtbarkeit der Insel.
- **Tabakdreher** (nur im Norden): 1 Rohtabak → 1 Tabakwaren, 1 Arbeiter.
- **Bastfeld:** wächst auf jeder Insel und liefert die interne, nicht handelbare Ware `bast`.
- **Webhütte:** 2 Bast → 1 Stoffe, langsam, 1 Arbeiter.
- **Brauhütte:** 2 Nahrung → 1 Alkohol, langsam, 1 Arbeiter.
- **Häuptlingshaus:** Dorflager, Handelsplatz, Territorium, Verteidigung.

Hinweis zur 50-%-Fruchtbarkeit: Auf Inseln mit halber Fruchtbarkeit wachsen Tabak- und Gewürzfelder langsamer. Nach DD-041 kennt die Karte zurzeit nur ja oder nein; die Regel greift erst, falls halbe Fruchtbarkeit wieder eingeführt wird.

**Startausstattung:** feste, dokumentierte Startgebäude plus ein kleiner Bestand an Nahrung und Holz. Danach hat das Dorf nur, was es selbst herstellt oder eintauscht.

**Bauliste:** Das `NativeVillageSystem` baut deterministisch in dieser Reihenfolge, immer nur, wenn genug Holz und Nahrung im Lager sind:
1. Ruinen ersetzen
2. Nahrungsbetriebe (Fischer, Jagdhütte)
3. Holzsammler
4. Felder (Tabak oder Gewürze)
5. Tabakdreher
6. Brauhütte
7. Bastfeld und Webhütte
8. weitere Hütten bis zur Höchstzahl

Fehlt Material, wartet das Dorf.

**Lebendig:** Die vorhandenen Darstellungen werden wiederverwendet (DD-011, DD-013): Arbeiter gehen zu Feldern, Wald und Küste, Felder werden angelegt und geerntet, Bäume wachsen nach, neue Hütten erscheinen als Baustelle, Bewohner laufen umher.

**Krieger:**
- Start mit 2 Kriegern, feste Höchstzahl.
- Ersatz kostet Nahrung, Holz und einen Bewohner. Gefallene Krieger werden nicht wiederbelebt.
- Sie verteidigen nur das Dorf.

### Tauschhandel

- **Waren:** Der Spieler liefert Stoffe oder Alkohol und bekommt die Ware des Stamms (Tabakwaren im Norden, Gewürze im Süden). Keine Taler.
- **Kurs:** fest und sichtbar. Grundkurs 1 : 1,5, also 1 t Stoffe oder Alkohol ergibt 1,5 t Guthaben in der Stammesware.
- **Guthaben:**
  - Liefern schreibt dem Spieler beim Stamm Guthaben gut, auch in Bruchteilen. Es gibt keinen 1-Tonnen-Rundungstrick.
  - Abholen ist durch das Guthaben und durch den echten Bestand des Dorfs begrenzt.
  - Liefern und Abholen sind getrennte Aktionen.
  - Geliefert wird nur, was das Dorf wirklich braucht (Barter-Nachfrage); angeboten wird nur der echte Bestand.
- **Freundschaft** pro Spieler und Stamm:
  - steigt mit jeder gehandelten Tonne,
  - Stufen Fremd, Bekannt, Freund, Vertraut,
  - höhere Stufen verbessern den Kurs bis 1 : 2 (Zwischenwerte und Schwellen in `natives.json`),
  - mehr Ware gibt es dadurch nicht, nur über echtes Wachstum des Dorfs.
- **Wege:**
  - **Schiff:** wenn das Häuptlingshaus in Küstennähe liegt (die Platzierung bevorzugt solche Plätze).
  - **Marktwagen** (DD-062): über Land, in Reichweite des Häuptlingshauses.
  - **Automatische Routen:** siehe unten.

### Automatische Routen für Marktwagen und Schiffe

Wichtig für den Komfort, damit Tauschhandel nicht Dauer-Klickarbeit wird.

- **Marktwagen-Routen** funktionieren wie Schiffsrouten. Haltestellen liegen auf der Insel des Wagens:
  - eigenes Kontor oder eigener Marktplatz: Laden und Entladen,
  - fremdes Kontor: Kaufen und Verkaufen nach dessen Handelsmenü,
  - Eingeborenendorf: Tauschhandel. Entladen liefert Stoffe oder Alkohol (Guthaben), Laden holt die Stammesware aus dem Guthaben.
- Der Wagen fährt über die Landnavigation von Haltestelle zu Haltestelle. Es gelten dieselben Handels- und Tauschregeln wie von Hand. Ein manueller Fahrbefehl pausiert die Route.
- Warnungen wie bei Schiffen, dazu die neue Warnung `NoBarter` (Dorf feindlich, keine Nachfrage, kein Guthaben oder kein Bestand).
- **Schiffsrouten** bekommen ebenfalls Dorf-Haltestellen, wenn das Häuptlingshaus an der Küste liegt.
- Der Host prüft, dass alle Haltestellen auf der Insel des Wagens liegen und zum Fahrzeug passen.

### Entdeckung

- Fährt ein Schiff an der Insel vorbei (Erkundungsradius wie `ExplorationRules`), entdeckt der Spieler das Dorf.
- Meldung „Eingeborenendorf entdeckt“ (`NativeVillageDiscovered`).

### Konflikt

- **Kein versehentlicher Krieg:**
  - Eingeborenengebäude und -krieger lassen sich nur mit einem Angriffsbefehl mit `confirmed`-Markierung angreifen; der Client fragt vorher nach.
  - Nähe, Marktwagen und Bäume lösen nie Krieg aus.
  - Im Friedensmodus sind Angriffe auf Eingeborene gesperrt.
- **Krieg pro Stamm:** Ein bestätigter Angriff bedeutet Krieg mit genau diesem Stamm. Handel mit anderen Stämmen bleibt möglich.
- **Fluch** (wenn der Spieler das Häuptlingshaus zerstört):
  - Eine eigene Produktionsinsel des Angreifers bekommt 15 Spielminuten lang eine Dürre: Farmen und Plantagen arbeiten mit 50 %.
  - Sind Katastrophen eingeschaltet, steigt in dieser Zeit für diesen Spieler die Wahrscheinlichkeit für Brand und Pest.
  - Das Goldvorkommen auf der Insel des Stamms verschwindet.
  - Der Fluch ist im HUD mit Restzeit sichtbar.

### Friedliche Umsiedlung

- Ab der Freundschaftsstufe Freund kann ein Spieler den Stamm bitten umzuziehen.
- Er bezahlt mit Waren (Stoffe, Alkohol, Holz; Mengen in `natives.json`). Die Bezahlung geht ins Dorflager.
- Der Stamm baut mit den normalen Baukosten neu auf; die Abrisserstattung der alten Gebäude zählt mit.
- Ziel: ein freier Platz auf derselben Insel, sonst eine freie Insel (gleiche Platzierungsregeln).
- Das alte Territorium wird frei. Die Freundschaft bleibt erhalten.

## Technische Umsetzung

### Fraktion

- Jeder Stamm ist ein Besitzer mit negativer ID ab `-10` (Piraten nutzen `-1` bis `-4`), Hilfsfunktion `SimConstants.IsNative(owner)`.
- `GameState.NativeTribes` ist eine nach ID sortierte Liste von `NativeTribeState`: Siedlung, angebotene Ware, Guthaben und Freundschaft pro Spieler, Kriegszustand pro Spieler, Fluch-Daten, entdeckt von.
- Kein `PlayerState`. Diplomatie, Punkte und Sieg bleiben unberührt.
- Das Dorflager ist das Inventar der Dorf-Siedlung.
- `DiplomacyRules`: Eingeborene sind nie feindlich, außer im Krieg mit genau diesem Spieler.

### Systeme

- `NativePlacementRules` (Partiebeginn, nach dem Vorbild von `PirateNestRules`).
- `NativeVillageSystem` (Wirtschaft, Wachstum, Bauliste, Krieger) in der `SystemPipeline`.
- `NativeTradeRules` (Kurs, Guthaben, Freundschaft, Reichweite).
- `MarketCartRouteSystem` (Routen für Marktwagen), Dorf-Haltestellen in `TradeRouteSystem`.
- `NativeCurseSystem` (Dürre-Faktor in der Farm-Produktion, Zuschlag in `FireSystem` und `PlagueSystem`, Entfernen des Goldvorkommens).

### Befehle

Alle mit Prüfung auf dem Host:
- Tauschhandel liefern und abholen, per Schiff oder Marktwagen.
- Marktwagen-Routen (Fahrzeugart, Wagen-IDs, Haltestellenart `NativeVillage`).
- Angriffe auf Eingeborene nur mit `confirmed`.
- `RequestNativeRelocation`.

### Inhalte

- Neue Datei `Content/Data/natives.json` mit Anzahl-Teilern, Kurs, Freundschaftsstufen, Startausstattung, Krieger, Fluch und Umsiedlungskosten.
- `buildings.json` um die Dorfgebäude mit `factionOnly: "natives"` ergänzen; `tiers.json` um `natives`; `units.json` um den Krieger; `resources.json` um `bast` (nicht handelbar).
- Die Inhaltsprüfung stellt sicher: Dorfgebäude kosten nur Holz und Nahrung, jede Angebotsware wird von einem Dorfgebäude hergestellt, `bast` ist nicht handelbar.

### Versionen

- Spielstand-Format 17 → 18 in `SaveGameSerializer`; alte Stände laden mit `NativeMode` Aus.
- Protokoll 22 → 23 in `Messages.cs`.
- Neue Enum-Werte (`SimEventType`, `RouteStopKind.NativeVillage`, `RouteWarning.NoBarter`) nur ans Ende anhängen.

### Client

- Lobby-Option „Natives“ in der Karte „World events“.
- Eigene Modelle für alle Dorfgebäude (Lehm, Schilf, Häute, Totem) und Krieger, Akzent in der Stammesfarbe `natives.color`, auch auf Minimap und Lebensbalken.
- Dorffenster (`NativeVillageWindow`) am Häuptlingshaus: Status, Freundschaftsstufe mit Fortschritt, Hütten, Angebotsbestand, Kurs, Guthaben; Liefern 1/5/10 je angenommener Ware mit Nachfrage, Abholen 1/5/10, Umsiedlung mit Kosten. Es nimmt das gewählte Schiff oder den gewählten Wagen in Reichweite, sonst das erste eigene.
- Routen-Editor: „New cart“ für Marktwagen-Routen (Haltestellen nur auf der Insel der ersten Haltestelle), entdeckte Dörfer als Haltestelle (bei Schiffen nur küstennahe), „+ Deliver“ / „+ Pick up“ mit den passenden Waren; Wagenfenster zeigt Route und Haltestelle und hat „Routes“ und „Village“.
- Strg+Rechtsklick auf Krieger oder Dorfgebäude (nicht im Friedensmodus) öffnet „Declare war?“, erst dann geht der Befehl mit `confirmed` raus; im Krieg mit dem Stamm genügt ein Rechtsklick. Meldungen für Entdeckung, Krieg, Zerstörung mit Fluch, Umsiedlung; rote Fluch-Restzeit in der oberen Leiste.

### KI (`MediumAi`)

- Wertet Inseln mit Eingeborenen bei der Kolonienwahl ab.
- Tauscht überschüssige Stoffe und Alkohol, wenn ihr Tabakwaren oder Gewürze fehlen.
- Greift Eingeborene nie an.

## Umsetzung

Arbeitspakete und Stand: `.claude/handoffs/2026-12-22-natives.md`. Stand 22.12.2026: umgesetzt (Simulation, KI und Client). Die Quick-Play-Karte hat keine geeignete Insel, Dörfer erscheinen auf mittleren und großen Karten.
