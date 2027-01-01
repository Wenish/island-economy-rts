# Design Decisions

Zentrales Log aller festgelegten Game-Design- und Gameplay-Entscheidungen.
Die neueste Entscheidung steht oben. Entscheidungen werden nicht gelöscht, sondern
als `Superseded by DD-NNN` markiert.

Der jeweils gültige Stand wird zusätzlich in die GDD (`GameDesignDocument.md`)
oder in die zuständige Detail-Spezifikation übernommen.

## Format

```
### DD-NNN – <Titel>
- Datum: YYYY-MM-DD
- Status: Gültig | Superseded by DD-NNN
- Entscheidung: <was gilt>
- Begründung: <falls angegeben>
- Betrifft: GDD §x.y, <Spec-Datei>
- Ersetzt: <DD-NNN oder vorherige Annahme der GDD>
```

## Entscheidungen

### DD-178 – Katzen auf den Feldern
- Datum: 2027-01-01
- Status: Gültig
- Entscheidung: Auf den Feldern laufen ab und zu kleine Katzen gemütlich herum oder schlafen dort. Kommt ein Bauer zum Ernten in ihre Nähe, steht eine schlafende Katze auf und läuft weiter.
  - **Menge:** selten. Etwa jede 6. Feldfarm hat eine Katze, die rund die Hälfte der Zeit draussen ist. Es darf die Leistung nicht spürbar belasten.
  - **Überall gleich:** Aussehen, Ort und Schlaf sind bei allen Spielern gleich, ohne dass dafür etwas über das Netzwerk geht. Nur nachdem ein Bauer eine Katze geweckt hat, kann es kurz abweichen, zum Beispiel für jemanden, der gerade erst beitritt.
  - **Werte aus der Umsetzung, nicht eigens vom Nutzer festgelegt:** Gilt für alle Farmen mit mindestens 4 Feldern, auch bei KI-Spielern und Eingeborenen, nicht bei Brand, Ruine oder Baustelle. Abschnitte von 200 s Spielzeit, pro Ausflug 2 bis 3 Halte, einer davon ein Schlaf von 40 bis 80 s. Eine Katze wacht auf, wenn ein Bauer näher als etwa 1,1 Felder kommt. Nachts sind sie seltener draussen, bei Regen und Sturm gar nicht. Sie schlafen am Rand des Feldes, weil reifes Getreide sie sonst verdeckt.
  - Reine Darstellung ohne Einfluss auf Regeln, Spielstände oder Netzwerk.
- Betrifft: GDD §25.4, `docs/art-direction/asset-production-guide.md`, Feature-Matrix „Neu im Rework“
- Ergänzt: DD-011, DD-165

### DD-177 – Kleine Details sitzen fest am Boden
- Datum: 2027-01-01
- Status: Gültig
- Entscheidung: Steine, Blumen, Gras und Schilf dürfen nicht schweben.
  - **Kies am Ufer:** nur noch etwa halb so viele Stellen, jede anders, mit 3 bis 7 einzelnen Steinen verschiedener Grösse an der Wasserlinie.
  - **Wiese:** Die Menge an Gras, Blumen und Steinen bleibt gleich.
  - **Schatten:** ein einfacher weicher Fleck unter jedem dieser kleinen Dinge. Er muss sehr wenig Leistung kosten und nicht detailliert sein.
  - **Werte aus der Umsetzung, nicht eigens vom Nutzer festgelegt:** Der Schatten läuft beim Herauszoomen aus, sonst wirkt die Wiese gesprenkelt. Schilf hat keinen Fleck, nur einen dunkleren Fuss. Blumen haben Stiele und ein gemeinsames Blattpolster.
  - Reine Darstellung ohne Einfluss auf Regeln, Spielstände oder Netzwerk.
- Begründung: Die kleinen Steine am Fluss und die Details auf der Wiese wirkten schwebend, der Kies zu sehr nach Muster.
- Betrifft: GDD §25.1, `docs/art-direction/asset-production-guide.md`, `docs/art-direction/technical-art-guide.md`, Feature-Matrix „Details am Boden“
- Ergänzt: DD-088, DD-166

### DD-176 – Feuer aus runden Flammen statt Zungen
- Datum: 2027-01-01
- Status: Gültig
- Entscheidung: Das Feuer sieht nicht mehr nach Tentakeln aus, sondern passt zur gemalten Spielzeugwelt. Runde Flammen entstehen in der Glut, steigen auf, laufen spitz zu und verschwinden. Nichts ist festgewachsen, nichts schlängelt sich.
  - **Farbe:** gelb im Kern, aussen orange, an den Spitzen rot. Dazu wenige Funken. Der dunkle Rauch bleibt.
  - **Gilt für:** brennende Gebäude, brennende Schiffe und die Lagerfeuer, an denen Eingeborene sitzen.
  - **Werte aus der Umsetzung, nicht eigens vom Nutzer festgelegt:** weniger, dafür grössere Brandherde (höchstens 14 pro Gebäude), über das ganze Dach verteilt. Bäume und Schuppen im Hof brennen nicht.
  - Reine Darstellung ohne Einfluss auf Regeln, Spielstände oder Netzwerk.
- Betrifft: GDD §19.1, `docs/art-direction/technical-art-guide.md`, Feature-Matrix „Feuer“
- Ergänzt: DD-049, DD-088, DD-157

### DD-175 – Das Rad der Wassermühle dreht sich nur beim Mahlen, mit Wasser am Rad
- Datum: 2027-01-01
- Status: Gültig
- Entscheidung: Die Wassermühle bekommt einen schönen Wassereffekt, wenn ihr Rad sich dreht.
  - **Betrieb:** Das Rad dreht sich nur, während die Mühle mahlt, und läuft weich an und aus. Steht es, gibt es keinen Wassereffekt. So sieht man von aussen, ob die Mühle arbeitet.
  - **Stärke:** lebendig. Die Schaufeln heben Wasser, das in Fäden und Tropfen herabfällt, beim Eintauchen spritzt es, hinter dem Rad schäumt der Fluss, dazu ein Hauch Gischt. Gut sichtbar aus normaler Spielhöhe.
  - **Werte aus der Umsetzung, nicht eigens vom Nutzer festgelegt:** 2 s Anlauf, 3 s Auslauf, Pausen bis 1,5 s zwischen zwei Mahlgängen überbrückt das Rad. Es ist etwas grösser und sitzt tiefer als bisher, damit es in den Fluss eintaucht. Im Bau stehen alle Räder still, auch das der Windmühle.
  - Reine Darstellung ohne Einfluss auf Regeln, Spielstände oder Netzwerk.
- Betrifft: GDD §25.4, `docs/art-direction/technical-art-guide.md`, Feature-Matrix „Wassermühle“ und „Neu im Rework“
- Ergänzt: DD-057, DD-166

### DD-174 – Felsen im Meer
- Datum: 2027-01-01
- Status: Gültig
- Entscheidung: Die Felsen im offenen Meer stehen richtig im Wasser, sehen gut aus und sind nicht überall gleich.
  - **Im Wasser:** Jeder Fels steht auf dem Meeresgrund und kommt durch die Wasserlinie hoch, auch flach von der Seite gesehen schwebt nichts.
  - **Überall gleich:** Alle Spieler sehen dieselben Felsen. Das Aussehen folgt nur aus der Karte, dafür geht nichts über das Netzwerk.
  - **Werte aus der Umsetzung, nicht eigens vom Nutzer festgelegt:** sieben Arten (Felstürme, flache Klippen, Felsbogen, Tafelfels mit Gras, Felsplatten, Zwillinge, Felsnadel), die sich auf der Karte abwechseln. Jede Karte beginnt mit einer anderen. Grösse, Platz und Richtung jedes Felsens sind verschieden.
  - Reine Darstellung: Kacheln, Schiffswege, Regeln und Spielstände bleiben gleich.
- Betrifft: GDD §25.5, `docs/art-direction/art-direction.md`, Feature-Matrix „Neu im Rework“
- Ergänzt: DD-097

### DD-173 – Fischerboote weichen grossen Schiffen aus
- Datum: 2027-01-01
- Status: Gültig
- Entscheidung: Die kleinen Fischerboote fahren zur Seite, wenn ein grosses Schiff kommt, und kehren danach auf ihre Route zurück. Das wirkt ruhig und nicht hektisch.
  - **Keine Garantie:** Fährt eine ganze Flotte vorbei, darf ein Schiff auch durch ein Boot fahren.
  - **Überall gleich:** Alle Spieler sehen dasselbe, ohne zusätzlichen Netzwerkverkehr. Wer mitten in einem Ausweichen lädt oder beitritt, kann dieses Boot kurz etwas anders sehen, bis das Schiff vorbei ist.
  - **Beim Angeln** legt der Fischer die Rute weg, rudert zur Seite und angelt dann weiter.
  - **Werte aus der Umsetzung:** reagiert rund 4 s vorher, höchstens 0,6 Felder/s zur Seite und 0,35 zurück, höchstens 1,6 Felder neben der Route, rund ein halbes Feld Wasser zum Rumpf. Ruhende Schiffe werden umfahren. Nie über Land, am Steg gilt immer die normale Route.
  - Gilt für die Boote aller Fraktionen. Reine Darstellung, Ertrag, Regeln und die grossen Schiffe bleiben gleich.
- Begründung: Es soll lebendiger wirken, bisher fuhren die Schiffe mitten durch die Boote.
- Betrifft: GDD §25.4, `docs/art-direction/ships.md`, Feature-Matrix „Arbeiter bei der Arbeit“
- Ergänzt: DD-151

### DD-171 – Bigfoot im Wald und ein Ungeheuer im Meer
- Datum: 2027-01-01
- Status: Gültig
- Entscheidung: Ganz selten läuft ein Bigfoot kurz durch sehr dichten Wald und verschwindet wieder. Im Meer taucht ebenso selten ein Ungeheuer wie das von Loch Ness auf.
  - **Ort:** überall auf der Karte, nicht nur in der Nähe von Siedlungen.
  - **Häufigkeit:** jedes der beiden im Schnitt etwa einmal pro Spieltag (40 Minuten) irgendwo auf der Karte, nur für kurze Zeit. Die meisten Auftritte sieht niemand.
  - **Überall gleich:** Alle Spieler sehen dasselbe zur selben Zeit am selben Ort, ohne dass dafür etwas über das Netzwerk geht.
  - **Werte aus der Umsetzung, nicht eigens vom Nutzer festgelegt:** 15 bis 25 s sichtbar bei normaler Geschwindigkeit, zu jeder Tageszeit und bei jedem Wetter. Keine Meldung, kein Ton, nicht auf der Minimap. Ist der Weg im Wald bebaut oder gerodet, fällt der Auftritt aus. Das Ungeheuer taucht ab, wenn ein Schiff zu nahe kommt.
  - Reine Darstellung ohne Einfluss auf Regeln, Spielstände oder Netzwerk.
- Betrifft: GDD §25.4 und §25.5, `docs/art-direction/asset-production-guide.md`, Feature-Matrix „Neu im Rework“
- Ergänzt: DD-163, DD-165

### DD-170 – Fotomodus mit gemalten Himmeln und Kamerafahrten
- Datum: 2027-01-01
- Status: Gültig
- Entscheidung: Jeder Spieler kann im Match in einen Fotomodus wechseln. Dort fliegt eine freie Kamera mit echter Perspektive durch die Welt, und man sieht einen gemalten Himmel.
  - **Himmel:** als Shader gemalt, nicht als fertige Bilder. Alle Stimmungen der Referenztafel (Mittag, goldene Stunde, Sonnenuntergang, klare Nacht, Regennacht, Morgennebel, Sonnenuntergang im Nebel, Sturm, Nachtsturm) gehen fliessend ineinander über.
  - **Wolken:** weich und rund, wenige grosse Ballen, die ineinander verschmelzen. Keine vielen kleinen Kugeln, keine harten Kanten im Innern und keine Falten: Der Himmel darf nicht detaillierter wirken als die Welt darunter (Nutzer 2027-01-01).
  - **Licht:** Himmel und Welt benutzen dieselbe Tageszeit und dasselbe Wetter (DD-117). Das Meer spiegelt den Himmel, Fernes verblasst in seine Farbe.
  - **Kamerafahrten:** Wegpunkte setzen, weich abspielen, speichern. Für Trailer lässt sich eine Fahrt Bild für Bild als Video exportieren.
  - **Bloom und Tiefenunschärfe:** dezent und abschaltbar, nur im Fotomodus.
  - **Normale Ansicht:** bleibt genau wie bisher.
  - **Werte aus der Umsetzung, nicht eigens vom Nutzer festgelegt:** Taste F6. Tageszeit, Wetter und Sonnenrichtung lassen sich nur für die eigene Ansicht wählen, beim Verlassen gilt wieder die Partie. Im Einzelspiel kann man die Partie anhalten, im Mehrspieler läuft sie weiter.
  - Reine Darstellung ohne Einfluss auf Regeln, Spielstände oder Netzwerk.
- Begründung: Nutzer 2027-01-01: Die Kamera soll sich für einen Trailer filmisch platzieren lassen und dabei richtig gut aussehen.
- Betrifft: GDD §24, §25.1 und §26.11, `docs/art-direction/`, Feature-Matrix „Neu im Rework“
- Ersetzt: das Verbot von Bloom und Tiefenunschärfe aus DD-088 und DD-117, nur für den Fotomodus. Ergänzt DD-131

### DD-169 – Wasserfälle stäuben und spritzen
- Datum: 2027-01-01
- Status: Gültig
- Entscheidung: Die Wasserfälle von den Bergen und die an den Mündungen ins Meer werden überarbeitet. Partikeleffekte sind erlaubt, wenn sie zum Artstyle passen (DD-088), und man sieht das Wasser in der Luft (Gischt und Tropfen).
  - **Werte aus der Umsetzung, nicht eigens vom Nutzer festgelegt:** Beide Arten haben dasselbe fallende Wasser, das oben klar ist und unten weiss zerreisst. Am Berg kommt ein kurzer Bach zwischen Felsblöcken hervor. Am Meer fällt das Wasser steiler als bisher, darunter laufen Schaumringe nach aussen.
  - Reine Darstellung ohne Einfluss auf Regeln, Spielstände oder Netzwerk.
- Betrifft: GDD §25.1, `docs/art-direction/technical-art-guide.md`, Feature-Matrix „Neu im Rework“
- Ersetzt: Ergänzt DD-017 und DD-089. „Kein Nebel“ in GDD §25.1 meint den Bildeffekt über der ganzen Welt, nicht die Gischt an Wasserfällen.

### DD-168 – Inseln und Meer leuchten stärker und folgen den Referenzen enger
- Datum: 2027-01-01
- Status: Gültig
- Entscheidung: Die Farben von Inseln und Meer dürfen deutlich kräftiger sein und näher an den vier Referenzbildern liegen als nach DD-167.
  - **Grundpalette:** Wiesen, Wälder, karger Boden, Küste und Küstenwasser sind satter und heller.
  - **Stärke der Regionen:** 55 % an Land und 70 % im Meer statt 15 bis 25 % (`RegionStyle.cs`). Man sieht einer Insel an, aus welcher Gegend sie kommt.
  - **Bleibt wie in DD-167:** nur die Lage auf der Karte zählt, ein Licht für alle, eine Farbpalette pro Insel, Gebäude und Schiffe behalten ihre Farben, karger Boden bleibt erkennbar. Das Meer wechselt weiterhin ohne sichtbaren Übergang.
- Begründung: Nutzer 2027-01-01: Die Inseln wirkten zu wenig lebendig, auch das Meer darf näher an der Referenz sein.
- Betrifft: GDD §25.1, `docs/art-direction/`, Feature-Matrix „Neu im Rework“
- Ersetzt: Punkt „Dezent“ und „Endgültige Stärke“ in DD-167

### DD-167 – Neue Grundstimmung und regionale Farben der Inselwelt
- Datum: 2027-01-01
- Status: Gültig, die Stärke gilt nach DD-168
- Entscheidung: Die Welt bekommt eine sattere, wärmere Grundstimmung (Referenz 02: lebendiges Grün, türkises Küstenwasser, tiefes blaugrünes Meer, warme Erde). Dazu unterscheiden sich die Inseln je nach Lage auf der Karte leicht in der Farbe.
  - **Regionen:** Mitte Grundpalette. Norden tieferes, kühleres Grün und dunkleres Blau. Osten frisches Sommergrün und klares Blau. Süden goldenere Wiesen und wärmere Erde. Westen kräftigeres Türkis und wärmere Küste. Diagonalen mischen sich von selbst.
  - **Dezent:** 75 bis 85 % Grundpalette, 15 bis 25 % Region. Man soll den Unterschied eher spüren als sehen, alle Inseln gehören zur selben Welt.
  - **Unabhängig von den Regeln:** Es zählt nur die Lage der Insel auf der Karte, nie Klimamodus, Fruchtbarkeit, Erz oder andere Einstellungen zu Ressourcen. Norden ist der obere Kartenrand, wie in DD-039, in jedem Klimamodus.
  - **Insel:** Jede Insel hat eine feste, einheitliche Farbpalette mit einer winzigen eigenen Abweichung. Sie hängt nicht von Kamera oder Zoom ab und ist bei allen Spielern gleich.
  - **Meer:** Die Farbe wandert sehr sanft über die ganze Karte. Man merkt nach langer Fahrt, dass man in anderen Gewässern ist, aber es gibt keine Stelle, an der man den Übergang sieht.
  - **Ein Licht:** Sonne, Umgebungslicht, Belichtung und Nachbearbeitung sind überall gleich. Die Regionen stecken nur in den Materialien.
  - **Bleibt gleich:** Gebäude, Schiffe, Einheiten, Feldfrüchte, Erz und Spielerfarben. Brauner Boden (DD-057) bleibt überall klar erkennbar.
  - **Endgültige Stärke** nach dem Vergleich von 10, 15, 20, 25 und 30 %: 22 % an Land, 25 % im Meer (`RegionStyle.cs`).
  - Reine Darstellung ohne Einfluss auf Regeln, Spielstände oder Netzwerk.
- Begründung: Nutzer 2027-01-01: Die Welt soll wärmer, reicher und gemütlicher wirken, mit vier Referenzbildern als Richtung.
- Betrifft: GDD §25.1, `docs/art-direction/`, Feature-Matrix „Neu im Rework“
- Ersetzt: Ergänzt DD-088 und DD-117, das Meer ist blaugrün statt „freundlich blau“

### DD-166 – Flüsse kommen immer aus einem See oder vom Berg, und man sieht, wohin sie fliessen
- Datum: 2027-01-01
- Status: Gültig
- Entscheidung: Jeder Fluss entspringt in einem See mit Mindestgrösse oder an einer Bergquelle. Flüsse, die eine Insel ohne Quelle von Küste zu Küste durchqueren, gibt es nicht mehr. Man sieht dem Wasser an, in welche Richtung es fliesst.
  - **Teilen:** Ein Fluss darf sich teilen, und aus einem See dürfen mehrere Flüsse kommen. Oft hat ein See aber nur einen Abfluss.
  - **Berg, See, Meer:** Auf grossen Inseln kann ein Fluss am Berg entspringen, in einen See fliessen und von dort weiter ins Meer, wenn es passt.
  - **Insel trennen:** Ein See mit mehreren Abflüssen oder ein geteilter Fluss darf eine Insel trennen. Die Hafenseite behält mindestens die Hälfte des Baulands und das Eisen, die andere Seite mindestens 15 %. Auf gemeinsamen Startinseln bleibt das verboten (DD-018).
  - **Seen:** Mindestens 12 Kacheln, neu auch auf winzigen Inseln. Dort haben weiterhin etwa vier von zehn Inseln einen Fluss. Seen sind abwechslungsreich geformt, weder ganz rund noch ganz viereckig, und passen sich Berg und Küste an.
  - **Bauland:** Flüsse und Seen kosten nicht viel mehr Bauland als vorher, auf winzigen und kleinen Inseln wegen des Sees etwas mehr.
  - **Aussehen:** Vorbild ist das Concept Art „Flüsse & Seen im Raster“ (Ufer an den Kachelkanten, Schilf und Kies punktuell, helle Seeränder mit dunkler Mitte, Wasserfall auf einer Kachel). Es muss zum übrigen Spiel passen (DD-088).
  - **Ruhige Seen (Ergänzung 2027-01-01):** Auf Seen entstehen versetzt kleine Wellenringe und verblassen wieder. Sie sind nicht perfekt rund, bewegen sich leicht und betten sich ins Wasser ein. Am Ufer laufen kurze Wellen, die der Form des Sees folgen. Gerade Strömungslinien gibt es nur in Flüssen. Wo ein Fluss in den See mündet oder ihn verlässt, läuft die Strömung sanft aus oder beginnt sanft, passend zur Form der Öffnung: Beim Einlaufen verteilt sie sich auch nach links und rechts in den See, beim Auslaufen strömt sie von allen Feldern neben der Öffnung zusammen. Gegen das Ufer wird jede Bewegung auf dem See schwächer und löst sich vor dem Rand auf.
  - **Vorhandene Karten und Spielstände:** Four Isles wird angepasst, generierte Karten bekommen Version 7 (`proc_isles_g7_`). Ältere Spielstände lassen sich nicht mehr laden.
  - **Werte aus der Umsetzung, nicht eigens vom Nutzer festgelegt:** Etwa zwei Drittel der Seen haben einen Abfluss, drei gibt es nur auf riesigen Inseln. Zuflüsse vom Berg gibt es auf grossen und riesigen Inseln in etwa 40 % der Fälle, in denen ein Berg in der Nähe liegt.
- Begründung: Nutzer 2027-01-01: Die Flüsse wirken zu statisch, und manche gehen einfach durch die Insel.
- Betrifft: GDD §3.4, §3.6, `docs/art-direction/technical-art-guide.md`, Feature-Matrix „Flüsse“
- Ersetzt: Flüsse von Küste zu Küste (DD-017), runde Seen und kleine Inseln ohne Seen (DD-018, DD-019)

### DD-165 – Bewohner und Hunde beleben die Wohngebiete
- Datum: 2027-01-01
- Status: Gültig
- Entscheidung: Zwischen den Wohnhäusern vertreiben sich Bewohner die Zeit, ab und zu rennt ein Hund herum. Sie sehen aus wie ihre Bevölkerungsstufe und tun, was zu ihr passt, zum Beispiel herumsitzen oder Zigarre rauchen. Reine Darstellung ohne Einfluss auf Regeln, Spielstände oder Netzwerk.
  - **Menge:** dezent, etwa eine Szene pro 10 Häuser. Grössere Städte sind dadurch von selbst belebter. Es darf die Leistung im späten Spiel nicht spürbar belasten.
  - **Wer:** Männer, Frauen und Kinder aller fünf Stufen, auch bei KI-Spielern, dazu Piraten und Eingeborene mit eigenen Figuren.
  - **Tageszeit und Wetter:** morgens wenige, tagsüber und am Feierabend am meisten. Nachts ist es fast leer, vereinzelt ist jemand mit Laterne oder Pfeife unterwegs oder ein Hund streunt herum. Bei Regen und Sturm gehen fast alle heim.
  - **Überall gleich:** Alle Spieler sehen dieselben Szenen zur selben Zeit, ohne dass dafür etwas über das Netzwerk geht. Trotzdem passiert nicht immer dasselbe. Wie bei DD-153 zählen Tageszeit und Wetter der Partie, nicht die Einstellung des Spielers.
  - **Werte aus der Umsetzung, nicht eigens vom Nutzer festgelegt:** Abschnitte von 90 s Spielzeit pro Haus, am Feierabend etwa 1 Szene pro 8 Häuser, nachts ein Zehntel, bei Piraten und Eingeborenen 1 pro 4 Hütten, etwa ein Hund pro 40 Häuser. Kinder sind nur tagsüber draussen. Bei Brand, Pest, Ruine, Baustelle oder leerem Haus kommt niemand heraus.
- Begründung: Nutzer 2027-01-01: Die Wohngebiete wirken ausgestorben.
- Betrifft: GDD §25.4, `docs/art-direction/asset-production-guide.md`, Feature-Matrix „Neu im Rework“
- Ergänzt: DD-117, DD-122

### DD-164 – Zufällige Karte ist der Standard beim Erstellen eines Matches
- Datum: 2026-12-31
- Status: Gültig
- Entscheidung: Beim Erstellen eines Matches ist die zufällige generierte Karte vorausgewählt, nicht mehr die faire. Das gilt für Einzelspieler und Multiplayer-Lobby. Faire Karten bleiben wählbar. Der Klimamodus ist eine eigene Einstellung und bleibt bei Nord/Süd.
- Betrifft: GDD §3.6, Feature-Matrix „Einstellungen“
- Ergänzt: DD-016, DD-019

### DD-163 – Rehe und Wildschweine in den Wäldern
- Datum: 2026-12-31
- Status: Gültig
- Entscheidung: In den Wäldern leben Rehe und Wildschweine, selten und nur für die Atmosphäre. Reine Darstellung ohne Einfluss auf Regeln, Ertrag oder Spielstände.
  - **Menge:** etwa eine Gruppe pro 150 Waldfelder, kleine Wälder oft ganz ohne.
  - **Scheu:** Kommen Menschen näher, flieht die Gruppe in den Wald und kommt später wieder heraus.
  - **Jäger:** Ist ein Tier in der Nähe, erlegt er es sichtbar. Später zieht ein neues zu. Ohne Wild schiesst er wie bisher in den Wald. Der Ertrag der Jagdhütte hängt weiter nur vom Wald ab.
  - **Werte aus der Umsetzung, nicht eigens vom Nutzer festgelegt:** 2 bis 4 Tiere pro Gruppe, etwa 70 % Rehe. Nur in Wäldern ab 40 Feldern und 6 Felder von Gebäuden und Wegen entfernt, am Waldrand und auf Lichtungen, im Waldinneren nur, wenn kein Rand ruhig ist. Gruppen in der Nähe einer Jagdhütte leben bevorzugt in deren Revier, sonst träfe der Jäger fast nie auf Wild. Mitten in dichten Städten gibt es kein Wild. Flucht ab 4 Feldern, Rückkehr nach 40 bis 90 s. Höchstens ein Abschuss pro Gruppe in 3 Minuten, nie Jungtiere und nie die letzten zwei erwachsenen Tiere.
  - **Aussehen:** Art, Fell und Grösse folgen aus der Karte und sind bei allen Spielern gleich (wie DD-162). Wohin die Tiere laufen, bleibt auf jedem Rechner eigen.
- Betrifft: GDD §25.4, `docs/art-direction/asset-production-guide.md`, Feature-Matrix „Wild“ und „Jäger“
- Ergänzt: DD-105, DD-124

### DD-162 – Schwarze Schafe und schwarz-weisse Kühe, bei allen Spielern gleich
- Datum: 2026-12-31
- Status: Gültig
- Entscheidung: In den Herden gibt es auch schwarze Schafe und schwarz-weisse Kühe. Welche Tiere eine Farm hat, ist bei allen Spielern gleich, ohne dass dafür etwas über das Netzwerk geht. Reine Darstellung ohne Einfluss auf Regeln oder Spielstände.
  - **Gleiches Aussehen:** Fellfarbe und Grösse folgen aus der Id der Farm und dem festen Platz des Tiers in der Herde. Wer später beitritt oder einen Spielstand lädt, sieht dieselben Tiere. Wohin sie laufen, bleibt auf jedem Rechner eigen.
  - **Mischung:** etwa jedes siebte Schaf ist schwarz, gut jede dritte Kuh schwarz-weiss (schwarz mit weissen Flecken oder umgekehrt). Werte aus der Umsetzung, nicht eigens vom Nutzer festgelegt.
- Betrifft: GDD §25.4, `docs/art-direction/asset-production-guide.md`, Feature-Matrix „Weidende Tiere“
- Ergänzt: DD-091

### DD-161 – Tore stehen über Wegen, das Stadttor ist 3×2
- Datum: 2026-12-31
- Status: Gültig
- Entscheidung: Mauern trennen das Strassennetz nicht mehr. Ein Tor steht über dem Weg, und die eigene Stadt läuft hindurch.
  - **Tor auf Weg, Weg durch Tor:** Tor, Stadttor und Holztor lassen sich auf eigene Wege setzen (Feldweg, Pflaster, Platz, Kai), und Wege lassen sich durch eigene Tore ziehen. Der Weg bleibt unter dem Tor liegen, auch nach Abriss oder Zerstörung. Brücken und fremde Wege bleiben gesperrt.
  - **Wer durchkommt:** eigene Karren, Träger und Arbeiter, eigene Einheiten und Marktwagen, dazu die Einheiten und Marktwagen von Verbündeten. Für alle anderen ist das Tor eine Mauer.
  - **Geschlossenes Tor:** Es sperrt auch die eigenen Bewohner. Der Weg ist dort unterbrochen, bis das Tor wieder offen ist.
  - **Stadttor 3×2:** 3 Felder breit und 2 tief statt 2×2, mit neuem Modell. Der Weg führt genau durch die Mitte, die beiden Seiten sind massiv. Kosten und Lebenspunkte bleiben.
  - **Alte Spielstände:** Das Spiel lädt sie nicht mehr, wie nach jeder Änderung an den Spieldaten. Werkzeuge, die abweichende Spieldaten zulassen (Benchmark), machen aus jedem Stadttor mit 2×2 Feldern vier einzelne Tore, weil das neue Tor die Mauern daneben überlappen würde. Folge aus der Umsetzung, nicht eigens vom Nutzer festgelegt.
  - **Bresche:** Auch Karren und Arbeiter gehen durch die Ruine von Mauer, Tor und Palisade (DD-159). Folge aus der Umsetzung, nicht eigens vom Nutzer festgelegt.
- Betrifft: GDD §9.2, §17.6, [MilitarySystem.md](design/MilitarySystem.md), [LandNavigation.md](design/LandNavigation.md), `docs/art-direction/asset-production-guide.md`, Feature-Matrix „Militärbauten“
- Ersetzt: teilweise DD-071 (Stadttor 2×2) und DD-074 (alle Felder eines offenen Tors begehbar)

### DD-160 – Der Kai schliesst an alle Gebäude am Ufer an
- Datum: 2026-12-31
- Status: Gültig
- Entscheidung: Der Kai passt zu jedem Gebäude, neben dem er liegt. Reine Darstellung ohne Einfluss auf Regeln, Kosten oder Spielstände.
  - **Eine Linie:** Die Kaimauern von Kontor, Werften und Hafenamt stehen auf derselben Linie wie die Kaistrasse. Mauer und Randstein laufen ohne Kerbe durch.
  - **Keine Schlitze:** Der Kai schliesst seine Seite auch gegen Gebäude. Neben Fischerhütten, Piraten- und Eingeborenenhütten zeigt er dort Mauer und Randstein. Neben Gebäuden mit eigenem Steinkai läuft der Belag direkt an deren Randstein.
- Betrifft: GDD §9.2, `docs/art-direction/asset-production-guide.md`, Feature-Matrix „Anlegestelle als Weg“
- Ergänzt: DD-095, DD-159

### DD-159 – Mauerruinen sind Breschen, Holz steht auf Holz, Hafengebäude und Mauern schliessen aneinander an
- Datum: 2026-12-31
- Status: Gültig
- Entscheidung: Eine rundum ummauerte Insel bleibt eroberbar, und Bauten am Ufer sehen zusammen wie eine Hafenfront aus.
  - **Bresche:** Die Ruine von Mauer, Tor, Stadttor, Palisade und Holztor ist für alle begehbar, auch für Landungen (`ruinPassable` in `buildings.json`). Alle anderen Ruinen, auch die des Wachturms, sperren weiter.
  - **KI:** Findet sie keinen Landeplatz, schiessen ihre Kriegsschiffe ein Mauerstück nach dem anderen weg, bis der Weg zum Kontor frei ist. Ohne bewaffnetes Kriegsschiff greift sie eine solche Insel nicht an. An Land bricht sie ein feindliches Tor auf, wenn es den Weg versperrt.
  - **Mauern nur auf Befehl:** Landeinheiten greifen Mauerstücke nicht mehr von selbst an, ausser ein Feind in Sicht ist sonst nicht erreichbar. Sonst liefen gelandete Truppen der Mauer entlang um die Insel, statt durch die Bresche zu gehen. Folge aus der Umsetzung, nicht eigens vom Nutzer festgelegt.
  - **Holz auf Holz:** Palisade und Holztor stehen am Ufer auf Holzpfählen statt auf einem gemauerten Sockel, auch in der Bauvorschau.
  - **Keine Lücken am Hafen:** Mauern, Tore und Türme schliessen dicht an Kontor, Fischerhütte, Werften und Hafenamt an. Die Fischerhütte füllt dafür ihre Kachel: ein schmales Haus auf einer Kaimauer, in der eine Treppe zum Steg am Wasser führt.
- Betrifft: GDD §17.6, [MilitarySystem.md](design/MilitarySystem.md), [LandNavigation.md](design/LandNavigation.md), `docs/art-direction/asset-production-guide.md`, Feature-Matrix „Militärbauten“
- Ersetzt: teilweise DD-074 (alle Ruinen sperren), DD-154 (Mauern als automatisches Ziel) und DD-158 (gemauerter Sockel auch unter Holz)

### DD-158 – Mauern und Türme bis ans Ufer, höhere Mauern, Türme als Teil der Mauer
- Datum: 2026-12-31
- Status: Gültig
- Entscheidung: Mauern und Türme sind dafür da, wirklich jeden letzten Bauplatz einer Insel zu nutzen.
  - **Am Inselrand baubar:** Mauer, Tor, Stadttor, Palisade, Holztor und Wachturm dürfen auch auf Strandkacheln stehen (`beachAllowed` in `buildings.json`). Alle anderen Gebäude ausser Küstengebäuden bleiben vom Strand ausgeschlossen. Kosten, Grösse und Lebenspunkte ändern sich nicht.
  - **Nichts schwebt:** Was am Rand steht, bekommt darunter einen gemauerten Sockel bis zum Meeresgrund, im selben Stil wie der Steinkai. Das gilt auch an Fluss- und Seeufern und schon in der Bauvorschau.
  - **Höher:** Der Wehrgang der Mauer liegt auf 1,0 statt 0,6 Feldern, etwa auf Traufhöhe eines Siedlerhauses. Tore, Palisaden und Türme wachsen mit.
  - **Türme gehören zur Mauer:** Der Wachturm steht auf einer Bastion, die seine 2×2 Felder füllt und Wehrgang, Gesims und Zinnen der Mauer weiterführt. Eine Mauer kann an jeder Seite und auf jedem der Felder anschliessen.
- Betrifft: GDD §10.1, §17.6, [MilitarySystem.md](design/MilitarySystem.md), `docs/art-direction/asset-production-guide.md`, Feature-Matrix „Militärbauten“
- Ersetzt: teilweise DD-015 (Strand nur für Küstengebäude und Kai)

### DD-157 – Sichtbare Einschläge und sichtbarer Schiffsschaden
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Einschläge von Kanonenkugeln bekommen eigene Effekte im Grafikstil der Welt, und Schiffe sehen nach und nach so beschädigt aus, wie sie sind. Reine Darstellung ohne Einfluss auf Regeln, Spielstände oder Netzwerk.
  - **Einschläge:** Schiff mit Blitz, Holzsplittern und dunklem Rauch, Wasser mit Fontäne und Schaumring, Gebäude mit Steinbrocken und Staub (Holzbauten mit Splittern), Boden mit Erdklumpen. Getroffene Schiffe schwanken kurz.
  - **Schaden am Schiff geht bis zum Brand:** zuerst Russflecken, unter 75 % Leben Löcher im Rumpf und in den Segeln, unter 50 % zerfetzte Segel und Rauch, unter 25 % Flammen, dunkler Rauch und leichte Schlagseite. Nach der Reparatur sieht das Schiff wieder aus wie neu.
- Betrifft: GDD §17.4, [ships.md](art-direction/ships.md), Feature-Matrix „Neu im Rework“
- Ergänzt: DD-088, DD-126, DD-156

### DD-156 – Kanonenkugeln machen Schaden beim Einschlag
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Der Schaden fällt nicht mehr beim Abfeuern, sondern dort, wo die Kugel einschlägt. Das gilt für Kanoniere, Schiffe und alle Türme. Musketen und Nahkampf treffen weiter sofort.
  - **Vorhalten:** Bewegt sich das Ziel, zielt der Schütze dorthin, wo es bei gleicher Richtung und gleichem Tempo sein wird.
  - **Verfehlen:** Wer nach dem Schuss abdreht oder anhält, entgeht dem Volltreffer. Die Kugel fliegt rund 10 Felder pro Sekunde.
  - **Flächenschaden:** In der Mitte voll, nach aussen immer weniger, am Rand bei 0,5 Feldern noch 15 %. Er trifft nur Feinde. So sind Kanoniere gegen dichte Blöcke etwa so stark wie gleich teure Musketiere, gegen lockere Truppen schwächer.
  - **Schiffssalven:** Jede der 1 bis 4 Kugeln macht ihren Anteil am Schaden und schlägt leicht gestreut ein. Schiffe werden an ihrem ganzen Rumpf getroffen.
  - **Gebäude** nehmen nur beim direkten Treffer Schaden, damit Mauern nicht schneller fallen.
  - Feindschaft zählt beim Einschlag: Nach Friedensschluss oder weisser Flagge richtet eine fliegende Kugel nichts mehr an.
- Betrifft: GDD §17.4, §17.5, §17.6, [MilitarySystem.md](design/MilitarySystem.md), Feature-Matrix „Seekampf“, „Landeinheiten“, „Militärbauten“
- Ergänzt: DD-065, DD-071, DD-076

### DD-155 – Kriegsschiffe kämpfen von selbst, Haltungen für Schiffe
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Schiffe bekommen das Kampfverhalten der Landeinheiten (DD-154), angepasst an die See.
  - **Verfolgen:** Untätige Kriegsschiffe mit Kanonen greifen feindliche Schiffe in Sicht (12 Felder) an, nehmen danach das nächste Ziel und helfen beschossenen eigenen Schiffen in der Nähe.
  - **Haltungen:** Kriegsschiffe haben alle vier und starten auf „Defensive“: höchstens 16 Felder vom Posten, danach zurück. Bewaffnete Handelsschiffe haben nur „Stand ground“ (Standard) und „No attack“.
  - **Nie von selbst verfolgen:** Handelsschiffe, Truppentransporter, Schiffe auf einer Handelsroute, angelegte Schiffe und Schiffe mit Truppen an Bord. Sie feuern in Reichweite.
  - **Patrouille und neue Angriffsbewegung:** Das Schiff kämpft unterwegs und fährt danach weiter. Bei „Bewegen“ feuert es im Vorbeifahren wie bisher.
  - **Türme und Landeinheiten** steuert kein Schiff von selbst an, es beschiesst sie nur in Reichweite.
  - Piraten und Freie Händler behalten ihre eigene Logik.
- Begründung: Schiffe waren zu passiv. „Defensive“ als Standard, damit niemand Hafenwachen weglockt oder vor Türme zieht.
- Betrifft: GDD §17.4, [MilitarySystem.md](design/MilitarySystem.md), Feature-Matrix „Steuerung“ (Schiffe)
- Ergänzt: DD-065

### DD-154 – Kampfverhalten der Landeinheiten wie in Age of Empires 2
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Einheiten kämpfen weiter, solange Feinde in Sicht sind, und laufen nach einem Kill nicht mehr zurück.
  - **Sofort weiter:** Fällt das Ziel, nimmt die Einheit sofort das nächste. Ohne Feind in Sicht bleibt sie stehen oder führt ihren Befehl fort.
  - **Vier Haltungen:** „Aggressive“ (Standard) verfolgt in Sichtweite. „Defensive“ verfolgt höchstens 8 Felder und kehrt nach dem Kampf zurück. „Stand ground“ kämpft nur in Reichweite. „No attack“ greift nur auf Befehl an. Die Haltung bleibt auch nach neuen Befehlen bestehen.
  - **Zielwahl:** Nahkämpfer verteilen sich auf die Gegner, eine verfolgende Einheit schwenkt auf nähere Ziele um. Unerreichbare Ziele lässt sie eine Weile aus.
  - **Gegenwehr:** Beschossene Einheiten und ihre Kameraden in der Nähe gehen gegen den Schützen vor, auch wenn er ausser Sicht steht.
  - Eingeborenen-Krieger stehen auf „Defensive“ und bleiben bei ihrem Dorf.
- Begründung: Kämpfe fühlten sich schlecht an, weil Einheiten nach einem Kill wegliefen.
- Betrifft: GDD §17.5, [MilitarySystem.md](design/MilitarySystem.md), Feature-Matrix „Landeinheiten“
- Ersetzt: aus DD-071 die Rückkehr nach 8 Feldern im Leerlauf (gilt nur noch für „Defensive“)

### DD-153 – Fischerboote bleiben bei Nacht und Sturm am Steg
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Bei Nacht und bei Sturm fahren die Fischerboote nicht hinaus. Das Boot liegt am Steg, der Fischer angelt vom Ufer aus.
  - **Nacht** ist von 20:30 bis 5:30 Uhr. **Sturm** zählt vom Aufziehen bis zum Abklingen. Bei Regen und Nebel fahren die Boote hinaus.
  - **Vorausschauend:** Der Fischer fährt nur hinaus, wenn der ganze Produktionszyklus ohne Nacht und Sturm bleibt. Kein Boot kehrt mitten in der Fahrt um.
  - **Überall gleich:** Es zählen Tageszeit und Wetter der Partie. Wer die Anzeige in den Einstellungen abschaltet, sieht die Boote trotzdem am Steg liegen, damit alle Spieler dasselbe sehen.
  - Gilt für die Boote aller Fraktionen. Reine Darstellung, der Ertrag bleibt gleich.
- Betrifft: GDD §25.4, Feature-Matrix „Fisch“, „Tag/Nacht-Zyklus und Wetter“, „Arbeiter bei der Arbeit“
- Ergänzt: DD-151, DD-117

### DD-152 – Infanterie und Kavallerie kämpfen mit dem Schwert
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Infanterie und Kavallerie tragen und führen sichtbar ein Schwert. Die Infanterie hat keinen Schild mehr, der Kavallerie fehlen Lanze und Wimpel.
  - **Eingeborene:** Ihre Krieger behalten Speer und Schild.
  - **Laufen:** Alle Landeinheiten bewegen sich geerdet. Beine, Hufe und Räder folgen der gelaufenen Strecke, der Standfuss bleibt am Boden und niemand hüpft mehr beim Gehen.
  - **Kämpfen:** Jede Einheit hat eine eigene Bewegung, der Treffer fällt mit dem Schaden zusammen.
  - **Deko:** Waffenständer an Burgen und Schwertschmiede zeigen Schwerter und ein Tuch in Spielerfarbe. Übungspuppen haben keinen Schild, Soldaten an Deck tragen Schwerter.
  - Arbeiter, Karren und Tiere bleiben, wie sie sind. Reine Darstellung ohne Wirkung auf Werte und Regeln.
- Begründung: Der Schild passt nicht zu Anno 1602, und im Spiel werden Schwerter produziert.
- Betrifft: GDD §17.2, [MilitarySystem.md](design/MilitarySystem.md), Feature-Matrix „Landeinheiten“

### DD-151 – Fischerboote und Fischer ohne Gleichtakt
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Bei etwa zwei Dritteln der Fischerhütten rudert der Fischer mit einem kleinen Boot hinaus, solange die Hütte produziert. Draussen fischt er mit der Angel. Bei den übrigen angelt er weiterhin am Ufer.
  - **Fraktionen:** Das gilt auch für die Fischerkate der Piraten und die Fischerhütte der Eingeborenen. Spieler und KI haben ein Ruderboot, Piraten ein dunkles, geteertes Boot, Eingeborene ein Kanu.
  - **Kein Gleichtakt:** Abfahrt, Route, Fangplätze, Zahl und Länge der Würfe und der Fang sind je Hütte und Zyklus verschieden, am Ufer wie im Boot.
  - **Überall gleich:** Alle Clients sehen dasselbe. Der Ablauf folgt nur aus Gebäude, Produktionsstand und Karte und braucht keinen Netzwerkverkehr.
  - **Ohne Produktion** liegt das Boot leer am Steg. Ist kein freies Wasser da, angelt der Fischer am Ufer.
  - Reine Darstellung ohne Wirkung auf die Regeln.
- Betrifft: GDD §25.4, Feature-Matrix „Fisch“, „Arbeiter bei der Arbeit“
- Ergänzt: DD-124 (der Fischer angelte immer auf dem Steg)

### DD-150 – Plätze so schnell wie Pflaster
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Plätze I–III sind genauso schnell wie die Pflasterstraße (1,5-mal so schnell wie ein Feldweg, vorher 2-mal). Der Vorteil der Plätze ist ihr Aussehen. Kosten und Freischaltung bleiben. Die Steinbrücke unter einem Platz hat dasselbe Tempo.
- Betrifft: GDD §9.2, Feature-Matrix „Pflasterstraßen“, „Zierobjekte und Plätze“
- Ersetzt: das Tempo der Plätze (2-mal) aus DD-058 und DD-093

### DD-149 – Straßen und Plätze sind Teil des Bodens
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Pflasterstraßen, Plätze und der Boden des Marktplatzes gehören sichtbar zur Landschaft und liegen nicht wie eine Platte darauf. Der große Marktplatz bekommt einen abwechslungsreichen Boden, die drei Plätze schönere, klar verschiedene Muster.
  - **Umsetzung:** Alle Beläge malt der Gelände-Shader. Pflaster endet Stein für Stein in Erde und Gras, Plätze haben Randsteine und runde Ecken zum offenen Land. Platz I: kleine Steine in Bögen, Platz II: große helle Platten in gemischten Größen, Platz III: Ziegel im Fischgrät mit hellen Steinbändern und Sternen. Marktplatz: großer Stern und Steinringe um den Brunnen. Reine Darstellung, Kosten und Tempo bleiben wie in DD-058.
- Begründung: Nutzer 2026-12-30: Straßen und Plätze wirken wie auf den Boden gelegt, der Marktplatzboden ist für seine Größe zu langweilig und die Plätze sind nicht hübsch.
- Betrifft: GDD §9.2, `docs/art-direction/technical-art-guide.md`, Feature-Matrix „Pflasterstraßen“
- Ergänzt: DD-058, DD-088

### DD-148 – Fensterlichter folgen der Nacht
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Nachts leuchtet nur ein Teil der Fenster. Am Abend sind es am meisten, je tiefer die Nacht, desto weniger. Kurz vor Tagesanbruch gehen wieder ein paar Lichter an, deutlich weniger als am Abend. Alle Mitspieler sehen dieselben hellen Fenster, ohne dass dafür etwas übertragen wird.
  - **Umsetzung:** Uhrzeit aus dem Simulations-Tick, Zufallswert pro Fenster aus dem Standort des Gebäudes. Höchstwert am Abend rund 70 %, tief in der Nacht rund 10 %, vor Tagesanbruch gut 25 %. Morgens stehen andere auf, als abends lange wach waren. Dunkles Wetter schaltet Fenster nur bei Tag ein. Laternen und Lichtinseln bleiben unverändert.
- Begründung: Nutzer 2026-12-30: Es ist realistischer, wenn nicht in jedem Raum Licht brennt. Vor dem Morgen stehen wenige Leute auf, die meisten erst bei Tag.
- Betrifft: GDD §25.1, `docs/art-direction/technical-art-guide.md`, Feature-Matrix „Tag/Nacht-Zyklus und Wetter“
- Ergänzt: DD-117

### DD-147 – Black Pearl als Piratenname
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Piratenschiffe können bei der zufälligen Namensvergabe „Black Pearl“ heißen.
- Betrifft: GDD §26.7
- Ergänzt: DD-146

### DD-146 – Schiffsnamen aus zwei Wörtern
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Jedes neue Schiff erhält automatisch einen zur Epoche passenden Namen aus zwei Wörtern. Handelsschiffe, Kriegsschiffe, Truppentransporter, freie Händler und Piraten haben jeweils eigene Namenslisten.
- Betrifft: GDD §26.7
- Ergänzt: DD-064. Eigene Namen bleiben frei wählbar.

### DD-145 – Dauerhafte Gebäudefreischaltung
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Erreicht ein Spieler die Bevölkerungsschwelle für ein Gebäude, darf er es und seine zugehörigen Felder für den Rest der Partie auf allen eigenen Inseln bauen. Auswanderung, Abstieg und Inselverlust ändern daran nichts.
- Betrifft: GDD §5.8, DD-046, DD-121
- Ergänzt: Andere Bauvoraussetzungen und die Schwellen für Straßen, Einheiten, Schiffe und Kontorausbau bleiben unverändert.

### DD-144 – Papierrolle beim Öffnen der großen Karte
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Beim Öffnen der großen Karte mit M erklingt einmal Hörprobe 2 aus Runde 5 (`ui/map_open.ogg`). Die Lautstärke ist auf die übrigen Oberflächentöne abgestimmt. Beim Schließen bleibt die Karte stumm.
- Grund: Das Rollen soll mit einem hellen Papierrascheln und einem leisen Luftzug hörbar sein, ohne den harten Einschlag der früheren Papierprobe.
- Betrifft: GDD §26, §27.5, DD-135
- Ergänzt: Für diesen Kartenton werden eigens erzeugte Klänge verwendet. Die übrigen Aufnahmen bleiben CC0.

### DD-143 – Kirche und Hochschule ersetzen kleinere Gebäude
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Wie in [Anno 1602](https://www.mogelpower.de/cheats/loesung.php?id=17144) erfüllt die Kirche auch den Bedarf an einer Kapelle und die Hochschule auch den Bedarf an einer Schule. Das gilt jeweils für die versorgten Häuser. Die Kathedrale ersetzt weiterhin Kirche und Kapelle.
- Betrifft: GDD §5.5, §11.8, §11.12
- Ersetzt: die bisher getrennte Versorgung durch Kirche und Kapelle sowie Hochschule und Schule

### DD-142 – Leiserer Auswahlton
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Beim Auswählen von Gebäuden, Schiffen und Truppen erklingt der bisherige Buchton mit weicherem Anschlag (Runde 2, Hörprobe 1) etwas leiser als der Bauton.
- Grund: Spieler wählen wesentlich häufiger aus, als sie bauen.
- Betrifft: GDD §27.5, DD-135, DD-141
- Ersetzt: den bisherigen Auswahlton

### DD-141 – Warnsignal und Bauton
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Warnungen erhalten einen kurzen, weichen Impuls (`ui/warning`, Hörprobe 01). Beim Platzieren und Ausbauen von Gebäuden erklingt ein gedämpftes Holzklopfen (`ui/place`, Hörprobe 04).
- Betrifft: GDD §27.5, DD-135
- Ersetzt: den bisherigen Trommelwirbel und den einzelnen Holzschlag

### DD-140 – Ruhigere Vögel und Möwen an der Küste
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Die Vogel-Schleife der Umgebung bleibt. Der laute einzelne Vogelruf darin wird etwas leiser und wiederholt sich seltener. An der Küste, wo die kreisenden Möwen zu sehen sind, kommen bei Tag und trockenem Wetter Möwengeräusche dazu. Sie treten zurück, wenn die Kamera landeinwärts oder weit herauszoomt, und verstummen nachts und im Sturm.
- Begründung: Nutzer 2026-12-30: Der laute Einzelvogel in der Vogelschleife wiederholt sich zu oft; an der Küste über den kreisenden Möwen sollen Möwen zu hören sein.
- Betrifft: GDD §27.1, §27.5, DD-135, DD-137
- Ersetzt: —

### DD-139 – Audio-Debugfenster F9
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: In einer Dev-Partie öffnet F9 ein eigenes Audio-Debugfenster, getrennt vom F8-Panel. Es zeigt laufende Musik, Umgebungsschichten, Weltschleifen und Busse, protokolliert One-Shots mit Ablehnungsgrund und lässt jeden Sound unter einem stabilen Namen wie `ambience/harbour` oder `ui/click_2` kopieren, isoliert abspielen oder zur normalen Spielmischung zurückkehren. Die Simulation bleibt unberührt. Debug-Stummschaltung schreibt keine Einstellungen. Headless- und Smoke-Läufe bleiben stumm und öffnen das Fenster nicht.
- Betrifft: GDD §28.14
- Ersetzt: —

### DD-138 – Keine Pfeifmelodie in der Hafenumgebung
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Die Hafenumgebung enthält keine gepfiffene Melodie. Die bisherige Hafenaufnahme wird durch eine Hafenschleife ohne dieses Pfeifen ersetzt. Die Vogel-Schleife bleibt.
- Begründung: Nutzer 2026-12-30: Im Kandidaten `harbour-pfeifen-kandidat` war das gemeinte Pfeifen mit der schiefen Melodie.
- Betrifft: GDD §27.1, §27.5, DD-135
- Ersetzt: —

### DD-137 – Vogel-Schleife bleibt in der Umgebung
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Die Vogel-Schleife der Umgebung bleibt. Der störende Ton ist ein anderes, spezifisches Pfeifen mit schiefer Melodie und wird erst entfernt, nachdem der Nutzer den Kandidaten gehört und bestätigt hat.
- Begründung: Nutzer 2026-12-30: Die Vogelgeräusche waren schön; die falschen Pfiffe waren entfernt worden.
- Betrifft: GDD §27.1, §27.5, DD-135
- Ersetzt: DD-136

### DD-136 – Keine Vogel-Pfeife in der Umgebung
- Datum: 2026-12-30
- Status: Superseded by DD-137
- Entscheidung: Die eigene Vogel-Schleife der Umgebung wird nicht verwendet. Sie klingt wie ein wiederholtes Pfeifen und stört.
- Begründung: Nutzer 2026-12-30: Der Umgebungston, der wie jemand wirkt der pfeift, soll nicht verwendet werden.
- Betrifft: GDD §27.1, §27.5, DD-135
- Ersetzt: den Vogel-Teil von DD-135

### DD-135 – Ton und Musik
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Das Spiel bekommt Musik, Umgebungsgeräusche, Geräusche der Welt und der Oberfläche aus CC0-Aufnahmen, keine Originaldateien aus Anno 1602.
  - **Musik:** ruhige Stücke mit historischem Charakter, im Spiel mit 1 bis 3 Minuten Pause dazwischen.
  - **Umgebung:** Meer, Wind, Vögel, Wald, Hafen und Stadt je nach Kameraausschnitt, nachts Grillen, dazu Regen, Sturm und Donner.
  - **Welt:** laufende Betriebe, Arbeitshiebe, Tiere, Schiffe, Kampf und Signale für Meldungen. Beim Herauszoomen treten Einzelgeräusche zurück, in der Pause verstummt die Arbeit, das Spieltempo ändert die Tonhöhe nicht.
  - **Einstellungen:** Regler für Gesamt, Musik, Umgebung, Effekte und Oberfläche sowie „Im Hintergrund stumm“.
- Betrifft: GDD §27, Feature-Matrix „Neu im Rework“

### DD-134 – Weitere Siegbedingungen
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Neben Endlosspiel (Standard) und Wirtschafts-Skirmish gibt es fünf weitere Siegbedingungen. Die Zielwerte sind Startwerte in `victory_conditions.json`.
  - **Bevölkerung:** 1.000 Bewohner (100 bis 20.000). **Aristokraten:** 500 (40 bis 5.000). **Vermögen:** 100.000 Taler (20.000 bis 1.000.000), immer über dem Startgeld. **Punktzahl:** 20.000 Punkte (1.000 bis 200.000).
  - **Militär:** Alle Gegner sind besiegt. Wer einmal eine Siedlung hatte und keine mehr besitzt, scheidet aus. Nicht im Friedensmodus und nur mit mindestens zwei Seiten.
  - **Teams:** Gewinnt ein Spieler, gewinnt sein Lobby-Team mit. Zielwerte gelten pro Spieler.
  - **KI:** spielt auf das Ziel hin. Im Militärmodus erklärt sie ab Mittel nach 45 Spielminuten Krieg.
  - **Oberfläche:** Auswahl in der Lobby, Zielkarte für jede Bedingung, Warnung bei 75 % und 90 % eines Gegners.
- Betrifft: GDD §20.2, §20.7, §20.8, Feature-Matrix §1 und „Neu im Rework“
- Ersetzt: DD-053 nur in der Aussage, dass Punkte den Sieg nie beeinflussen

### DD-133 – Vier KI-Schwierigkeitsstufen und KI-Angriffe
- Datum: 2026-12-30
- Status: Gültig
- Entscheidung: Leicht, Mittel, Schwer und Unschlagbar sind spielbar. Alle nutzen dieselbe KI und dieselben Befehle wie Menschen, ohne versteckte Boni. Die Werte stehen in `ai_difficulties.json`.
  - **Leicht:** entscheidet alle 20 s, ein Bau gleichzeitig, höchstens Bürger, höchstens zwei Produktionsinseln, keine zweite Stadt, keine Ultimaten und keine Angriffe.
  - **Mittel:** Wirtschaft unverändert. Im Krieg greift sie nach 5 Minuten mit 6 Einheiten an.
  - **Schwer:** alle 6 s, drei Bauten, frühere Expansion, ein zusätzliches Handelsschiff, stehende Armee, ein Kriegsschiff, Krieg bei Landmangel.
  - **Unschlagbar:** alle 4 s, vier Bauten, größere Armee, angepasster Einheitenmix, zwei Kriegsschiffe.
  - **Angriff:** Die KI sammelt eine Truppe, bringt sie bei Bedarf mit einem Truppentransporter hin, zerstört blockierende Türme und Burgen und nimmt das Kontor ein. Bei Verlusten, nach 6 Minuten oder bei Frieden zieht sie sich zurück. Der Angegriffene wird gewarnt.
  - Die Verteidigung aus DD-075 bleibt bestehen.
- Betrifft: GDD §17, §21, docs/design/MilitarySystem.md, Feature-Matrix §1, §11, §12
- Ersetzt: DD-075

### DD-132 – Bauvorschläge des Guides bleiben stehen
- Datum: 2026-12-26
- Status: Gültig
- Entscheidung: Ein Bauvorschlag des Guides bleibt an seinem Ort, bis er gebaut oder verbaut ist. Danach zeigt der Guide zuerst die fehlende Strasse und nicht gleich das nächste Gebäude.
  - **Nach dem Bauen:** Das Gebäude bleibt in der Hand. Markiert ist nur noch die Strasse, falls eine fehlt, und der Pfeil zeigt auf den Strassen-Knopf.
  - **Neuer Platz:** Erst wenn die Strasse steht und der Guide noch ein Gebäude dieser Art verlangt, oder wenn der Spieler es selbst neu wählt.
  - **Angefangene Strasse:** Die restlichen Felder bleiben markiert. Der Weg ändert sich nur, wenn ein Feld verbaut ist oder die eigene Strasse des Spielers schneller ans Ziel führt.
  - **Häuser:** Der Guide zeigt bis zu 4 feste Plätze. Stehen alle, folgt ihre Strasse, erst danach die nächste Gruppe.
- Begründung: Nach jedem Bauen kam sofort ein neuer Vorschlag an einem anderen Ort. Das wirkte, als solle man viele Holzfäller bauen, obwohl die Strasse an der Reihe war.
- Betrifft: GDD §26.14, Feature-Matrix „Neu im Rework“
- Ergänzt: DD-130

### DD-131 – UI im Spiel mit F10 ausblenden
- Datum: 2026-12-25
- Status: Gültig
- Entscheidung: F10 blendet im Spiel die ganze Oberfläche aus und wieder ein.
  - **Hinweis:** Bewegt man die Maus, zeigt ein kleiner Hinweis in der Ecke unten rechts, mit welcher Taste das UI zurückkommt. Danach verschwindet er von selbst.
  - **Welt:** Auch Gebietsgrenzen, Piratenreviere, Auswahl, Lebensbalken, Raster und Bauvorschau verschwinden. Beim Einblenden ist alles wie vorher.
  - **Steuerung:** Solange das UI weg ist, gehen nur Kamera und Tempo. Klicks und andere Tasten tun nichts, damit niemand unsichtbar baut, abreisst oder Befehle gibt. Esc blendet das UI ebenfalls ein.
  - **Von selbst zurück:** Das UI kommt wieder, wenn der Spieler etwas entscheiden oder wissen muss: Ergebnis der Partie, Verbindungsabbruch, Warten auf Spieler, Dialoge. Normale Meldungen stehen danach im Ereignisfenster.
- Betrifft: GDD §26.2, §26.11, Feature-Matrix „Neu im Rework“

### DD-130 – Guide mit Bauvorschlägen bis zum ersten Bürgerhaus
- Datum: 2026-12-25
- Status: Gültig
- Entscheidung: Der Einsteiger-Guide (DD-118) geht nach dem ersten Siedlerhaus weiter, bis ein Siedlerhaus zum Bürgerhaus aufgestiegen ist, und zeigt beim Bauen, wo ein Gebäude gut steht.
  - **Bauvorschlag:** Solange der Guide läuft, zeigt jedes gewählte Gebäude einen Platz, an dem es funktioniert und seinen vollen Nutzen hat, samt Strasse zum Kontor. Das Strassen-Werkzeug zeigt die Strecke für ein Gebäude ohne Anschluss. Der Vorschlag ist reine Anzeige, der Spieler baut selbst.
  - **Zweiter Teil:** Stoff, Kapelle, 15 Siedler, Feuerwache, Ziegel, mehr Bauland, 50 Siedler, Taverne, Inseln erkunden, Kolonie gründen, Alkohol und Tabak oder Gewürze, Handelsroute, Schule mit 100 Siedlern, Aufstieg zum Bürgerhaus.
  - **Geld:** Der Guide verlangt ein Gebäude erst, wenn die Steuern es tragen und eine Reserve bleibt. Sonst kommt zuerst eine Aufgabe, die Geld bringt. Wer ihm folgt, landet nicht im Minus.
  - **Bauland:** Wird der Platz knapp, verlangt der Guide in jedem Schritt zuerst einen weiteren Marktplatz.
  - **Erkunden:** Der Guide schickt das Schiff zur nächsten unbekannten Insel und verrät nicht, was dort wächst.
- Begründung: Im Playtest baute ein neuer Spieler so, dass keine Strasse zum Kontor möglich war, und war frustriert. Neue Spieler sollen auch lernen, wie man die Bedürfnisse der Siedler über andere Inseln und Handelsrouten erfüllt.
- Betrifft: GDD §26.14, Feature-Matrix §1
- Ersetzt: Ende des Guides aus DD-118 (erstes Siedlerhaus)

### DD-129 – Löschkarren fährt von Haus zu Haus und löscht 5 Sekunden
- Datum: 2026-12-25
- Status: Gültig
- Entscheidung: Brennen mehrere Gebäude, fährt der Löschkarren von einem direkt zum nächsten und erst heim, wenn kein Brand mehr offen ist.
  - **Nächster Brand:** der nächste zum Karren in der Reichweite seiner Wache, zu dem noch kein anderer Karren fährt. Auch auf dem Heimweg nimmt er einen neuen Brand an.
  - **Löschdauer:** 5 Sekunden pro Gebäude. Solange gelöscht wird, hält das Feuer an: Es springt nicht über und das Gebäude brennt nicht ab.
  - **Sichtbar:** Der Karren dreht sich zum Haus, der Feuerwehrmann pumpt, und ein kleiner Wasserstrahl trifft das Feuer.
- Begründung: Es ist sinnvoller, von Haus zu Haus zu gehen, als nach jedem Brand zur Wache zurückzufahren.
- Betrifft: GDD §19.1, Feature-Matrix „Feuer“
- Ersetzt: Rückfahrt nach jedem Brand und sofortiges Löschen bei Ankunft aus DD-049

### DD-128 – Ruhende Schiffe liegen sichtbar im Wasser
- Datum: 2026-12-25
- Status: Gültig
- Entscheidung: Ein stehendes Schiff bekommt einen sanften Wassereffekt: einen dunklen Wasserrand am Rumpf, einen dünnen, unterbrochenen Schaumsaum und schwache Wellenringe, die im Takt des Schaukelns nach außen laufen.
  - **In Fahrt:** Schaumsaum und Ringe gehen weich ins Kielwasser über. Nur der dunkle Rand bleibt.
  - **Beim Losfahren (Ergänzung 2026-12-25):** Saum und Ringe drehen und fahren nicht mit. Sie bleiben im Wasser liegen, wo sie entstanden sind, und lösen sich dort auf.
  - **Wetter (Ergänzung 2026-12-25):** Der Effekt passt sich dem Wetter an. Bei wenig Wind sind die Ringe weit und klar, bei Regen schwächer. Im Sturm gibt es keine Ringe, dafür schlägt die Dünung als Schaum an die Luvseite und in Lee ziehen Schaumstreifen weg.
  - **Umfang:** Reine Darstellung für alle Schiffstypen, ohne Einfluss auf Regeln, Spielstände oder Netzwerk.
- Begründung: Das Schiff soll sich visuell stärker mit dem Meer verbunden anfühlen.
- Betrifft: GDD §25.5, `docs/art-direction/ships.md`, Feature-Matrix „Neu im Rework“

### DD-127 – Baumenü zeigt den Fortschritt der Freischaltung
- Datum: 2026-12-25
- Status: Gültig
- Entscheidung: Gesperrte Karten im Baumenü zeigen ohne Hovern, wie weit man ist: Icon der Bevölkerungsstufe und „42 / 75“, dazu ein Schloss in der Ecke des Bildfelds. Der Tooltip zeigt den Stand ausführlich mit einem Balken statt mit einem Satz.
  - **Denkmal:** Zuerst zählen die zufriedenen Bürger, danach zeigt der Balken die gehaltenen Minuten. Auf der Karte steht dann die Restzeit.
  - **Ohne messbaren Fortschritt** (Triumphbogen, Limit erreicht) bleiben kurzer Text und Satz.
- Begründung: Man soll den eigenen Stand sehen, ohne jede Karte einzeln zu hovern. Ein Balken ist ansprechender als ein Satz.
- Betrifft: GDD §26.3, `docs/ui-design/README.md` (H02), Feature-Matrix „Freischaltung“
- Ersetzt: die reine Bedingung auf gesperrten Karten („75 Settlers“) aus DD-086

### DD-126 – Sieben eigenständige Schiffe, sichtbare Ladung für alle
- Datum: 2026-12-25
- Status: Gültig
- Entscheidung: Alle sieben Schiffstypen bekommen ein eigenes Modell nach der Konzepttafel, im Grafikstil der übrigen Welt (DD-088). Jedes ist schon am Umriss zu erkennen, größere Schiffe wirken deutlich mächtiger. Werte, Kosten und Regeln der Schiffe bleiben unverändert.
  - **Besitzerfarbe:** Handelsschiffe haben cremefarbene Segel, einen farbigen Plankengang, Wimpel und ein schmales Band oben am Großsegel. Kriegsschiffe tragen ein breites, schräges Band. Der Rumpf bleibt Holz.
  - **Piraten:** Dunkle Segel, Totenkopf und rote Wimpel, gleich für alle Crews. Nur die kleine Heckflagge zeigt die Farbe der Crew.
  - **Sichtbare Decks:** Ladung (leer, teilweise, voll), montierte Kanonen und Truppen an Bord sind am Schiff zu sehen, und zwar für alle Spieler. Wer hinschaut, erkennt also einen beladenen Frachter oder eine anrückende Invasion. Das Schiffsfenster zeigt bei fremden Schiffen weiterhin keine Einzelheiten zu Waren und Truppen.
  - **Gefecht:** Kugeln verlassen die Kanonen der zugewandten Seite mit einer Rauchwolke. Ein versenktes Schiff neigt sich und geht in rund 3 Sekunden unter. Reine Darstellung.
- Begründung: Die Schiffe sahen einander zu ähnlich. Jedes Schiff soll Persönlichkeit und Zweck zeigen, und der Weg vom kleinsten Händler zum größten Kriegsschiff soll sich lohnend anfühlen.
- Betrifft: GDD §13.2, §13.7, §25.5, `docs/art-direction/`, Feature-Matrix „Neu im Rework“
- Ersetzt: die bisherigen Schiffsmodelle mit gestreiften Großsegeln aus DD-088

### DD-125 – Freie Händler fahren mit etwas Zufall
- Datum: 2026-12-25
- Status: Gültig
- Entscheidung: Die Freier-Händler-Schiffe laufen die Kontore nicht mehr reihum an, sondern mit etwas Zufall. So verteilen sie sich über die Karte, statt im Konvoi zu fahren.
  - **Angebote zuerst:** Kontore mit passendem Angebot haben weiter Vorrang (DD-066). Unter mehreren entscheidet der Zufall. Ein Kontor, das schon ein anderer Freier Händler anfährt oder bedient, fällt dabei weg.
  - **Ohne Angebot:** Zufällige Wahl unter den erreichbaren Kontoren. Nahe Kontore und solche, bei denen lange kein Freier Händler war, sind wahrscheinlicher. Kontore, die schon einer ansteuert, sind achtmal unwahrscheinlicher. Zum zuletzt besuchten Kontor geht es nur, wenn es kein anderes gibt.
  - **Zeiten:** 4–9 s am Kontor, 8–20 s Pause ohne Ziel, erste Abfahrt 0–15 s nach Spielstart.
  - **Kurs:** Fahrten ohne Angebot ab 40 Feldern führen in einem leichten Bogen über offenes Wasser (8–20 % der Strecke seitlich versetzt). Zu Angeboten fahren die Schiffe direkt.
  - **Umsetzung:** Eigener gesäter Zufallsstrom (`TraderRng`), damit Mehrspieler und Spielstände gleich weiterlaufen. Preise und Mengen ändern sich nicht.
- Begründung: Die Schiffe fuhren starr in einer Linie hintereinander her. Es soll natürlicher aussehen und sich natürlicher anfühlen.
- Betrifft: GDD §15.6, Feature-Matrix „Freie Händler“
- Ersetzt: die Reihenfolge „reihum“ aus DD-066

### DD-124 – Jeder Arbeiter mit eigener Bewegung, Pflanzen ändern sich erst am Ende der Arbeit
- Datum: 2026-12-25
- Status: Gültig
- Entscheidung: Man sieht jedem Arbeiter an, was er tut, und ein Baum oder Feld verändert sich erst, wenn er fertig ist.
  - **Ende der Arbeit:** Baum und Feld bleiben gross, bis der Arbeiter fertig gefällt oder geerntet hat. Ein Setzling steht erst, wenn fertig gepflanzt ist. Verschwindet die Pflanze während der Arbeit, geht der Arbeiter leer aus. Das Nachwachsen zählt weiter ab Beginn der Arbeit, Erträge und Laufzeiten bleiben also gleich.
  - **Baum:** Er wackelt bei jedem Hieb und kippt am Ende vom Holzfäller weg um. Darunter steht dann der Setzling.
  - **Berufe:** Holzfäller, Pflanzer, Schnitter, Zuckerrohr-, Tabak-, Baumwoll-, Gewürz-, Wein- und Kakaobauer, Steinmetz und Bergmann haben je eine eigene Bewegung und ein passendes Werkzeug.
  - **Schäfer:** Läuft die Schaffarm, kommt etwa alle 40–80 s ein Schäfer heraus, schert ein Schaf (6 s) und trägt die Wolle heim. Das geschorene Schaf ist sichtbar dünn, die Wolle wächst in etwa einer Minute nach. Bastfelder der Eingeborenen haben keinen Schäfer.
  - **Fischer und Jäger:** Beide sind jetzt zu sehen, auch bei Piraten und Eingeborenen. Der Fischer angelt auf dem Steg seiner Hütte. Der Jäger geht an den Waldrand, schiesst und trägt die Beute heim, Eingeborene jagen mit dem Bogen.
  - Schäfer, Fischer, Jäger und alle Bewegungen sind reine Darstellung ohne Wirkung auf die Regeln.
- Begründung: Der Baum wurde klein, sobald der Holzfäller ankam, nicht erst nach dem Fällen. Zu jedem Arbeiter soll eine sinnvolle, passende Animation gehören.
- Betrifft: GDD §8.1, §25.4, Feature-Matrix „Holz“, „Fisch“, „Jäger“, „Weidende Tiere“, „Arbeiter bei der Arbeit“
- Ergänzt: DD-011 (Zeitpunkt des Fällens), DD-091 (Schäfer), DD-122 (der Fischer bleibt wie der Bergmann am eigenen Gebäude)

### DD-123 – Insel-Infos nennen die Städte mit Besitzer
- Datum: 2026-12-25
- Status: Gültig
- Entscheidung: Die Inselkarte auf der großen Karte und die Meldung beim Klick auf eine Insel behalten den Inselnamen als Titel. Darunter steht jede Stadt der Insel mit ihrem Besitzer, zum Beispiel „Port Royal (Anna)“. Eine umbenannte Stadt erscheint dort bei allen Spielern sofort mit dem neuen Namen.
  - **Umsetzung:** Unerkundete Inseln zeigen weiter nur den Inselnamen und den Hinweis zum Erkunden (DD-115). Piratennester und Eingeborenendörfer werden nicht aufgeführt, damit die Karte kein verstecktes Nest verrät.
- Begründung: Mitspieler sahen nach dem Umbenennen einer Stadt weiter nur den Inselnamen. Auf einer Insel können mehrere Spieler siedeln.
- Betrifft: GDD §24.2, Feature-Matrix „Insel erkunden“ und „Umbenennen“
- Ersetzt: – (ergänzt DD-064 und DD-115)

### DD-122 – Figuren hüpfen vor dem Gebäude heraus und hinein
- Datum: 2026-12-25
- Status: Gültig
- Entscheidung: Figuren laufen nie durch die Wände eines Gebäudes. Sie erscheinen und verschwinden davor, gemütlich und niedlich: Aus einem kleinen Staubwölkchen hüpft die Figur klein heraus und wächst dabei. Auf dem Heimweg hüpft sie auf das Haus zu, schrumpft und verschwindet in einem Wölkchen.
  - **Gilt für:** Träger, Bauern, Förster, Steinmetze, Lagerkarren (auch wenn ihr Weg durch ein Lager führt), Feuerwehrkarren, Militäreinheiten bei Ausbildung, Lazarett und Schiff sowie Marktwagen.
  - **Bergleute:** Sie laufen weiter sichtbar in den offenen, dunklen Stollen und hüpfen nur an seinem Rand heraus.
  - **Ort:** Die Figur erscheint auf der Seite, auf der ihr Weg beginnt, nicht immer an der gemalten Tür. Feste Türen würden Wege und Laufzeiten ändern.
  - **Nur Optik:** Wege, Laufzeiten und Produktion bleiben gleich.
- Begründung: Einheiten sollen nicht einfach durch Wände in Gebäude gehen.
- Betrifft: GDD §25.4, `docs/art-direction/asset-production-guide.md`, Feature-Matrix „Neu im Rework“
- Ersetzt: Keine frühere Entscheidung

### DD-121 – Felder werden mit ihrem Produktionsgebäude freigeschaltet
- Datum: 2026-12-25
- Status: Gültig
- Entscheidung: Die Felder eines Produktionsgebäudes lassen sich erst anlegen, wenn das Gebäude selbst freigeschaltet ist, zum Beispiel Getreidefelder erst mit der Getreidefarm. Vorher sind sie im Baumenü gesperrt.
- Betrifft: GDD §5.8, §8.18, Feature-Matrix „Felder“
- Ersetzt: Felder ohne eigene Freischaltung aus DD-011

### DD-120 – Wohnhäuser: klarer Aufstieg und fünf Hausformen pro Stufe
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Jede Bevölkerungsstufe ist an ihrem Wohnhaus auf den ersten Blick erkennbar und wirkt reicher als die vorige. Vorbild für die Bauformen ist Anno 1602, gemalt im eigenen Stil (DD-088).
  - **Material pro Stufe:** Pioniere Blockbau mit Strohdach, Siedler Fachwerk auf Feldstein mit braunen Schindeln, Bürger Stein und Backstein mit roten Ziegeln, Kaufleute heller Stein mit Stufen- und Schweifgiebeln und dunkelroten Ziegeln, Aristokraten weiße Palais mit Schiefer und Kupfer. Die Häuser werden mit jeder Stufe höher.
  - **Fünf Varianten pro Stufe:** Sie unterscheiden sich in der Hausform. Wandmaterial und Dachfarbe bleiben innerhalb der Stufe gleich, damit sie lesbar bleibt.
  - **Aristokraten nicht kastig:** Ihre Häuser haben Türme, Kuppeln, geschwungene Giebel und Höfe. Reine Quader wirken zu industriell. Auch die übrigen Häuser sollen abwechslungsreiche Formen haben.
  - **Zufall:** Welche Variante gebaut wird, ist zufällig, aber für alle Spieler einer Partie gleich. Ein geladener Spielstand zeigt dieselben Häuser.
- Begründung: Die Stadt soll abwechslungsreicher aussehen und der Aufstieg klarer sein.
- Betrifft: GDD §11.1, §25.3, `docs/art-direction/`, Feature-Matrix §4
- Ersetzt: Aussehen der Stufen in GDD §25.3 (Version 0.72)

### DD-119 – Startbild und Ladebildschirm als alte Seekarte
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Statt des Godot-Logos zeigt das Spiel beim Start eine handgezeichnete Seekarte im Stil alter Karten: vergilbtes Papier mit Falten und Flecken, zittrige Tuschelinien, Aquarellfarben, Kompassrose, Seeschlange und Segelschiff. Dasselbe Bild erscheint, während eine Partie oder ein Spielstand lädt. Dort fährt das Schiff die Route entlang und zeigt den Fortschritt.
- Betrifft: GDD §26.1, Feature-Matrix „Neu im Rework“, `docs/ui-design/README.md`
- Ersetzt: –

### DD-118 – Einsteiger-Guide in der normalen Partie
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Neue Spieler bekommen einen freiwilligen Guide, der sie in einer normalen Partie begleitet, im Einzelspieler und im Mehrspieler. Er sperrt nichts, Schritte lassen sich überspringen und der Guide jederzeit beenden.
  - **Frage am Start:** Am Anfang einer neuen Partie fragt das Spiel jeden Spieler für sich, ob er den Guide will. „Don't show this again“ schaltet die Frage ab, die Einstellungen schalten sie wieder ein. Im Einzelspieler steht das Spiel, solange die Frage offen ist, im Mehrspieler läuft es weiter. Das Match-Menü startet und beendet den Guide auch später.
  - **Anzeige:** Eine Karte rechts zeigt den aktuellen Schritt von allen Schritten, die Aufgaben mit Zählern und Hinweise bei Problemen. Pointer markieren das nächste Bedienelement oder den Ort in der Welt.
  - **Schritte:** Mit dem Schiff eine Siedlung gründen, Holz, Nahrung, Marktplatz, 10 Pionierhäuser, Steuern, Werkzeug vom Freien Händler, Aufstieg eines Hauses, neue Bedürfnisse.
  - **Händler:** Der Guide zeigt beide Wege, das Kaufangebot im Kontor und die Fahrt zum Hafen des Händlers. Einer genügt.
  - **Ende:** Wenn ein Pionierhaus zum Siedlerhaus aufgestiegen ist und der Spieler die neuen Bedürfnisse gesehen hat.
- Begründung: Ein neuer Spieler soll die Grundlagen lernen und in die Runde finden.
- Betrifft: GDD §26.14, Feature-Matrix §1
- Ersetzt: –
- Ergänzt durch: DD-130 (Bauvorschläge, zweiter Teil bis zum Bürgerhaus)

### DD-117 – Tag/Nacht-Zyklus und Wetter als reine Optik
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Die Welt bekommt einen farbstarken Tag/Nacht-Zyklus und gelegentliches Wetter (Regen, Nebel, Sturm). Winter und Schnee gibt es nicht. Beides sind getrennte Systeme, die sich frei kombinieren lassen, zum Beispiel Sonnenuntergang mit Nebel oder Nacht mit Regen. Der bisherige Look bleibt der Ausgangspunkt und gilt unverändert für den klaren Nachmittag. Regeln, Produktion, Schiffe und Kampf bleiben davon unberührt.
  - **Takt:** Spielzeit. Ein ganzer Tag dauert 40 Minuten bei 1x, das helle Tageslicht nimmt den größten Teil ein. Pause hält auch die Tageszeit an, höhere Geschwindigkeit beschleunigt sie. Alle Mitspieler sehen dieselbe Tageszeit und dasselbe Wetter, ein geladener Spielstand geht dort weiter.
  - **Wetter:** Meistens ist es klar. Regen kommt ab und zu, Nebel vor allem am Morgen, Sturm selten.
  - **Einstellungen:** Zwei Schalter, „Day and night cycle“ und „Weather“, beide standardmäßig an. Ausgeschaltet bleibt es immer Nachmittag beziehungsweise klar.
  - **Debug-Panel:** Tageszeit und Wetter lassen sich getrennt und über Presets sofort umschalten, nur für die eigene Ansicht.
  - **Regen und Kamera:** Der Regen hängt an der Welt und nicht am Bildschirm. Er wandert beim Schwenken, Drehen und Zoomen mit der Insel mit, nahe Tropfen ziehen etwas schneller vorbei (Parallaxe). Bei schneller Kamerabewegung wird der Regen schwächer und kehrt danach sanft zurück. Grund: Am Bildschirm klebender Regen macht beim Bewegen der Kamera übel (Nutzer 2026-12-24).
  - **Ton:** Vorerst keine Wettergeräusche.
  - **Schiffslaternen (Ergänzung 2026-12-25):** Das Licht der Hecklaterne fällt zart und rundum aufs Wasser und bleibt an seinem Ort in der Welt. Es richtet sich nicht nach der Kamera aus. Grund: Der Streifen, der immer zum Betrachter zeigte, wirkte starr und zu stark (Nutzer 2026-12-25).
- Begründung: Nutzer 2026-12-24: spannende Atmosphären mit wirklich schönen Farbtönen, Referenztafel „Atmosphere & Day / Night Cycle“ (ohne den Winter darauf).
- Betrifft: GDD §25.1, §25.5, `docs/art-direction/`, Feature-Matrix „Neu im Rework“
- Ersetzt: aus DD-088 das Verbot von Nebel und Spiegelungen und die feste Tageszeit. Bloom, Tiefenunschärfe, Fotorealismus und eigene Farbpaletten bleiben verboten

### DD-116 – Inselkarte nur auf der großen Karte
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Die Inselkarte beim Überfahren einer Insel erscheint nur auf der großen Karte (M). Die kleine Minimap zeigt wie früher nur ihren Bedienungshinweis. Der Hintergrund der Fruchtbarkeits-Icons auf der großen Karte hat abgerundete Ecken.
- Begründung: Auf der kleinen Minimap ist die Karte zu viel.
- Betrifft: GDD §24.2, Feature-Matrix „Insel erkunden“
- Ersetzt: die Inselkarte auf der Minimap aus DD-115. Der Rest von DD-115 gilt weiter

### DD-115 – Inselkarte beim Überfahren der Karte, Fruchtbarkeits-Icons nur auf der großen Karte
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Fährt der Spieler auf der Minimap oder der großen Karte mit der Maus über eine Insel, zeigt eine Karte neben dem Zeiger, was dort wächst und welche Vorkommen es gibt. Voraussetzung ist, dass er die Insel erkundet hat (DD-006). Die Fruchtbarkeits-Icons über den Inseln gibt es nur noch auf der großen Karte, ihr Schalter „Fertility“ steht dort neben „Pirate waters“.
  - **Umsetzung:** Die Inselkarte nennt Namen, Pflanzen und die Zahl der Eisen- und Goldvorkommen. Unerkundete Inseln zeigen nur den Namen und den Hinweis, wie man sie erkundet. Über dem Meer bleibt der Bedienungshinweis der Minimap. Ein Klick auf eine Insel in der Welt zeigt dieselben Angaben vollständig als Meldung, der nächste Klick ersetzt sie.
- Begründung: Die Meldung schnitt den Text ab, und die Icons machten die Minimap zu voll.
- Betrifft: GDD §24.2, §26.2, Feature-Matrix „Insel erkunden“ und „Kartenebenen“
- Ersetzt: den Ebenen-Schalter für Fruchtbarkeit an der Minimap aus DD-087. Der Rest von DD-087 gilt weiter

### DD-114 – „Assign route“ führt ohne Umweg zur Route
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Hat der Spieler noch keine Schiffsroute, öffnet „Assign route“ am Schiff direkt den Routen-Editor mit einer neuen, leeren Route. Wird eine so angelegte Route gespeichert, fahren das Schiff oder alle ausgewählten eigenen Schiffe sie sofort, ohne zusätzliches „Assign“.
  - **Umsetzung:** Gibt es schon Schiffsrouten, zeigt der Knopf eine Liste: Eine Route wählen weist zu, „New route“ öffnet den Editor. Der Editor nennt vor dem Speichern, welche Schiffe dazukommen. Der Einstieg über das Flottenfenster verhält sich ohne Routen gleich. Hat eine andere Route ungespeicherte Änderungen, fragt der Editor zuerst nach.
- Begründung: Ohne Route wirkte der Knopf, als würde er nichts tun.
- Betrifft: GDD §26.8, Feature-Matrix „Handelsrouten“
- Ersetzt: –

### DD-113 – Mausrad ändert Zahlenfelder nur mit Fokus
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Das Mausrad ändert eine Zahl nur, wenn das Eingabefeld den Fokus hat. Steht die Maus nur darüber, passiert nichts und die Liste dahinter scrollt normal. Eintippen bleibt in jedem Zahlenfeld möglich.
  - **Umsetzung:** Mit Fokus ändert das Mausrad das Feld, egal wo die Maus steht, die Karte zoomt so lange nicht. Enter, Esc oder ein Klick daneben gibt den Fokus ab. Tippen, Übernehmen, Begrenzen, Pfeiltasten und die Schrittweite bleiben wie in DD-110, Port und Steam-App-ID bleiben ausgenommen.
- Betrifft: GDD §26.2, `client/scripts/UI/Kit/README.md`
- Ersetzt: DD-110

### DD-112 – Handelsmenü nennt seine Insel und wechselt zwischen eigenen Inseln
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Das eigene Handelsmenü zeigt den Inselnamen gross im Titel. Im Fensterkopf wechselt der Spieler direkt zu einer anderen eigenen Insel, die Auswahl zeigt pro Insel die Anzahl Angebote. Die Tabelle zeigt weiterhin genau eine Insel.
  - **Umsetzung:** Die Auswahl erscheint ab zwei eigenen Inseln und nennt belegte und verfügbare Plätze. Auch der Angebots-Editor nennt die Insel. Nach einem Wechsel lädt er das Angebot der gewählten Ware auf der neuen Insel oder startet mit den Standardwerten.
- Begründung: Es war schlecht erkennbar, welches Angebot zu welcher Insel gehört.
- Betrifft: GDD §15.4, Feature-Matrix „Kontor-Handelsmenü“
- Ersetzt: –

### DD-111 – Kanonen montieren direkt aus dem Insellager
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Kanonen lassen sich auch montieren, wenn das Schiff keine an Bord hat, aber angedockt ist und die Insel Kanonen auf Lager hat. Sie kommen dann direkt aus dem Insellager.
  - **Umsetzung:** Zuerst werden die Kanonen im Laderaum verwendet, den Rest liefert das Insellager. Das gilt nur am eigenen Kontor und nur für nicht reservierte Ware. Freier Laderaum ist nicht nötig. Demontierte Kanonen gehen weiterhin in den Laderaum.
- Betrifft: GDD §17.4, Feature-Matrix „Kanonen montieren“
- Ersetzt: die Regel aus DD-065, dass Kanonen nur aus dem Laderaum montiert werden

### DD-110 – Zahlenfelder sind tippbar und reagieren auf das Mausrad
- Datum: 2026-12-24
- Status: Superseded by DD-113
- Entscheidung: In jedem Zahlenfeld kann der Spieler die Zahl eintippen. Das Mausrad ändert sie, wenn das Feld den Fokus hat oder die Maus darüber steht.
  - **Umsetzung:** Enter, ein Klick daneben oder das Verlassen des Felds übernimmt die Zahl und begrenzt sie auf den erlaubten Bereich, Esc verwirft sie. Mausrad und Pfeiltasten hoch und runter ändern um denselben Schritt wie die Knöpfe Plus und Minus. Solange ein Feld den Fokus hat, zoomt das Mausrad nicht die Karte. Steht die Maus über einem anderen Zahlenfeld, ändert sich dieses. Port und Steam-App-ID reagieren nicht auf das Mausrad, weil sie Kennungen sind.
- Betrifft: GDD §26.2, `client/scripts/UI/Kit/README.md`
- Ersetzt: den Stepper ohne Texteingabe aus DD-087

### DD-109 – Schiff fährt selbst zum Gründungsplatz
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Wählt der Spieler einen Gründungsplatz ausser Reichweite, fährt das Schiff von selbst hin und gründet dort die Siedlung. Ein anderer Befehl an das Schiff bricht das ab. Fehlen die Ressourcen auf dem Schiff, sagt das Spiel es sofort, auch wenn das Schiff noch nicht in Reichweite ist.
  - **Umsetzung:** Gegründet wird, sobald das Schiff in Reichweite ist (weiterhin 12 Felder). Fahren, Stopp, Angriff und eine neue Gründung ersetzen das Vorhaben, mit Shift angehängte Befehle folgen nach der Gründung. Ohne genug Taler oder Waren fährt das Schiff nicht los, die Meldung nennt die fehlenden Mengen. Bezahlt wird erst beim Gründen, nichts wird reserviert. Wird der Platz unterwegs unbrauchbar, endet die Fahrt mit einer Meldung. Fehlen Taler oder Waren erst bei der Ankunft, ebenso.
- Betrifft: GDD §4.2, Feature-Matrix „Erstes Kontor“ und „Neu im Rework“
- Ersetzt: die Annahme, dass der Spieler das Schiff zuerst selbst in Reichweite fahren muss

### DD-108 – Handelsangebote zeigen, wie viel darüber gehandelt wurde
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Bei jedem einzelnen Handelsangebot sieht der Spieler, wie viel darüber gekauft oder verkauft wurde.
  - **Umsetzung:** Jedes Angebot zählt Tonnen und Taler aller Geschäfte, die darüber liefen (Spieler, KI, Marktwagen, Freier-Händler-Schiff), und merkt sich das letzte Geschäft mit Partner. Angezeigt wird das nur beim eigenen Angebot, im Handelsmenü und im Kontor. Ändert der Spieler Preis oder Grenze, zählt das Angebot weiter. Wechselt es zwischen Kaufen und Verkaufen oder wird es entfernt, beginnt die Zählung neu.
- Betrifft: GDD §15.4, Feature-Matrix „Neu im Rework“
- Ersetzt: –

### DD-107 – Steinmetz läuft bis zu 10 Felder zum Steinbruch
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Die Reichweite des Steinmetzes war zu klein und wird größer.
  - **Umsetzung (Startwert in `buildings.json`):** `quarryRange` 10 statt 7. Gemessen wird weiter der Laufweg zum Eingang des Steinbruchs (DD-010), Umwege zählen also mit. 10 ist der größte Wert, bei dem Hin- und Rückweg noch in den Zyklus von 21 Sekunden passen. Der Steinmetz liefert damit überall in Reichweite die vollen 2,9 Ziegel pro Minute. Gilt auch für die KI.
- Betrifft: GDD §9.5, Feature-Matrix „Ziegel“
- Ersetzt: die Reichweite 7 des Steinmetzes aus DD-009 und DD-010

### DD-106 – Marktplatz darf über die Gebietsgrenze ragen
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Für den Bau eines Marktplatzes reicht es, wenn 3 Felder seines Grundrisses im eigenen Gebiet liegen. Die Felder ausserhalb dürfen nicht schon besetzt sein.
  - **Umsetzung:** `minTerritoryTiles` in `buildings.json`, nur beim Marktplatz gesetzt. Die Felder ausserhalb müssen frei und unbeansprucht sein, fremdes Gebiet bleibt gesperrt. Alle anderen Gebäude brauchen weiterhin ihren ganzen Grundriss im eigenen Gebiet. Das Gebiet wächst wie bisher erst bei Fertigstellung. Die KI sucht ihre Bauplätze weiterhin ganz im eigenen Gebiet.
  - **Anno 1602:** Ob das Original dieselbe Regel hat, ist nicht belegt. Ein FAQ nennt nur den Bau „at the limit of your existing territory“, ohne Feldzahl.
- Betrifft: GDD §4.3, Feature-Matrix „Territorium“
- Ersetzt: die Annahme, dass der ganze Grundriss des Marktplatzes im eigenen Gebiet liegen muss

### DD-105 – Jagdhütte jagt auch in selbst gepflanztem Wald
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Die Jagdhütte kann auch in selbst angepflanztem Wald jagen.
  - **Umsetzung:** Jede Kachel mit einem Baum zählt als Wald für das Wild: natürlicher Wald, gepflanzte Bäume und Bäume, die nach dem Fällen nachwachsen. Junge Bäume zählen sofort, damit der Ertrag neben einem Holzfäller nicht schwankt. Felder zählen nicht. Gilt auch für die Jagdhütte der Eingeborenen. Weiden bleiben unverändert, ein Baum nimmt dort weiterhin die Kachel weg.
- Betrifft: GDD §8.3, DD-044, Feature-Matrix „Wild“ und „Jäger“
- Ersetzt: die technische Annahme, dass Wild nur in unberührtem natürlichem Wald lebt

### DD-104 – Freier Händler hat immer Ware und Platz
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Das Lager des Freien Händlers füllt sich von selbst nur noch bis zur Hälfte des Höchstbestands. Verkauft ihm jemand mehr, baut er den Überschuss langsam wieder ab, bis zur Hälfte.
  - **Umsetzung (Startwerte in `balance.json`):** Ruhebestand 50 % von `maxStock` (`traderRestStockShare`), Abbau mit der halben Nachfüllrate (`traderSurplusDrainFactor`). Der Höchstbestand ist dafür verdoppelt (`traders.json`): Der Ruhebestand entspricht dem früheren Höchstbestand, beim Händler gibt es also so viel zu kaufen wie bisher, und der Platz zum Ankaufen kommt dazu. Mit halbiertem Vorrat hätten KI und Spieler am Anfang zu wenig Werkzeug und Ziegel bekommen. Die Startbestände bleiben. Gilt für die Händlerinsel und das Freier-Händler-Schiff, also auch für KI und Piraten.
- Begründung: Der Händler soll mit dem Startpreis eines neuen Angebots sicher handeln. Bisher war sein Lager nach wenigen Minuten voll, dann kaufte er zu keinem Preis mehr.
- Betrifft: GDD §15.6, [PirateSystem.md](design/PirateSystem.md), Feature-Matrix „Händlerpreise“
- Ersetzt: Auffüllen bis zum Höchstbestand

### DD-103 – Feuer-Meldungen sind dringend, bis alles erledigt ist
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Brände stehen in der Ereignisliste als dringend (Urgent). „Burned down“ ist ebenfalls dringend und bleibt es, bis die Ruine weg ist. Ein gelöschter Brand gilt als gelöst. Brände und Pestfälle, die beim Start eines Szenarios oder nach dem Laden schon laufen, werden sofort gemeldet.
  - **Umsetzung:** Nur im Client. Zusammengefasste Meldungen („… is on fire (3x)“) bleiben offen, bis jedes betroffene Gebäude gelöst ist, der Sprung führt zu einem noch offenen. Das gilt für die Liste und die Karten oben rechts. Ruinen aus einem geladenen Spielstand werden nicht nachgemeldet, weil der Spielstand Brand und Verfall nicht unterscheidet.
- Betrifft: GDD §26.10, Feature-Matrix „Meldungen nach Priorität“ und „Ereignisliste mit Lösungen“
- Ersetzt: die Einstufung von „burned down“ als Warnung aus DD-087

### DD-102 – Fenster lassen sich verschieben
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Fenster, bei denen es sinnvoll ist, kann der Spieler per Drag-and-drop verschieben.
  - **Umsetzung:** Alle Spielfenster (Wirtschaft, Flotte, Handelsrouten, Diplomatie, Ereignisse, Ladung, Händler, Handelsmenü, fremdes Kontor, Eingeborenendorf, Piratennest) werden an der Kopfzeile gezogen. Die Kopfzeile bleibt immer erreichbar. Der Platz gilt bis zum Ende der Partie, ein Doppelklick auf die Kopfzeile setzt ihn zurück. Ein Klick holt ein Fenster nach vorne, Esc schliesst das vorderste. Auswahl-Panels, Bauleiste, Karte, Chat und Dialoge mit Pflichtentscheidung bleiben fest.
- Betrifft: GDD §26.11, Feature-Matrix „Verschiebbare Fenster“

### DD-101 – Getreidefarm erntet nur direkt neben dem Gebäude
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Die Getreidefarm erntet Getreidefelder nur genau 1 Feld neben dem Gebäude.
  - **Umsetzung:** Radius 1 statt 2 (`buildings.json`). Es zählt der geschlossene Ring aus 12 Feldern um die 2×2-Farm, Ecken eingeschlossen. 10 Felder auf grünem Boden reichen für die volle Leistung (DD-048). Auf rein braunem Boden (DD-057) wären 15 nötig, dort schafft eine Farm höchstens 80 %. Weiter entfernte Felder bleiben stehen, werden aber von dieser Farm nicht geerntet. Die anderen Plantagen behalten Radius 3.
- Betrifft: GDD §8.18, Feature-Matrix „Felder“
- Ersetzt: den bisherigen Ernteradius 2 der Getreidefarm

### DD-100 – Marktkurs pro Ware aus echten Handelsgeschäften
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Die Handelsfenster zeigen pro Ware einen groben aktuellen Kurs, der aus wirklich getätigten Handelsgeschäften entsteht. Gibt es keinen Kurs, dienen die Preise des Freien Händlers als Ausgangspunkt.
  - **Umsetzung (Startwerte in `balance.json`):** Mengengewichteter Durchschnitt der letzten 100 t (`marketRateTons`), die in den letzten 30 Spielminuten (`marketRateMinutes`) über Kontor-Angebote gehandelt wurden, gerundet auf ganze Taler. Es zählen Geschäfte zwischen Spielern und KI sowie die des Freier-Händler-Schiffs zum Angebotspreis. Käufe und Verkäufe direkt an der Händlerinsel zählen nicht, weil sie immer zum bekannten Festpreis laufen. Der Kurs ist für alle Spieler gleich und nennt keine Handelspartner.
  - **Hilfe beim Preis:** Das Handelsmenü übernimmt den Kurs auf Knopfdruck und sagt, ob das Freier-Händler-Schiff den eingestellten Preis annimmt. Der Startpreis neuer Angebote ist immer einer, den das Freier-Händler-Schiff annimmt, und zwar der beste für den Spieler: beim Verkaufen sein höchster Ankaufspreis, beim Kaufen sein niedrigster Verkaufspreis (DD-061, DD-066).
- Begründung: Der Spieler soll einen groben Kurs sehen, wenn er Preise festlegt oder vergleicht.
- Betrifft: GDD §15.5, Feature-Matrix „Neu im Rework“
- Ersetzt: –

### DD-099 – Ein berührtes Feld reicht, versorgte Häuser sind grün markiert
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Ein Gebäude wird versorgt, sobald mindestens ein Feld seines Grundrisses im angezeigten Einflussbereich liegt. Das gilt für jedes Gebäude mit Einflussbereich (Marktplatz, Kapelle, Wirtshaus, Schule, Kirche, Badehaus, Hochschule, Theater, Kathedrale, Arzt, Feuerwehr). Der gemeinsame Straßenanschluss bleibt nötig.
  - **Sichtbar beim Bauen und bei Auswahl:** Beim Platzieren und beim Anklicken eines solchen Gebäudes sind alle Wohnhäuser grün markiert, die es versorgt. Bei der Feuerwehr sind es alle Gebäude, die sie schützt. Umsetzung: Häuser im Bereich ohne gemeinsame Straße sind orange, denn sie werden noch nicht versorgt.
- Begründung: Es soll klar erkennbar sein, welche Häuser ein Gebäude beeinflusst. Bisher zählte die Mitte des Hauses, ein Haus am Rand des angezeigten Bereichs blieb trotz Berührung unversorgt.
- Betrifft: GDD §6.4, §26.3, Feature-Matrix „Marktplatz als Warenquelle“, „Öffentliche Gebäude“, „Bauen“
- Ersetzt: die Messung von Hausmitte zu Gebäudemitte. Reichweiten und Form der Bereiche bleiben

### DD-098 – Platzierungs-Infos an festem Platz statt am Mauszeiger
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Die Infos beim Platzieren (Status, Grund, Kosten, Lieferanten, Straßenanschluss, erwartete Leistung) stehen nicht mehr als Tooltip am Mauszeiger, sondern in einer Karte an einem festen Platz: oben links unter der oberen Leiste. Das gilt für alle Bauwerkzeuge.
- Begründung: Der Tooltip am Mauszeiger versperrt beim Platzieren die Sicht auf den Bauplatz.
- Betrifft: GDD §26.3, `docs/ui-design/README.md` (H03), Feature-Matrix „Bauen“
- Ersetzt: den Cursor-Tooltip aus DD-087. Der Rest von DD-087 gilt weiter

### DD-097 – Berge als wuchtige, weiche Miniaturberge mit klarem Felsrand
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Berge sehen aus wie kleine, von Hand gestaltete Berge auf einem Tisch-Diorama: ein klarer Hauptgipfel, breite Schultern, wenige große Flächen in warmem Grau und Graubraun, hellere Flächen oben. Sie wirken schwer und massiv, nie wie Nadeln, und gemütlich wie der Rest der Welt: Kanten, Grate und Gipfel sind abgerundet wie bei den Baumkronen, nichts ist scharf. Sie wirken nicht wie Felshaufen, Tücher oder zufälliges Rauschen.
  - **Varianten einer Familie:** kleiner Gipfel, hoher Gipfel, Doppelgipfel, Felsgrat, Waldberg und seltener Schneegipfel. Kleine Schneekappen nur auf einzelnen der höchsten Berge.
  - **Höhe:** bleibt wie in DD-090 bei etwa 6 Feldern mit einem Hauptgipfel, kleinere Berge niedriger.
  - **Rand:** Der Fels beginnt mit einer deutlichen Stufe genau an der Kante der Felsfelder. So ist sofort klar, wo der Berg anfängt und wo Minen und Steinbrüche stehen können. Gras und Büsche wachsen auf den Absätzen darüber, nicht als Hang davor. Keine Zierbäume (sie wären mit fällbarem Wald zu verwechseln) und weiterhin keine losen Felsbrocken. Der Waldberg bekommt seine Bäume nur von echten Waldfeldern ringsum.
  - **Minen und Steinbrüche formen den Berg (Nutzer 2026-12-24):** Der Fels läuft um den Bauplatz herum und steigt dahinter als eine durchgehende Fläche an. Keine Lücken, keine Felsplatten, die ineinander stecken. Dafür darf sich die Form des Berges rund um den Bauplatz ändern, beim Abriss bekommt er seine alte Form zurück.
  - Reine Darstellung: Umrisse, Bauplätze für Minen und Steinbrüche, Wegfindung, Erz, Karten und Spielstände ändern sich nicht.
- Begründung: Nutzer 2026-12-24 mit zwei Konzeptbildern: Die bisherigen Berge wirken wie beliebige graue Felshügel. Nach den ersten Proben präzisiert: zu spitz und zu scharf, sie sollen schwer und massiv sein, zum gemütlichen Rest des Spiels passen, und der Anfang des Berges muss für die Bauplätze klar erkennbar sein. Danach: Minen und Steinbrüche sollen den Berg wirklich formen und schön in der Umgebung sitzen.
- Betrifft: GDD §25.1, `docs/art-direction/`, Feature-Matrix „Hohe Gebirge“
- Ersetzt: die gerippten Wände aus DD-090. Größe, Höhe, Umrisse, Nischen und Erzadern aus DD-090 gelten weiter

### DD-096 – Brücken ebenerdig auf Inselhöhe
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Brücken über Flüsse liegen genau auf Inselhöhe. Der Weg davor schließt ebenerdig an, ohne Stufe oder Spalt: Das Landfeld am Brückenende bleibt bis zur Kante eben auf Inselhöhe, darunter fällt das Ufer hinter einem gemauerten Widerlager steil zum Fluss ab. Das gilt für Holz- und Steinbrücken. Flussufer ohne Brücke bleiben unverändert. Reine Darstellung: Bauregeln, Kosten und Karten ändern sich nicht.
- Begründung: Nutzer 2026-12-24: Brücken und Wege sollen wirklich auf Inselhöhe ebenerdig verbinden, ohne Lücke an der Verbindung.
- Betrifft: GDD §9.2, `docs/art-direction/asset-production-guide.md`, Feature-Matrix „Flüsse“
- Ersetzt: die Darstellung der Brücke auf Höhe der abgesenkten Flussufer (DD-016, DD-093)

### DD-095 – Steinkai und Hafengebäude auf Inselhöhe
- Datum: 2026-12-24
- Status: Gültig
- Entscheidung: Der Kai ist ein Steinkai wie in Anno 1602: eine ebene Fläche aus großen grauen Steinplatten auf Höhe der Insel, die mit einer gemauerten Kaimauer senkrecht ins Meer abfällt. Kein Holzsteg und keine Rampe die Uferkante hinunter. Auch Küstengebäude (Kontor, Fischerhütte, Werften, Hafenmeisterei, Piraten- und Eingeborenengebäude an der Küste) stehen auf Inselhöhe statt tiefer gesetzt, ihr Boden ist eben mit der Insel. Zur Wasserseite gilt: Stein, Holz nur wo nötig. Kontor und Hafenmeisterei haben vorne dieselbe Kaimauer wie der Kai, die Fischerhütte steht auf einer Steinmauer mit Treppe zu einem kleinen Holzsteg am Wasser, die Helling der Werften führt als Rampe ins Wasser. Wassermühlen bleiben unverändert. Reine Darstellung: Bauregeln, Kosten und Karten ändern sich nicht. Der Stil von DD-088 bleibt.
- Begründung: Nutzer 2026-12-24 mit Anno-1602-Bild als Referenz: Der Holzsteg wirkt nicht gut, die Gebäude am Ufer wirken heruntergesetzt und sollen sich eben in die Insel einfügen.
- Betrifft: GDD §25.1, §9.2 (Kai), `docs/art-direction/asset-production-guide.md`, Feature-Matrix „Anlegestelle als Weg“, „Kontor-Ausrichtung“, „Handgemalte Miniaturwelt“
- Ersetzt: die Darstellung als Holzsteg auf Pfählen (DD-022) und den abgesenkten Hafenboden aus DD-088/DD-089; die Steilküste aus DD-089 gilt weiter

### DD-094 – Flüssige späte 10-Spieler-Partien, Grafikstufen und sichere Standardwerte
- Datum: 2026-12-23
- Status: Gültig
- Entscheidung: Eine lange Partie mit 10 Spielern, in der jede Insel bebaut ist, läuft flüssig, auch weit herausgezoomt. Der Look bleibt dabei gleich.
  - **Grafikstufen:** Low, Medium, High und Ultra, dazu einzelne Optionen. High ist das Bild vor der Optimierung. Hält eine Partie wegen der Grafikkarte 15 Sekunden lang keine 25 FPS, schlägt ein einmaliger Hinweis die nächsttiefere Stufe vor; das Spiel stellt nie selbst um.
  - **Erster Start:** Integrierte Grafik beginnt mit Low, eine eigene Grafikkarte mit Medium. High und Ultra wählt nur der Spieler.
  - **Schwächster PC:** Laptop mit integrierter Grafik (Klasse Iris Xe / Vega), 1080p auf Low, spät im Spiel mindestens 30 FPS.
  - **Bildrate:** Standardlimit 60 FPS, Menü 30, Fenster im Hintergrund 15. Ein Multiplayer-Host im Hintergrund bleibt bei 30, damit seine Gäste keine zusätzliche Verzögerung bekommen.
  - **Herauszoomen:** Das Bild wird automatisch vereinfacht, aber fließend. Der Spieler darf keine Stufen sehen.
  - **Testszenario:** Ein realistisches Entwickler-Szenario („Late Game“) startet auf jedem PC, misst die Leistung und dient nach späteren Änderungen als Vergleich.
- Begründung: Nutzer 2026-12-23: Die neue Grafik braucht Optimierung, beim ersten Start darf kein PC überlastet werden.
- Betrifft: GDD §28.12, docs/technical/Platforms.md
- Ersetzt: das Ziel „Up to 4“ Spieler pro Partie in GDD §28.12

### DD-093 – Straßen bauen Brücken über Flüsse automatisch
- Datum: 2026-12-23
- Status: Gültig (Tempo der Plätze ersetzt durch DD-150)
- Entscheidung: Wer eine Straße über einen Fluss zieht, bekommt die Brücke auf den Flussfeldern gleich mit. Das gilt für alle Straßentypen und den Kai. Ein eigenes Brückenwerkzeug (Knopf „Bridge“, Taste B) gibt es nicht mehr; ein einzelnes Brückenfeld baut man per Klick mit dem Straßenwerkzeug.
  - **Feldweg und Kai:** Holzbrücke, 10 Taler und 2 Holz je Feld, normales Tempo (wie DD-016).
  - **Pflasterstraße und Plätze:** Steinbrücke wie in Anno 1602, 15 Taler und 2 Ziegel je Feld, mit dem Tempo des Straßentyps (Pflaster 1,5-mal, Plätze 2-mal).
  - **Freischaltung:** die des gezogenen Straßentyps.
  - **Aufwerten:** Pflaster oder Platz über eine bestehende andere Brücke ersetzt sie zum vollen Preis, wie beim Überpflastern von Feldwegen (DD-058). Ein Feldweg über eine Steinbrücke ändert nichts.
- Begründung: Nutzer 2026-12-23: einfachere Bedienung, man soll das Brückenelement nicht extra auswählen müssen.
- Betrifft: GDD §3.4, §9.2, Feature-Matrix §2, §5, §14
- Ersetzt: das eigene Brückenwerkzeug und „Straßen nur über die Holzbrücke“ aus DD-016; „Nicht auf Fluss“ für Pflaster und Plätze aus DD-058

### DD-092 – Karren und Träger so schnell wie in Anno 1602
- Datum: 2026-12-23
- Status: Gültig
- Entscheidung: Arbeiter und Karren bewegen sich flüssig und im Tempo von Anno 1602, statt durch die Stadt zu rennen.
  - **Lagerkarren:** 1,5 Kacheln pro Sekunde auf dem Feldweg (vorher 2,5), Ladung 6 (vorher 5).
  - **Träger der Verarbeiter und Löschkarren:** 1,1 Kacheln pro Sekunde (vorher 1,4), Ladung der Träger 4 (vorher 3).
  - **Erntearbeiter und Steinmetze** bleiben bei 1,0 (Anno 1602: 1,1). Marktwagen bleiben bei 2,0.
  - Pflaster und Plätze wirken weiter wie in DD-058.
- Begründung: Nutzer 2026-12-23: Arbeiter ruckeln und rennen, sie sollen so schnell sein wie in Anno 1602. Werte aus `figuren.cod` (Träger `Speed` 220, `Maxtrag` 4; Karren `Speed` 300, `Maxtrag` 6; Kacheln pro Sekunde = 0,16 × `Speed` / `Wegspeed`, Straße = 32), übereinstimmend gelesen in den Nachbauten open1602 und skypher/anno. Die Ladungen kommen mit, weil langsamere Karren mit der alten Ladung die KI auf der Standardkarte bremsen.
- Betrifft: GDD §9.3, §9.5, Feature-Matrix §5, `docs/art-direction/technical-art-guide.md`
- Ersetzt: die vorläufigen Tempo- und Ladungswerte der Karren und Träger

### DD-091 – Schafe und Kühe grasen sichtbar um ihre Farmen
- Datum: 2026-12-23
- Status: Gültig
- Entscheidung: Um Schaf- und Rinderfarmen laufen Tiere frei auf der Weide herum. Sie sind niedlich, passen zum Grafikstil (DD-088), die Schafe sind schön flauschig. Reine Darstellung ohne Einfluss auf Regeln, Spielstände oder Netzwerk.
  - **Herdengröße:** Je besser der Standort, desto mehr Tiere. Bei 100 % Weide-Effizienz (`BuildingState.Efficiency`) 6 Schafe oder 4 Kühe, darunter anteilig weniger, damit es nie überfüllt wirkt.
  - **Stillstand:** Ist die Farm pausiert, brennt sie oder ist sie eine Ruine, laufen die Tiere heim und verschwinden im Stall. Bei vollem Lager grasen sie weiter.
  - **Jungtiere:** Ab 80 % Effizienz ist ein Tier der Herde ein Lamm oder Kalb, das einem erwachsenen Tier folgt. Die Gesamtzahl bleibt gleich.
  - **Tiere im Hof:** Einige bleiben im Hof der Farm, aber mit den neuen Modellen und animiert, keine starren Tiere mehr.
- Begründung: Nutzer 2026-12-23: mehr Atmosphäre auf den Feldern.
- Betrifft: GDD §25.4, `docs/art-direction/asset-production-guide.md`, Feature-Matrix „Neu im Rework“
- Ersetzt: die starren Tiere in den Hofmodellen aus DD-088

### DD-090 – Hohe Gebirge mit geraden Arbeitsflanken, Minen und Steinbruch im Fels
- Datum: 2026-12-23
- Status: Gültig
- Entscheidung: Gebirge wirken wie die großen Massive in Anno 1602: etwa 6 Felder hoch, mit spitzen Gipfeln und steilen, gerippten Wänden. Kleinere Berge sind etwa 4 bis 5 Felder hoch. Steinbruch und Minen stehen auf Bodenhöhe in einer Nische im Fels, der Berg öffnet sich beim Bau und schließt sich beim Abriss (reine Darstellung).
  - **Größe auf generierten Karten:** Hauptberg großer und riesiger Inseln sowie der Festlandregionen 7–11 × 8–12 Felder, Berge mittlerer Inseln und Zweitberge großer Inseln 5–8 × 6–9, winzige und kleine Inseln wie bisher 3–7 × 5–7. Passt eine Größe nicht, wird die nächstkleinere versucht.
  - **Form:** Bergränder bestehen aus geraden Flanken von mindestens 2 Feldern, damit Steinbruch und Minen (2×1, DD-082) an jede Seite passen. Mindestzahl an Bauplätzen: groß 10, mittel 6, klein 4. Jede Startinsel hat mindestens 3 Plätze für Erzminen und 2 für Steinbrüche. Die Berge von Four Isles bekommen dieselbe Form.
  - Bauregeln (DD-082) und Erzvorrat (DD-056, 240 t ab 28 Felsfeldern) bleiben unverändert. Weil Berge größer sind, haben mehr Eisenberge den großen Vorrat.
  - **Oberfläche (Nutzer 2026-12-23):** keine losen Felsbrocken auf den Bergen. Eisen und Gold zeigen sich nur dezent: Adern als Färbung im Fels und wenige kleine Erzsteine, beides erst auf erkundeten Inseln.
  - Kartengenerator Version 6 (`proc_isles_g6_`): Spielstände älterer Versionen lassen sich nicht mehr laden.
- Begründung: Nutzer 2026-12-23 mit zwei Anno-1602-Bildern: Berge sollen höher und mächtiger wirken, Minen und Steinbruch schön im Berg liegen, die Bergform soll besser zu ihnen passen.
- Betrifft: GDD §3.4, §25.1, `IslandPainter`, `IslesGuarantees`, `archipelago_01.json`, `docs/art-direction/`, Feature-Matrix §2 und „Neu im Rework“
- Ersetzt: Berggrößen aus DD-006 und DD-018 (5–7 × 3–7 auf allen Inseln)

### DD-089 – Steilküste: Die Insel liegt deutlich über dem Meer
- Datum: 2026-12-23
- Status: Gültig
- Entscheidung: Das Meer liegt sichtbar tiefer als die Insel. Das Ufer ist kein Sandstrand, sondern eine klare, steile Uferkante, die direkt ins Wasser abfällt, wie in Anno 1602. Man soll auf einen Blick sehen, dass dort keine normalen Gebäude stehen können. Reine Darstellung: Geländetyp `Beach`, Bauregeln und Karten bleiben unverändert.
- Ergänzt 2026-12-24 (Nutzer): Rund um die Inseln liegen nur wenige Felsbrocken, einzelne kleine Gruppen statt einer Reihe entlang der ganzen Küste.
- Begründung: Nutzer 2026-12-23 mit Anno-1602-Bild als Referenz: klareres Inselgefühl, Ufer nicht als Baufläche missverständlich.
- Betrifft: GDD §25.1, `docs/art-direction/`, Feature-Matrix „Strand“ und „Neu im Rework“
- Ersetzt: den Sandstrand aus DD-088 (Ergänzung 2026-12-23), der übrige Stil von DD-088 gilt weiter

### DD-088 – Grafikstil: handgemalte Miniaturwelt für die gesamte 3D-Welt
- Datum: 2026-12-23
- Status: Gültig
- Entscheidung: Die gesamte 3D-Welt bekommt einen einheitlichen, stilisierten Look: eine handgemalte Low-Poly-Miniaturwelt wie ein Tisch-Diorama, modern, aber erkennbar im Geist von Anno 1602. Steile Ziegeldächer, cremefarbener Putz, Fachwerk, runde Baumkronen, kantige warmgraue Felsen, gelbgrüne Wiesen, Sandstrände mit Schaumlinie, türkises Flachwasser, freundlich blaues Meer, warme Sonne mit weichen Schatten. Nicht erlaubt sind Fotorealismus, Glanz, Bloom, Nebel, Tiefenunschärfe, feines Rauschen und eigene Farbpaletten einzelner Assets. Kamera, Maßstab, Grundflächen, Spielregeln und die Oberfläche bleiben unverändert. Der Stil wird zentral gepflegt (`ArtStyle`, `BuildingKit`, gemeinsame Shader) und so dokumentiert, dass neue Assets ohne neue Stilsuche entstehen können. Alle Modelle bleiben prozedural in C# (keine importierten Modelle oder Texturen).
- Ergänzung 2026-12-23 (Nutzer): Der Strand geht deutlich und direkt ins Wasser über. Kontor, Werften, Hafenmeisterei und Fischerhütten stehen mit ihren Stegen sichtbar im Wasser und zeigen immer zum Meer (reine Darstellung, Platzierungsregeln unverändert). Das Kachelraster ist eine weiche, gemalte Linie auf dem Boden. Es ist nur sichtbar, solange ein Bauwerkzeug aktiv ist (Bauen, Wege, Pflanzen, Abriss); die Einstellung „Always show the tile grid“ (Gameplay, Standard aus) zeigt es dauerhaft. Küste, Strandkante, Ufer, Bodenarten und Wege folgen den Kacheln mit nur leicht gerundeten Ecken statt in freien Kurven: Im Spiel muss ohne Raster ablesbar sein, wo gebaut werden kann. Deshalb liegt die Insel als Bauebene deutlich erhöht über dem Wasser, eine steile Böschung trennt sie vom abfallenden Strand, auf dem nur Hafengebäude und Kais stehen dürfen.
- Begründung: Nutzer 2026-12-23: Art-Direction-Vorgabe mit zwei Referenztafeln; vollständige Migration statt Mischstil; die Anleitung für neue Assets ist das wichtigste langfristige Ergebnis.
- Betrifft: GDD §25, `docs/art-direction/`, Feature-Matrix „Neu im Rework“
- Ersetzt: einfache Farbflächen-Optik des bisherigen Clients

### DD-087 – Client-Oberfläche wird vollständig nach dem Penpot-Entwurf umgesetzt
- Datum: 2026-12-22
- Status: Gültig
- Entscheidung: Menü, Lobby und die gesamte In-Game-Oberfläche werden so gebaut, wie sie im Penpot-Entwurf „Island Economy Rts“ gezeichnet und in den Notizen beschrieben sind. Die dort als „New“ markierten Vorschläge gelten damit als entschieden, unter anderem: Fenster zusammengefasst zu Economy (G, Reiter Goods, Population, Finance, Statistics; C öffnet Population) und Fleet (L, Reiter Ships und Trade routes), Siedlungsumschalter statt Städteliste, angeheftete Waren in der Top-Leiste (Standard Holz, Werkzeug, Ziegel, Nahrung, Stoffe, Alkohol), Inselvorrat-Liste nach Dringlichkeit, höchstens drei Benachrichtigungen mit Priorität und Sprung zum Ort, Ereignisprotokoll mit „offen/erledigt“, Lösungsschritten und Stummschalten, Steuerregler mit Vorschau und „Apply“, Finanzverlauf der letzten 30 Minuten, „Load all“ im Frachtfenster, erwartete Produktion im Platzierungs-Tooltip, Tributbetrag frei wählbar, Ebenen-Schalter an der Minimap (Territorium, Fruchtbarkeit, Routen, Piraten), Host-Banner bei Verbindungsabbruch eines Spielers. Der dauerhafte Tastenhinweis entfällt, Tastenkürzel stehen in Tooltips und in den Einstellungen. Alle Texte auf Englisch, ohne Gedankenstriche, Mittelpunkte, Semikolons oder Auslassungszeichen. Referenz im Repo: `docs/ui-design/` (Frames, Maße, Notizen).
- Begründung: Nutzer 2026-12-22: das Penpot-Design komplett so umsetzen, Feinheiten der Beschreibungen beachten, intuitive Oberfläche nach professionellen UI/UX-Prinzipien, passend zum Anno-1602-Spielgefühl.
- Betrifft: GDD §26 (26.1 bis 26.13), Feature-Matrix §14 und „Neu im Rework“, `docs/ui-design/README.md`
- Ersetzt: Hinweis in GDD §26.13, dass Layout-Details des Entwurfs nur Vorschläge sind

### DD-086 – Baumenü kann offen bleiben, verdeckt wenig und bleibt voll nutzbar
- Datum: 2026-12-22
- Status: Gültig
- Entscheidung: Das Baumenü ist ein einziges Panel unten in der Bildschirmmitte, direkt über der Bauleiste. Mit „Offen lassen“ (Taste P) wird es angeheftet und bleibt dann nach jedem Platzieren und nach Esc offen; ein Klick auf ein anderes Gebäude wechselt direkt, ohne das Platzieren zu verlassen. Es verdeckt höchstens etwa 10 % eines 1080p-Bildschirms (rund 1040 × 210 px) und überdeckt weder das Auswahlpanel links unten noch Minimap und Rangliste rechts unten. Trotz der geringen Größe bleibt es voll nutzbar: Kategorien als Reiter, Suche, Gebäudekarten mit Name, Produkt-Icon und Münzkosten, gruppiert nach der freischaltenden Bevölkerungsstufe, gesperrte Gebäude mit genauer Bedingung, fehlende Baustoffe rot. Rezept, Unterhalt, Größe und Platzierungsregeln stehen im Tooltip. Hat eine Kategorie mehr Gebäude als Platz, scrollt die Kartenreihe seitlich.
- Betrifft: GDD §26.3; Feature-Matrix §14 „Bauen“; Penpot-Datei „Island Economy Rts“, Seite „12 Ingame HUD and build“ (H02, H02b)
- Ersetzt: Baumenü als feste Seitenleiste rechts (aktueller Client)

### DD-085 – Neue Menü-Funktionen: Bereit-Status, eigene Farbwahl für Gäste, Lobby-Details im Browser, Natives-Schalter, Anzeige-Einstellungen
- Datum: 2026-12-22
- Status: Gültig
- Entscheidung: Diese Funktionen aus dem Menü-Entwurf werden umgesetzt (Darstellung in der Penpot-Datei „Island Economy Rts“):
  - **Bereit-Status:** Gäste in der Lobby melden sich mit „I'm ready“ bereit (erneuter Klick nimmt es zurück). Der Host darf trotzdem jederzeit starten; der Startdialog nennt, wer noch nicht bereit ist. Jede Platzänderung setzt den Status des Betroffenen zurück.
  - **Eigene Farbwahl:** Gäste wählen ihre Spielerfarbe selbst; vergebene Farben sind in der Liste gesperrt. Der Host kann weiterhin alle Farben ändern.
  - **Lobby-Details im Browser:** Die Lobbyliste zeigt Karte, Siegbedingung, Spielerzahl und Ping; die Detailansicht zeigt Kartenvorschau, alle Regeln und die belegten Plätze vor dem Beitritt. Inkompatible Versionen bleiben sichtbar, ausgegraut mit Grund.
  - **Natives-Schalter:** Die Lobby bekommt die Auswahl Aus / Wenige / Normal / Viele für `MatchConfig.NativeMode` (Regeln siehe DD-083).
  - **Anzeige-Einstellungen:** Fenstermodus (Vollbild, Rahmenlos, Fenster), Auflösung, UI-Skalierung (Automatisch nach Bildschirmhöhe oder manuell 80 bis 150 %), Breitbild-Layout für 21:9, VSync und Bildratenbegrenzung (DD-084). Ergänzung 2026-12-22: zusätzlich Bildschirmauswahl bei mehreren Monitoren und 3D-Renderskalierung (50 bis 100 %) für schwächere Rechner.
- Betrifft: GDD §26.1, §26.13, §22 (Lobby), Feature-Matrix „Neu im Rework“
- Ersetzt: Lobby ohne Bereit-Status (DD-079), Farbwahl nur durch den Host

### DD-084 – Oberfläche für 16:9 und Widescreen 21:9, eine Primäraktion pro Ansicht, Mechaniken in Tooltips
- Datum: 2026-12-22
- Status: Gültig
- Entscheidung: Das Spiel muss auf normalen 16:9-Bildschirmen und auf Widescreen (21:9) funktionieren. Die Oberfläche ist professionell und für ein ernstzunehmendes Desktop-Spiel gedacht, mit gut lesbarer Schrift; jedes Element hat einen Nutzen für den Spieler. Jede Ansicht hat eine klare Primäraktion, die den Spieler führt. Spielmechaniken werden über Tooltips erklärt, damit die Oberfläche nicht überladen wird. Keine typischen KI-Design-Muster (z. B. farbiger Rand links an Karten).
- Betrifft: GDD §26.12, §26.13; Penpot-Datei „Island Economy Rts“ (Menüfluss-Entwurf)
- Ersetzt: –

### DD-083 – Eingeborene wie in Anno 1602 mit eigener Dorfwirtschaft, Tauschhandel per Guthaben, Krieg pro Stamm, Fluch und friedlicher Umsiedlung
- Datum: 2026-12-22
- Status: Gültig
- Entscheidung: Eingeborenendörfer wie in Anno 1602, aber ohne versteckten Kurs, versehentlichen Krieg und „Zerstören als einzige Lösung“; vollständige Regeln in [NativeSystem.md](design/NativeSystem.md) (Werte in `natives.json`, alle Zahlen sind Startwerte). Kernpunkte:
  - **Wie Anno 1602:** Höchstens ein Stamm pro Insel, nie auf Start- oder Händlerinseln. Dorf aus Häuptlingshaus, Hütten, Werkstätten und Feldern; bietet auf Nordinseln Tabakwaren, auf Südinseln Gewürze an, selbst hergestellt. Kleines Territorium (Radius 7, Platz für ein volles Dorf mit 6 Hütten) sperrt das Bauen über `PlacementCheck.TerritoryStatus`. Tauschhandel ohne Taler: Der Spieler liefert Stoffe oder Alkohol und erhält die Stammesware, per Schiff (wenn das Häuptlingshaus küstennah liegt; die Platzierung bevorzugt das) oder per Marktwagen über Land (DD-062). Nachfrage = echte Verbrauchslücke der Bewohner, Angebot = echter Dorfbestand. Eingeborene greifen nie selbst an, wenige schwache Krieger verteidigen das Dorf. Ein vorbeifahrendes Schiff entdeckt das Dorf (Meldung „Eingeborenendorf entdeckt“). Wer das Häuptlingshaus zerstört, wird verflucht: Eine eigene Produktionsinsel bekommt 15 Spielminuten Dürre (Farmen und Plantagen 50 %), bei eingeschalteten Katastrophen steigt in dieser Zeit seine Brand- und Pestgefahr, und das Goldvorkommen auf der Insel des Stamms verschwindet.
  - **Verbesserungen:** Krieg nur mit dem angegriffenen Stamm, andere Stämme handeln weiter. Fester, sichtbarer Kurs 1 : 1,5; Bruchteile werden pro Spieler als Guthaben gespeichert (kein 1-Tonnen-Rundungstrick). Liefern schreibt Guthaben in der Stammesware gut, Abholen ist durch Guthaben und echten Bestand begrenzt; Liefern und Abholen sind getrennte Aktionen. Freundschaft pro Spieler steigt mit jeder gehandelten Tonne (Stufen Fremd, Bekannt, Freund, Vertraut) und verbessert den Kurs bis 1 : 2; mehr Ware gibt es nur durch echtes Dorfwachstum. Angriffe auf Eingeborenengebäude und -krieger nur mit einem als `confirmed` markierten Angriffsbefehl (der Client fragt nach); Nähe, Wagen und Bäume lösen nie Krieg aus; im Friedensmodus gesperrt. Fluch im HUD mit Restzeit. Friedliche Umsiedlung ab Stufe Freund gegen Waren (Stoffe, Alkohol, Holz), die ins Dorflager gehen; der Stamm baut mit normalen Baukosten neu (Abrisserstattung zählt), auf einem freien Platz derselben Insel, sonst einer freien Insel; das alte Territorium wird frei, die Freundschaft bleibt.
  - **Automatische Routen:** Marktwagen bekommen Routen wie Schiffe, mit Haltestellen auf ihrer Insel: eigenes Lager (Laden/Entladen), fremdes Kontor (Kaufen/Verkaufen nach Handelsmenü), Eingeborenendorf (Tausch: Entladen liefert Stoffe/Alkohol als Guthaben, Laden holt die Stammesware aus dem Guthaben). Warnungen wie bei Schiffen, neu `NoBarter`. Schiffsrouten bekommen Dorf-Haltestellen bei küstennahem Häuptlingshaus.
  - **Eigene Dorfwirtschaft (Muster der Piratensiedlung, DD-069):** Nichts aus dem Nichts, jede Ware kommt aus einem Betrieb mit Arbeitern und echten Inselressourcen, kein Timer füllt Waren nach; dieselben Regeln wie Spielergebäude mit eigenen, einfacheren Werten, alle Gebäude mit `factionOnly: "natives"`. Stufe `natives` (nur für Eingeborene), Hütte 2×2 mit 4 Bewohnern, Start 3 Hütten (etwa 12 Bewohner), höchstens 6. Grundbedürfnis Nahrung (fehlt sie, ziehen Bewohner ab wie DD-059, Betriebe stehen still). Wachstumsbedürfnisse Stoffe und Alkohol, selbst langsam hergestellt (etwa 1/3 des Bedarfs eines vollen Dorfs) und wirklich verbraucht; Barter-Nachfrage = Verbrauch − eigene Produktion − Bestand. Ohne Handel langsames Wachstum bis zur Höchstzahl, mit Handel deutlich schneller. Keine Steuern, keine Taler; Bau, Reparatur und Krieger kosten nur Holz und Nahrung. Betriebe: Fischer, Jagdhütte, Holzsammler (Wald wächst nach), Tabak- oder Gewürzfeld (2 Arbeiter, braucht Fruchtbarkeit, bei 50 % langsamer), Tabakdreher (nur Nord, 1 Rohtabak → 1 Tabakwaren), Bastfeld (überall, interne nicht handelbare Ware `bast`) und Webhütte (2 Bast → 1 Stoffe), Brauhütte (2 Nahrung → 1 Alkohol), Häuptlingshaus (Lager, Handelsplatz, Territorium, Verteidigung). Feste Startausstattung (Startgebäude, wenig Nahrung und Holz). Deterministische Bauliste nur bei genug Material (Ruinen ersetzen, Nahrung, Holzsammler, Felder, Tabakdreher, Brauhütte, Bast und Webhütte, Hütten). Lebendig mit den vorhandenen Darstellungen (DD-011, DD-013). Krieger: Start 2, feste Höchstzahl, Ersatz kostet Nahrung, Holz und einen Bewohner, keine Wiederbelebung. Platzierung nur auf Inseln mit passender Fruchtbarkeit und Wald oder Fischgründen.
  - **Anzahl und Lobby:** `MatchConfig.NativeMode` Aus / Wenige / Normal (Standard) / Viele in der Karte „World events“. Kandidaten: besiedelbar, keine Start- oder Händlerinsel, mindestens mittelgroß. Anzahl = Kandidaten / 12 (Wenige), / 7 (Normal), / 4 (Viele), mindestens 1, höchstens die Hälfte der Kandidaten (Werte in `natives.json`). Platzwahl wie `PirateNestRules.RankSites`: Mindestabstand zu Startinseln mit gelockerten Stufen, dann Verteilung, dann Küstennähe, Gleichstand nach Inselindex; nur vom Seed abhängig. Das Dorf liegt am Inselrand und teilt nie eine Insel.
  - Die mittlere KI meidet Eingeborenen-Inseln bei der Kolonienwahl, tauscht überschüssige Stoffe und Alkohol gegen fehlende Tabakwaren oder Gewürze und greift Eingeborene nie an.
- Begründung: Nutzerentscheidung (alle Regeln am 2026-12-22 im Planungschat bestätigt). Die Eingeborenen sollen sich wie in Anno 1602 anfühlen, aber die bekannten Kritikpunkte vermeiden: Handel lohnt nur früh, versteckter Kurs mit Rundungstrick, versehentliche Kriege, Dorf blockiert Fläche und lässt sich nur durch Zerstören samt Fluch loswerden.
- Betrifft: GDD §19.5, §19.6, §20.6, §33, [NativeSystem.md](design/NativeSystem.md), Feature-Matrix §2, §8, §9, §13, Neu im Rework
- Ersetzt: „Eingeborene sind nicht vorgesehen“ in der Feature-Matrix (§2, §9); erweitert DD-062 um automatische Marktwagen-Routen und Tauschhandel

### DD-082 – Steinbruch, Erzminen und Goldmine sind 2×1 Felder groß (wie in Anno 1602)
- Datum: 2026-12-22
- Status: Gültig
- Entscheidung: Steinbruch (`quarry`), Erzmine (`iron_mine`), Große Erzmine (`large_iron_mine`), Tiefe Erzmine (`deep_iron_mine`) und Goldmine (`gold_mine`) haben einen 2×1-Footprint (2 Felder breit entlang einer geraden Bergflanke, 1 Feld tief im Fels) mit 2 freien Frontfeldern davor. Bei Minen reicht eine Straßenverbindung an mindestens einem der beiden Frontfelder; Steinmetze (2×2, Reichweite 7, produzieren Ziegel) können an jedes der beiden Frontfelder eines Steinbruchs laufen.
- Begründung: Orientierung an Anno 1602, wo Steinbruch, Erzmine, Tiefe Erzmine und Goldmine jeweils 1×2 Felder am Fuß einer geraden Bergflanke belegen.
- Betrifft: `buildings.json`, `MiningRules`, `QuarryRules`, `PlacementCheck`, `GridIndex`, `BuildingMeshFactory`, Feature-Matrix §2/§5
- Ersetzt: 1×1-Bergbau-Footprint aus DD-007 und DD-008.

### DD-081 – Zufällige Brände nur bei Wohnhäusern, andere Gebäude brennen nur durch Übergreifen
- Datum: 2026-12-22
- Status: Gültig
- Entscheidung: Ein zufälliger Brand (Zündung über den Match-Seed) kann nur in einem Wohnhaus ausbrechen. Alle anderen brennbaren Gebäude, also Produktion und öffentliche Gebäude wie Feuerwehr und Arzt, fangen Feuer nur, wenn ein angrenzendes Gebäude brennt und das Feuer übergreift. Ausbreitung und Abbrennen bleiben unverändert: nach etwa 30 s auf alle Gebäude mit einem Feld in der 8er-Nachbarschaft, nach etwa 60 s Ruine. Die Freischaltung der Feuerwehr (DD-051) gilt weiter für die Zündung von Wohnhäusern.
- Begründung: Wie in Anno 1602, wo spontan nur die Holzhäuser (Siedler, Pioniere) brennen. Zufällige Brände an Produktionsgebäuden gelten in Spielerberichten als größter Frustpunkt, weil sie die Warenkette unterbrechen (z. B. Anno 1800, Fabrikexplosionen).
- Betrifft: GDD §19.1, Feature-Matrix §13 („Feuer“), `FireRules.CanRandomlyIgnite`, `FireSystem`
- Ersetzt: Zündumfang „jedes fertige Gebäude außer Kontor, Straßen, Brücken, Kai und Feldern“ aus DD-049. Ausbreitung, Abbrennen und Feuerwehr bleiben gültig.

### DD-080 – Holzfäller pflanzt auf Wunsch automatisch Bäume im Umkreis
- Datum: 2026-12-22
- Status: Gültig
- Entscheidung: Jeder Holzfäller (und das Piraten-Holzfällerlager) hat einen eigenen Schalter `AutoPlant` (Befehl `setAutoPlant`, Standard aus). Ist er eingeschaltet, pflanzt der Arbeiter automatisch und kostenlos Bäume auf freien, bebaubaren Nicht-Strand-Kacheln in seinem Einzugsgebiet, sobald kein ausgewachsener Baum zum Fällen bereitsteht. Fällen hat immer Vorrang vor dem Pflanzen; ein Pflanzgang liefert kein Holz. Das manuelle Bäume-Pflanzen durch den Spieler (DD-011) bleibt zusätzlich erhalten.
- Begründung: Der Spieler kann gezielt pro Forsthaus entscheiden, ob freie Flächen aufgeforstet werden sollen, ohne unerwünscht Weide- oder Bauflächen zuzupflanzen.
- Betrifft: GDD §8.1, §8.18, DD-011
- Ersetzt: Den Satz aus DD-011, dass der Förster nicht selbst pflanzt.

### DD-079 – Gemeinsame Lobby vor dem Spielstart mit Platzwahl und Zuschauern
- Datum: 2026-12-21
- Status: Gültig
- Entscheidung:
  - **Lobby vor dem Start:** Spieler verbinden sich mit dem Host, bevor die Partie startet, und können sich in der Lobby unterhalten. TCP und Steam nutzen dieselbe Lobby im Spiel; Steam dient nur zum Finden und Einladen.
  - **Einstellungen:** Der Host darf in der Lobby alles ändern (Karte, Regeln, Plätze). Gäste sehen die Einstellungen live, können sie aber nicht ändern.
  - **Max. Verbindungen:** Der Host legt fest, wie viele Verbindungen insgesamt erlaubt sind (inklusive Zuschauer, 2–16).
  - **Platzwahl:** Wer beitritt, ist zuerst Zuschauer. Ist ein vom Host als Spielerplatz definierter Platz frei, wird er automatisch zugewiesen; man kann jederzeit auf einen anderen freien Platz wechseln oder zu den Zuschauern zurück. Ist kein Platz frei, wartet man, bis einer frei wird, oder schaut die Runde zu.
  - **Zuschauer:** Wer beim Start keinen Platz hat, ist für die ganze Runde Zuschauer. Plätze werden nur in der Lobby gewählt; während der Partie übernimmt kein Zuschauer einen frei gewordenen Platz. Zuschauer dürfen auch einer laufenden Partie beitreten, solange die max. Verbindungen nicht erreicht sind. Sie sehen die ganze Karte, geben keine Befehle und chatten in „Alle“ sowie unter sich („Team“ = Zuschauer).
  - **Host:** Der Host belegt selbst einen Platz (Geschwindigkeit und Speichern bleiben beim Host), kann aber jeden wählen.
  - **Start:** Leere offene Plätze werden nach Bestätigung geschlossen. Bei Spielständen bleiben leere Plätze reserviert und unbesetzt.
  - **Mehrspieler-Spielstände** öffnen dieselbe Lobby mit gesperrten Einstellungen; die gespeicherten Spieler sind die Plätze. Spieler werden über Steam-ID, sonst über den Namen automatisch zugewiesen und können wechseln. Beim Start übernimmt der Platz Name und Steam-ID des neuen Spielers.
  - Wer die Lobby verlässt, gibt seinen Platz sofort frei; die Reservierung aus DD-078 gilt erst ab Spielstart.
- Begründung: Nutzerentscheidung; alle sollen sich vor dem Start in der Lobby unterhalten und ihren Platz selbst wählen können.
- Betrifft: GDD §22.4, §22.6, §22.8, [Multiplayer.md](technical/Multiplayer.md), Feature-Matrix §15 und Neu im Rework
- Ersetzt: Steam-Lobby mit Bereitschaftsflag und Lobby-Chat über Steam (DD-078), direkte Partien ohne Lobby, Zuordnung gespeicherter Spieler nur über die Steam-ID (GDD §22.8)

### DD-078 – Chat mit Alle/Team/Privat, Wiederverbinden mit reserviertem Platz und Lobby-Option „Bei Verbindungsabbruch“
- Datum: 2026-12-21
- Status: Gültig
- Entscheidung:
  - **Chat:** Im Spiel gibt es die Kanäle **Alle**, **Team** und **Privat** (Flüstern an einen Spieler). Der Host leitet alle Nachrichten weiter; der Absender ergibt sich aus der Verbindung. Nachrichten sind höchstens 200 Zeichen lang, Steuerzeichen werden entfernt, höchstens 5 Nachrichten pro 5 Sekunden je Spieler. Team = gleiches `Team` im Slot, KI zählt nicht. Systemzeilen melden Beitritt, Verbindungsverlust, Rückkehr, Verlassen, Rauswurf, Pause und Fortsetzen. Der Chat ist Sitzungsdaten: nicht Teil der Simulation, nicht im Spielstand. Die Steam-Lobby hat einen Lobby-Chat; direktes TCP hat keine Lobby und nutzt den Spiel-Chat während „Warte auf Mitspieler“.
  - **Wiederverbinden:** Verliert ein Spieler die Verbindung, bleibt sein Platz reserviert. Der Client versucht es automatisch erneut (sichtbares Overlay mit Versuchszähler, „Jetzt erneut versuchen“, „Zum Hauptmenü“). Ein Wiederverbindungs-Token (TCP) oder die Steam-ID holt genau den eigenen Platz zurück; reservierte Plätze werden nie an andere vergeben. Wer freiwillig geht, kann ebenfalls zurück, ohne dass pausiert wird. Wer vom Host entfernt wurde, verliert sein Token.
  - **Lobby-Option „Bei Verbindungsabbruch“** (`DisconnectPolicy`): **Pausieren und warten** (Standard) oder **Weiterlaufen**. Beim Pausieren läuft ein sichtbarer Countdown von 90 Sekunden; danach entscheidet der Host „90 s länger warten“ oder „Ohne <Name> fortsetzen“. Der Platz bleibt in beiden Fällen reserviert.
- Begründung: Nutzerentscheidung; Chat und Wiederverbinden sollen sich für echte 2–10-Spieler-Partien gut anfühlen und verständlich sein.
- Betrifft: GDD §22.4, §22.9, [Multiplayer.md](technical/Multiplayer.md), Feature-Matrix §15
- Ersetzt: „Automatischer Reconnect während einer laufenden Partie wird separat evaluiert“ (GDD §22.9)

### DD-077 – Triumphbogen pro besiegtem Gegner, Rechtsklick-Angriff von Einheiten auf Schiffe, Minimap-Befehle für Einheiten
- Datum: 2026-12-21
- Status: Gültig
- Entscheidung:
  - **Triumphbogen** (`triumphal_arch`, wie Anno 1602 Belohnung pro besiegtem Gegner): Wird ein Spieler besiegt (`PlayerDefeated`), erhält jeder Spieler, der mindestens eine Siedlung dieses Gegners erobert hat, einen Triumphbogen-Anspruch (`PlayerState.TriumphalArchCredits`, Meldung `TriumphalArchUnlocked`). Man darf höchstens so viele Bögen besitzen wie Ansprüche; ein abgerissener Bogen darf neu gebaut werden. 1×3 Felder (Anno), 1000 Taler, 20 Ziegel, 5 Werkzeug, kein Unterhalt. Wirkung: +100 Punkte je fertigem Bogen in der Punktzahl-Komponente „Siege“, sonst Zierde.
  - **Schiffsangriff per Rechtsklick:** Musketiere und Kanoniere (`canAttackShips`) greifen ein feindliches Schiff per Rechtsklick gezielt an (`attackShipUnits`); sie laufen zum nächsten Uferpunkt in Reichweite und folgen dem Schiff entlang der Küste. Ist kein Uferpunkt in Reichweite, warten sie an der nächsten Küstenstelle. Nahkämpfer in der Auswahl laufen mit, feuern aber nicht. Gewählte Schiffe greifen dasselbe Ziel an.
  - **Minimap:** Rechtsklick auf die Minimap oder große Karte befehligt die ganze Auswahl wie ein Bodenklick in der Welt (Einheiten laufen, beladene Transporter laden aus, Schiffe fahren; Shift hängt an, Alt patrouilliert).
- Begründung: Nutzerauftrag (offene Punkte aus DD-071..076 schließen); Werte im Sinne von Anno 1602 delegiert.
- Betrifft: GDD §11.12, §17.5, §18.3, [MilitarySystem.md](design/MilitarySystem.md), Feature-Matrix §16
- Ersetzt: „Triumphbogen kommt später“ in DD-073/MilitarySystem.md

### DD-076 – Wachturm schießt auf Landeinheiten, darf ins Inland, Unterhaltsstaffel gegen Turm-Spam
- Datum: 2026-12-21
- Status: Gültig
- Entscheidung: Der Spieler-Wachturm (Werte aus DD-069 bleiben) darf auch im Inland stehen und schießt außer auf feindliche Schiffe auch auf feindliche Landeinheiten. Zielwahl: zuerst die Einheit oder das Schiff, das zuletzt ein eigenes Gebäude oder eine eigene Einheit im eigenen Gebiet angegriffen hat, sonst das nächste feindliche Ziel; Gleichstand → kleinere ID. Ab dem 9. eigenen Wachturm erhöht jeder weitere Turm den Unterhalt aller eigenen Türme um 10 % (Faktor 1 + 0,1 × (Anzahl − 8); Baustellen und Ruinen zählen nicht). Burgen schießen nicht (wie Anno 1602); Türme verteidigen. Regeln in [MilitarySystem.md](design/MilitarySystem.md).
- Begründung: Nutzerentscheidung zum vollen Landmilitär (DD-071); die Werte hat der Nutzer delegiert („im Sinne von Anno 1602 und des Spielspaßes“). Türme sollen auch Land verteidigen und Eroberungen blockieren (DD-073), ohne dass sich eine Insel mit Türmen zupflastern lässt.
- Betrifft: GDD §11.10, §17.6, [MilitarySystem.md](design/MilitarySystem.md), [PirateSystem.md](design/PirateSystem.md), Feature-Matrix §11
- Ersetzt: aus DD-069 „küstennah“ und „schießt nur auf feindliche Schiffe“

### DD-075 – KI verteidigt nur
- Datum: 2026-12-21
- Status: Superseded by DD-133
- Entscheidung: Die mittlere KI nutzt das Landmilitär in diesem Stand nur zur Verteidigung. Bei Krieg oder Bedrohung (feindliche Einheiten oder Truppentransporter innerhalb von 20 Feldern um eigene Inseln) und vorhandenen Waffen oder Geld baut sie eine Burg auf der Heimatinsel, bildet eine Garnison aus (4 + 1 je 150 Einwohner, höchstens 16), kauft Schwerter beim Händler, wenn sie keine eigene Produktion hat, schickt die Garnison gegen Belagerer an ihren Kontoren und Verwundete unter 40 % HP zum Heilen. Sie greift nicht an und lädt keine Truppen auf Schiffe. Alles über dieselben Befehle wie Menschen.
- Begründung: Nutzerentscheidung; die Werte hat der Nutzer delegiert.
- Betrifft: GDD §17, §21.4 (Military AI), [MilitarySystem.md](design/MilitarySystem.md), Feature-Matrix §11, §12
- Ersetzt: –

### DD-074 – Freie Landnavigation mit Einheitenradius, auch für den Marktwagen
- Datum: 2026-12-21
- Status: Gültig (Ruinen: DD-159, Durchgang breiter Tore: DD-161)
- Entscheidung: Landeinheiten und der Marktwagen bewegen sich auf kontinuierlichen Positionen statt Feld für Feld. Gesucht wird mit 8-Nachbar-A* auf dem Kachelraster ohne Ecken-Abschneiden, danach werden die Wegpunkte mit String-Pulling und Radius geglättet, sodass schräge Wege gerade Linien ohne Treppen sind. Jede Einheit hat einen Radius (DD-071), Gruppen laufen in Formation mit dem Tempo der langsamsten Einheit, Separation über die Summe der Radien. Gebäude, Fels, Flüsse ohne Brücke, Wasser, Mauern und geschlossene Tore sperren; offene Tore nur für Besitzer und Verbündete. Wege nutzen ihr Tempo (DD-058), Wald bremst Einheiten auf 75 %. Der Marktwagen (Radius 0,4) nutzt dieselbe Navigation auf seiner Insel und dreht weich. Im Client sitzen Einheiten, Wagen, Auswahlringe, Zielmarker und Formationsvorschau auf der Geländehöhe, und Klicks treffen die echte Geländeoberfläche. Regeln in [LandNavigation.md](design/LandNavigation.md).
- Begründung: Nutzerentscheidung (freie Bewegung mit Radius, Inselhöhe für Marker, Ringe und Picking, Marktwagen auf derselben Navigation). Steuerung nach dem Vorbild Age of Empires II (GDD §18.1).
- Betrifft: GDD §18.5, §28.10, [LandNavigation.md](design/LandNavigation.md), Feature-Matrix §8, Neu im Rework
- Ersetzt: aus DD-062 die feldweise Bewegung des Marktwagens (Wegregeln, Tempo und alles andere bleiben)

### DD-073 – Eroberung durch Einnahme des Kontors
- Datum: 2026-12-21
- Status: Gültig
- Entscheidung: Eine fremde Siedlung wird erobert, indem Landeinheiten ihr Kontor einnehmen. Nur zwischen Spielern im Krieg, nicht im Friedensmodus, nie bei Piraten (Piratengebäude bleiben nur zerstörbar). Fortschritt 0–100 pro Kontor: Eigene Einheiten im Umkreis von 4 Feldern um das Kontor-Footprint füllen ihn um (1,0 + 0,5 × (n − 1)) pro Sekunde, höchstens 4 pro Sekunde. Blockiert, solange Einheiten des Verteidigers oder seiner Verbündeten im Umkreis von 6 Feldern stehen oder ein intakter Wachturm, eine Burg oder Festung des Verteidigers innerhalb von 12 Feldern steht; blockiert oder ohne Angreifer fällt der Fortschritt um 2 pro Sekunde. Bei 100 wechselt die ganze Siedlung den Besitzer (alle Gebäude der Siedlung, Bewohner, Insellager, Marktplätze, Marktwagen, Handelsangebote); fremde Einheiten auf der Insel bleiben. Spieler-Kontore, Wohnhäuser und Betriebe sind nicht angreifbar. Ein Spieler ohne Siedlung, Schiff und Landeinheit ist besiegt. Jede eroberte Siedlung bringt +50 Punkte (Komponente „Siege“). Der Triumphbogen kommt später. Regeln in [MilitarySystem.md](design/MilitarySystem.md).
- Begründung: Nutzerentscheidung (Einnahme-Leiste statt Bau auf der Ruine); die Werte hat der Nutzer delegiert. Die Einnahme ist verständlicher, gibt klare Rückmeldung und lässt dem Verteidiger Zeit zu reagieren.
- Betrifft: GDD §4.5, §17.5, §20.7, §33 („Exact Territory Capture Rules“), [MilitarySystem.md](design/MilitarySystem.md), Feature-Matrix §3, §11, §16
- Ersetzt: die offene GDD-Annahme „Die exakten Regeln für den Verlust und die Übernahme von Gebieten werden separat definiert“ (§4.5)

### DD-072 – Truppentransporter und automatisches Verladen
- Datum: 2026-12-21
- Status: Gültig
- Entscheidung: Neues Schiff `troop_transport` (kleine Werft, ab 200 Siedlern, 1 Laderaum × 50 t, 12 Truppenplätze, 100 HP, Tempo 3,15, keine Kanonen, Unterhalt 15, Bau 1200 Taler, 25 Holz, 10 Werkzeug, 7 Stoffe, 60 s). Truppenplätze (`unitCapacity`): kleines Kriegsschiff 4, großes Kriegsschiff 8, Handels- und Piratenschiffe 0; Kavallerie und Kanoniere belegen 2 Plätze. Rechtsklick mit Einheiten auf das eigene Schiff: Gesucht wird im Umkreis von 40 Feldern um den Schwerpunkt der Einheiten die beste Verladestelle (schiffbares Wasserfeld neben begehbarem Land der Einheiten; Bewertung Fahrzeit des Schiffs + größte Laufzeit der Einheiten, eigener Kai oder Kontor-Steg −30 %); das Schiff fährt hin, die Einheiten laufen hin und steigen ein (Schiff ≤ 2,5 Felder von der Stelle, Einheit ≤ 1,5 Felder vom Schiff, bis zu 4 pro Sekunde). Ist das Schiff voll, bleiben die übrigen mit der Meldung `EmbarkShipFull` stehen. Rechtsklick auf Land mit gewähltem Transporter: Er fährt zur Anlandestelle nächst dem Ziel, die Einheiten steigen aus und laufen in Formation zum Ziel; unerreichbare Ziele werden abgelehnt. Sinkt ein Schiff, sterben die Truppen an Bord. Regeln in [MilitarySystem.md](design/MilitarySystem.md).
- Begründung: Nutzerentscheidung (eigenes Truppentransportschiff, Kriegsschiffe tragen wenige Einheiten, Handelsschiffe keine); die Werte hat der Nutzer delegiert.
- Betrifft: GDD §13.2, §17.5, §18.3, [MilitarySystem.md](design/MilitarySystem.md), Feature-Matrix §11, Neu im Rework
- Ersetzt: –

### DD-071 – Landmilitär im vollen Umfang mit Konterkreis
- Datum: 2026-12-21
- Status: Gültig (Stadttor 2×2 ersetzt durch DD-161)
- Entscheidung: Landmilitär wie in Anno 1602 mit vier Einheiten, Werte in `units.json` (Startwerte):
  - Infanterie (`infantry`): 100 HP, 10 Schaden, 1 s, Reichweite 1,2, Tempo 1,6, Radius 0,3, 3 Schwerter + 40 Taler, Unterhalt 5, ab 200 Siedlern.
  - Kavallerie (`cavalry`): 90 HP, 12 Schaden, 1 s, Reichweite 1,2, Tempo 2,6, Radius 0,4, 3 Schwerter + 80 Taler, Unterhalt 8, ab 200 Siedlern, ×2,0 gegen Kanoniere, 2 Schiffsplätze.
  - Musketiere (`musketeer`): 70 HP, 14 Schaden, 2 s, Reichweite 4, Tempo 1,5, Radius 0,3, 4 Musketen + 60 Taler, Unterhalt 10, ab 400 Kaufleuten, ×1,75 gegen Kavallerie.
  - Kanoniere (`cannoneer`): 60 HP, 30 Schaden, 4,5 s, Reichweite 7, Tempo 1,1, Radius 0,4, 2 Kanonen + 100 Taler, Unterhalt 14, ab 300 Kaufleuten, ×0,4 gegen Einheiten, ×3,0 gegen Gebäude, 2 Schiffsplätze.
  - Infanterie, Kavallerie und Musketiere ×0,5 gegen Gebäude. Schaden = Grundschaden × Multiplikator, kein Zufall. Sichtweite 6 Felder (Fernkämpfer max(6, Reichweite + 1)). Höchstens 99 Landeinheiten pro Spieler inklusive Ausbildung. Formationen `block` und `line` (Abstand 0,9, Nahkampf vorne).
  - Ausbildung in Burg (3×3, 600 Taler, 3 Holz, 10 Ziegel, 4 Werkzeug, Unterhalt 55, ab 200 Siedlern, 3 pro Auftrag, 60 s pro Einheit, 600 HP), Großer Burg (4×4, 1300 Taler, 5 Holz, 18 Ziegel, 8 Werkzeug, Unterhalt 90, ab 400 Kaufleuten, 5 pro Auftrag, 45 s, 900 HP) und Festung (5×5, 2500 Taler, 8 Holz, 25 Ziegel, 12 Werkzeug, Unterhalt 130, ab 600 Aristokraten, 8 pro Auftrag, 30 s, 1400 HP) mit Waffen und Talern aus dem Lager der Insel; Burgen schießen nicht.
  - Mauer (18 Taler, 2 Ziegel, 200 HP), Tor (15 Taler, 3 Ziegel, 250 HP), Stadttor 2×2 (25 Taler, 4 Ziegel, 400 HP), alle ab 200 Siedlern; Palisade (10 Taler, 2 Holz, 80 HP) und Holztor (12 Taler, 2 Holz, 80 HP) ab 30 Siedlern. Tore offen für Besitzer und Verbündete, für Feinde Mauer; `setGateOpen` schließt für alle.
  - Heilen: Einheiten betreten einen eigenen Arzt oder eine eigene Burg (unsichtbar, Unterhalt ruht, höchstens 8 pro Gebäude) und heilen 4 % ihrer maximalen HP pro Sekunde.
  - Entlassen: Einheit verschwindet; im Gebiet einer eigenen Siedlung gehen 50 % der Waffen (abgerundet) ins Lager zurück.
  - Kampf nur bei Feindschaft (`DiplomacyRules.AreHostile`). Einheiten greifen Einheiten, Gebäude mit `Defense` und (Musketiere, Kanoniere) Schiffe an; Schiffe beschießen Einheiten mit halbem Schaden. Militärunterhalt steht in einer eigenen Finanzzeile `Military`.
  - Steuerung im Stil von Age of Empires II (Kontext-Rechtsklick, A/S/H/F, Shift-Warteschlange, Kontrollgruppen), Lebensbalken für Einheiten, Schiffe und beschädigte Gebäude.
  - Vollständige Regeln in [MilitarySystem.md](design/MilitarySystem.md).
- Begründung: Nutzerentscheidung (voller Umfang: vier Einheiten, Burg, Große Burg, Festung, Mauern, Tore, Palisaden, Heilen, Eroberung). Die Zahlen hat der Nutzer delegiert („im Sinne von Anno 1602 und des Spielspaßes“); Baukosten der Burgen nach Anno-Vorbild, ein klarer Konterkreis sorgt für gemischte Armeen.
- Betrifft: GDD §11.10, §17.2, §17.3, §17.5, §17.6, §18, [MilitarySystem.md](design/MilitarySystem.md), Feature-Matrix §5, §6, §11, Neu im Rework
- Ersetzt: die vorläufige Einheitenliste in GDD §17.2 (Swordsman, Field Cannon) und „Barracks“ in §11.10

### DD-070 – Piraten: natürliche Reviere aus Inselgewässern, Wachstum pro Ausbaustufe, robuste Nestplatzwahl, Heimatinsel-Überfälle bei Bedarf
- Datum: 2026-12-21
- Status: Gültig
- Entscheidung: Das Piratenrevier ist kein Kreis mehr, sondern folgt den Inselgewässern; vollständige Regeln in [PirateRevier.md](design/PirateRevier.md), Werte in `pirates.json`:
  - **Seezonen:** Jedes schiffbare Wasserfeld gehört zur nächsten Insel (8-Nachbar-Schritte, Gleichstand → kleinerer Inselindex), höchstens `revier.zoneMaxDistance` = 30 Felder weit; Wasser darüber hinaus ist offene See und gehört zu keinem Revier. Einmal pro Karte berechnet, nicht gespeichert.
  - **Revier:** Nestinsel plus Nachbarinseln (nächste Inselmitte zuerst), solange das Zonenwasser im Budget (`waterBudget` 36.000 × Stufenfaktor 1,0 / 1,4 / 1,85) und die Inselmitte in Reichweite (`stageMaxReach` 110 / 140 / 175 Felder) liegt. Das Revier wächst mit jeder Kontor-Ausbaustufe (Ereignis `PirateRevierExpanded`, Meldung für Spieler, die die Crew kennen).
  - **Überschneidung erlaubt:** Reviere verschiedener Crews dürfen sich frei überlappen („umkämpfte Gewässer“, auf den Karten zweifarbig schraffiert); nur dieselbe Nestinsel ist ausgeschlossen.
  - **Nestplatz mit Abstufung:** Heimatinsel-Abstand ≥ 60 außerhalb fremder Reviere → ≥ 60 mit Überschneidung → 45 → 30 → jede freie, bebaubare Insel. Spawn am Kartenrand, sonst an der nächsten offenen See im selben Gewässer. Ohne möglichen Platz wartet die Crew und meldet `PirateNoNestSite` mit Grund (`NoFreeIsland`, `NoValidSite`, `NoReachableWater`, im Debug-Menü F8 sichtbar); Nester auf besiedelten Inseln gibt es nicht.
  - **Heimatinsel-Überfall bei Bedarf:** Nebeninseln im Revier bleiben erste Wahl. Eine Heimatinsel im Revier darf überfallen werden, wenn keine ungeschützte Nebeninsel in Frage kommt und die Crew Rohstoffe braucht (Rummangel, unerfüllte Hüttenbedürfnisse oder fehlende Waren für das nächste Bauvorhaben); danach gilt pro Spieler ein Cooldown von `raid.homeRaidCooldownSeconds` = 720 s (statt 240 s). Bei aktivem Auftrag gegen den Spieler zählt die Heimatinsel wie jede andere.
  - **Crewanzahl:** Kartenseite < 400: 1, 400–519: 2, ≥ 520: 3 (große Karten bekommen 3 Crews; „Plage“ +1). Der Entwickler-Spawn (`dev.spawnPirateCrew`) darf zum Testen ungenutzte Crews über diese Grenze hinaus aktivieren.
  - Das Gerücht bleibt ein bewusst ungenauer Kreis um die Begrenzungsbox des Reviers; erst „bekannt“ zeigt die echte Form.
- Begründung: Nutzerentscheidung (Überschneidung, Wachstum pro Stufe, Heimatinsel bei Bedarf); Feinabstimmung der Werte an die Umsetzung delegiert („fair und spürbar“). Der Kreis schnitt Inseln durch, war für große Karten zu klein und weitere Crews landeten gedrängt nebeneinander.
- Betrifft: GDD §19.4, [PirateRevier.md](design/PirateRevier.md), [PirateSystem.md](design/PirateSystem.md), Feature-Matrix §13, Neu im Rework
- Ersetzt: aus DD-069 das Kreisrevier (Radius 60, nur noch Rückfall für alte Spielstände), den Nestabstand „≥ 1,6 × Revierradius“, „Heimatinseln nur bei Auftrag“ und die Crewanzahl (< 400 / 400–699 / ≥ 700)

### DD-069 – Piraten: mehrere Crews mit echter Wirtschaft, sichtbarem Revier, Überfällen, Schutzgeld und Spieler-Wachturm
- Datum: 2026-12-21
- Status: Gültig (Revier, Nestabstand, Heimatinsel-Regel und Crewanzahl ersetzt durch DD-070; Wachturm-Platzierung „küstennah“ und Ziele „nur Schiffe“ teilweise ersetzt durch DD-076)
- Entscheidung: Piraten wie in Anno 1602, aber fair und ohne „Nichts aus dem Nichts“; vollständige Regeln und Startwerte in [PirateSystem.md](design/PirateSystem.md) (Werte in `pirates.json`, alle Zahlen sind Startwerte). Kernpunkte:
  - Jede Piratencrew ist eine eigene, systemgesteuerte Fraktion (negative Besitzer-ID, kein `PlayerState`) mit eigener Kasse, eigenem Lager, Nest, Revier und Verträgen. Anzahl nach Kartenseite (< 400: 1, 400–699: 2, ≥ 700: 3; „Plage“ +1, max. 4), Ankunft gestaffelt im Abstand von mindestens 20 min. Jede Crew hat Namen, Flaggenfarbe und Wappen.
  - Lobby: `PirateMode` Aus / Normal (Standard) / Plage; „Piraten kehren zurück“ (`PirateReturns`) Immer wieder / Begrenzt (Standard, 1–10, Standard 3). Aus im Friedensmodus und in den Entwicklerszenarien außer „pirates“.
  - Erste Welle, sobald ein Spieler ≥ 250 Einwohner hat und ≥ 30 Spielminuten vergangen sind; vom nächsten Kartenrand mit 2 Piratenschiffen, 1 Siedlungsschiff und fester Startladung (40 Holz, 15 Werkzeug, 10 Nahrung, 8 Kanonen, 1500 Taler). Nur diese Startladung wird eingespeist, alles andere stammt aus echter Beute, Handel und Produktion.
  - Nestplatz deterministisch: unbesiedelte Insel, ≥ 60 Felder von jeder Heimatinsel, ≥ 1,6 × Revierradius von anderen Nestern; bevorzugt das Revier mit den meisten Nebensiedlungen und belebten Seewegen der Spieler (Balance-Nachtrag 2026-12-21), dann nahe am Schwerpunkt der Spielersiedlungen. Revier: Kreis mit Radius 60, Leine am Rand.
  - Nest mit Piratenkontor (Territorium Radius 16), eigenen Gebäuden nur für Piraten (Hütte, Fischerkate, Holzfällerlager, Schwarzbrennerei, Piratenschmiede, Palisadenturm), Bewohnerstufe `pirates` ohne Steuern, fester Bauliste und Ausbaustufen I–III (Lager, Versteck, Festung), die echte Ausbaukosten brauchen. Piratenschiffe (`pirate_ship`) werden aus dem Lager gebaut, repariert und bewaffnet.
  - Verhalten: Sicht 12 Felder, eigene erkundete Inseln, Patrouille und Jagd im Revier, Rückzug unter 35 % Lebenspunkten. Überfälle auf Spielerkontore im Revier mit Warnung bei 20 Feldern, 30 s Plündern, bis 25 % jeder Ware; bevorzugt schwach verteidigte Nebeninseln, Heimatinseln nur bei Auftrag; Abbruch bei bewaffnetem Schiff (10 Felder) oder intaktem Wachturm. Kein Beschuss anderer Küstengebäude.
  - Hehlerfahrt: Überschuss ab 300 Taler Wert wird beim Freien Händler zu dessen Preisen und Lagergrenzen verkauft, fehlendes Material für die Bauliste wird dort gekauft (auch als reine Einkaufsfahrt); unterwegs friedlich, darf das Revier verlassen. Ausbau: Stufe II ab 20 min für 700 Taler, Stufe III ab 45 min für 1500 Taler plus Ziegel (Balance-Nachtrag 2026-12-21).
  - Crew gegen Crew immer feindlich, Schaden endet bei 20 % Lebenspunkten mit Kapitulation und Ladungsübergabe; gegen Spieler gilt diese Grenze nicht.
  - Spieler: weiße Flagge (`surrenderShip`, Einstellung „Bei Piraten ergeben“, Standard an für unbewaffnete Schiffe; 3 min unantastbar), Schutzgeld (300 + 1 Taler je Einwohner, 15 min garantiert, verfällt bei Angriff), Auftrag gegen einen anderen Spieler (800 Taler, 20 min, nicht gegen das eigene Team und nicht im Friedensmodus, Ziel erfährt nur, dass es angeheuert wurde), Hehlerware zu 70 % des Händlerpreises; Nest-Interaktion nur ohne montierte Kanonen.
  - Zerstörung: Fallen Kontor und Türme, wird das Nest zur Ruine; der Spieler mit dem meisten Schaden erhält die gesamte Piratenkasse und Lagerwaren bis zur freien Ladung seiner Schiffe in der Nähe. Neugründung, solange ein Schiff genug Material trägt. Nach vollständiger Vernichtung kehrt die Crew frühestens nach 45 min mit neu gewähltem Nestplatz zurück (gemäß `PirateReturns`); das Spielerwissen über sie wird zurückgesetzt.
  - Sichtbarkeit pro Spieler und Crew: Gerücht (versetzter Kreis) bei Sichtung oder Überfall, genaues Revier nach Erkundung der Nestinsel; Anzeige in Minimap, großer Karte (Schalter, in `AppSettings` gespeichert) und Welt-Overlay, Warnung im Handelsrouten-Editor.
  - Neuer Spieler-Wachturm (küstennah – seit DD-076 auch im Inland und gegen Landeinheiten –, 2×2, 600 Taler, 8 Holz, 12 Ziegel, 4 Werkzeug, 2 Kanonen, 300 HP, Reichweite 9, ab 100 Siedlern) schießt automatisch auf feindliche Schiffe, ist reparierbar und wird zerstört zur Ruine. Schiffe können verteidigte Gebäude beschießen (`attackBuilding`, `repairBuilding`).
  - Die mittlere KI reagiert mit Wachtürmen, Bewaffnung oder Kapitulation, Schutzgeld und Meiden bekannter Reviere, über dieselben Befehle wie Menschen.
  - Bewusst später: automatisches Umfahren von Revieren, Waren über Bord werfen, Crew gegen Crew anheuern.
- Begründung: Nutzerentscheidung (gesamte Spezifikation am 2026-12-21 bestätigt, offene Fragen im Geist von Anno 1602 delegiert). Die Piraten sollen sich wie in Anno 1602 anfühlen, aber ohne Geld aus dem Nichts, ohne Allwissen und mit garantiertem Schutzgeld und sichtbarem Revier.
- Betrifft: GDD §11.10, §17.6, §19.4, §19.5, §20.6, §33, [PirateSystem.md](design/PirateSystem.md), Feature-Matrix §2, §10, §11, §13, Neu im Rework
- Ersetzt: die offene GDD-Annahme „optionale neutrale Bedrohung“ (§19.4) und den offenen Punkt „Pirates“ in §33

### DD-068 – Diplomatie-System mit Verträgen, Meinungs-Faktoren, Gegenangeboten, Reparationen, Hilfslieferungen und Friedensmodus
- Datum: 2026-12-20
- Status: Gültig
- Entscheidung: Zwischen allen Spielern gilt ein host-autorisiertes Diplomatie-System mit den Zuständen `War`, `Peace`, `TradeAgreement` und `Alliance` (Startzustand `Peace`, gleiches Team ≠ 0 dauerhaft `Alliance`). Handel an fremden Kontoren (Schiff, Handelsroute, Marktwagen) erfordert wie in Anno 1602 `TradeAgreement` oder `Alliance`; Seekampf findet nur im Zustand `War` statt. Das Verhältnis (0–100) setzt sich transparent aus expliziten Faktoren zusammen (Basis 50, aktiver Handel, Tribut, Hilfslieferungen, Verträge, Provokationen, geteilte Insel, Dreiecks-Diplomatie mit gemeinsamen Feinden/Verträgen mit Feinden) und wird im Diplomatie-Fenster als Tooltip aufgeschlüsselt. Ein `Alliance`-Partner tritt im Kriegsfall automatisch bei (Bündnispflicht, außer im Friedensmodus). KI-Spieler bewerten Angebote mit Annahme, Gold-Gegenangebot oder Ablehnung, stellen bei niedrigem Verhältnis zeitlich begrenzte Ultimaten, bieten bei klarem Kriegsvorteil Frieden gegen laufende Kriegsreparationen (`ReparationsPeace`) statt Vernichtung an und schreiben Waren-Hilfslieferungen (`DiplomaticFavorState`) an ihren Kontoren aus. In der Lobby schaltet `PeacefulMode` („Friedensmodus“) Kriegserklärungen und KI-Kriege ab.
- Begründung: Nutzerentscheidung. Diplomatie soll nach Anno-1602-Vorbild Handel und Seekampf rahmen, durch transparente Faktoren, Gegenangebote, Reparationen und Hilfslieferungen aber deutlich tiefer und nachvollziehbarer sein.
- Betrifft: GDD §16, §20.5, Feature-Matrix §1, §8, §11, §12, Neu im Rework
- Ersetzt: die vorläufige Feindschaftsregel „andere Teams pauschal feindlich“ aus DD-065/DD-067 sowie „Handel ohne Handelspakt“ aus DD-061

### DD-067 – KI-Schiffe sind angreifbar, die mittlere KI erholt sich von Schiffsverlust
- Datum: 2026-12-20
- Status: Gültig
- Entscheidung: Die Feindschaftsregel aus DD-065 gilt auch für KI-Spieler: Schiffe anderer Teams sind feindlich, gleiches Team (≠ 0) ist verbündet. Neutrale Schiffe (Besitzer 0, z. B. das Freier-Händler-Schiff) sind nie feindlich. Die mittlere KI merkt sich 600 s lang, wenn ein eigenes Schiff beschädigt wurde oder die Flotte geschrumpft ist. In dieser Zeit kauft ihr Hauptschiff beim Händler Kanonen (mit 500 Talern über der Reserve) und montiert sie. Kanonen auf der Heimatinsel lädt und montiert sie jederzeit. Ohne Schiffe stellt sie am Heimatkontor Kaufangebote für Schiffsbaumaterial (Schiff, bei fehlender Werft auch die Werft; +10 Einheiten), damit das Freier-Händler-Schiff liefert. Bestehende eigene Handelsrouten ohne Schiff bekommen das nächste freie Nicht-Hauptschiff. Weil das Freier-Händler-Schiff Standardpreise bedient, bietet die KI keine Baumaterialien (Waren aus Gebäude- oder Schiffsbaukosten) zum Verkauf an und stellt Kaufangebote für Bewohnerwaren nur, solange sie sich diese auch per Schiff leisten würde.
- Begründung: Nutzerentscheidung. KI-Schiffe sollen angreifbar sein und zurückschießen; die KI darf nach Schiffsverlust nicht dauerhaft hängen bleiben.
- Betrifft: GDD §17.4, Feature-Matrix §7, §11
- Ersetzt: die Klausel „KI-Spieler sind grundsätzlich friedlich“ aus DD-065

### DD-066 – Herumfahrendes Freier-Händler-Schiff zusätzlich zur Händlerinsel
- Datum: 2026-12-20
- Status: Gültig (Reihenfolge „reihum“ superseded by DD-125)
- Entscheidung: Pro neutraler Händlerinsel fährt zusätzlich 1 neutrales Freier-Händler-Schiff (`OwnerId = 0`, `HomeTraderId`) über die Karte und läuft reihum Spielerkontore mit passenden Angeboten im Kontor-Handelsmenü (DD-061) an. Es bedient sowohl Kaufangebote (verkauft Waren an den Spieler, wenn der eingestellte Kaufpreis mindestens dem Händler-Ankaufspreis `sellPrice` entspricht) als auch Verkaufsangebote (kauft Waren vom Spieler, wenn der eingestellte Verkaufspreis höchstens dem Händler-Verkaufspreis `buyPrice` entspricht) gegen den Lagerbestand seiner Heimat-Händlerinsel; gehandelt wird zum Angebotspreis, sodass die Standardpreise neuer Angebote genügen. Auch ohne aktive Angebote fährt das Schiff reihum von Hafen zu Hafen (bei nur einer Siedlung im Pendelverkehr über seine Heimat-Händlerinsel, ohne dort einen Anlegeplatz zu belegen), damit die Spielwelt lebendig bleibt; Häfen mit fairen Angeboten haben dabei weiterhin Vorrang. Die feste Händlerinsel bleibt vollständig erhalten und kann weiterhin direkt von Spielerschiffen angefahren werden.
- Begründung: Nach Einführung von Seekampf und Schiffsverlust (DD-065) muss ein Spieler auch ohne eigene Schiffe über sein Kontor Waren einkaufen und verkaufen können.
- Betrifft: GDD §15.4, §15.6, Feature-Matrix §8
- Ersetzt: bisherige Einschränkung „nur fester Hafen“ in der Feature-Matrix §8

### DD-065 – Kriegsschiffe, Kanonen-Montage und Seekampf
- Datum: 2026-12-20
- Status: Gültig (KI-Friedlichkeit superseded by DD-067)
- Entscheidung: Kleines Kriegsschiff (kleine und große Werft, 2 × 50 t Laderaum, max. 8 Kanonen, 220 HP, Tempo 3,3, Unterhalt 25, Bau: 1800 Taler, 35 Holz, 10 Werkzeug, 10 Stoffe, 75 s) und großes Kriegsschiff (große Werft, 3 × 50 t Laderaum, max. 16 Kanonen, 380 HP, Tempo 2,5, Unterhalt 45, Bau: 3000 Taler, 60 Holz, 15 Werkzeug, 15 Stoffe, 120 s). Kanonen (`cannons`) werden wie in Anno 1602 aus dem Schiffsladeraum montiert und demontiert (Handelsschiffe: klein max. 2, groß max. 4 Kanonen). Schaden pro Breitseite skaliert mit den montierten Kanonen (4 Schaden pro Kanone, Reichweite 8 Felder, Abklingzeit 3 s). Bis zur Diplomatie gelten menschliche Schiffe anderer Teams als feindlich (gleiches Team verbündet, Team 0 ohne Verbündete); KI-Spieler sind grundsätzlich friedlich. Bewaffnete Schiffe feuern automatisch auf feindliche Schiffe in Reichweite und unterstützen Angriffs- sowie Patrouillenbefehle. Bei 0 HP sinkt das Schiff samt Ladung und montierten Kanonen.
- Betrifft: GDD §13.2, §13.7, §17.4, Feature-Matrix §7, §11
- Ersetzt: –

### DD-064 – Wirtschaftsübersichten: Listen, Statistik, Umbenennen, Ereignisse
- Datum: 2026-12-20
- Status: Gültig
- Entscheidung: Wie in Anno 1602 gibt es eine Städte- und eine Schiffsliste mit Status und Sprung zum Ort. Städte, Schiffe und Marktwagen lassen sich umbenennen (1–32 Zeichen, ohne Steuerzeichen; alte Spielstände erhalten Standardnamen). Eine Ereignisliste (höchstens 100 Einträge, Wiederholungen innerhalb von 60 s zusammengefasst) sammelt Meldungen (Schiff fertig, Mine erschöpft, Brand, Pest, Handel) mit Sprung zum Ort. Statistik-Graphen zeigen Produktion, Verbrauch, Lager und Finanzen der letzten 30 Minuten (alle 10 Spielsekunden abgetastet, für alle Inseln oder eine Siedlung); Produktion und Verbrauch sind Schätzungen aus Rezeptrate × Effizienz × Auslastung und Bewohnerbedarf. Sie werden im Client gesammelt und nicht gespeichert. Tasten: C Städte, L Schiffe, G Statistik, N Ereignisse.
- Betrifft: GDD §26, Feature-Matrix §14
- Ersetzt: –

### DD-063 – Sonderbauten und Anno-Punktzahl
- Datum: 2026-12-20
- Status: Gültig
- Entscheidung: Denkmal (2×2, 500 Taler, 10 Ziegel, kein Unterhalt) wird baubar, wenn ein Spieler 30 Spielminuten ohne Unterbrechung mindestens 200 Bürger oder höher in Häusern mit Zufriedenheit ab 70 hatte; danach bleibt es freigeschaltet. Schloss (5×7, 5000 Taler, 15 Werkzeug, 20 Holz, 50 Ziegel, Betrieb 40, ab 1500 Aristokraten) und Kathedrale (4×6, 7500 Taler, 25 Werkzeug, 25 Holz, 70 Ziegel, Betrieb 90, ab 2500 Aristokraten, ersetzt Kirche und Kapelle im Umkreis 22) gibt es einmal pro Spieler (Baustellen zählen, Ruinen nicht); nach dem Bau dulden Aristokraten höhere Steuern: 20 Zufriedenheitspunkte, die über 30 Minuten linear abklingen, stapelbar, heben aber nur den Steuerabzug auf. „Glückliche Bürger“ werden in jedem Bevölkerungsintervall über alle Inseln gezählt; ein Fehlschlag setzt die Uhr zurück. Das Denkmal ist Infrastruktur, braucht keine Straße und brennt nicht. Die Live-Punktzahl (DD-053) zählt zusätzlich Geld (abgerundet 1 Punkt je 1000 Taler, Schulden 0) und Siedlungsfläche (1 Punkt je 100 Territoriumsfelder). Der Client führt eine lokale Bestenliste mit den 12 besten Endständen, eingetragen bei Spielende oder „Partie verlassen“. Die KI baut diese Sonderbauten nicht.
- Betrifft: GDD §11.12, §20.8, Feature-Matrix §16
- Ersetzt: DD-053 nur in der Punkteformel

### DD-062 – Marktwagen
- Datum: 2026-12-20
- Status: Gültig (feldweise Bewegung ersetzt durch DD-074)
- Entscheidung: Marktplatz und Kontor können je einen steuerbaren Marktwagen für 50 Taler anfordern (2 Laderäume à 10 t, kein Unterhalt). Er fährt über Straßen aller Spieler (2 Felder/s, Pflaster schneller) und offenes Gras, Strand oder Wald (60 %) auf derselben Insel; Wasser, Fels, Flüsse ohne Brücke, Seen und Gebäude sperren. Er lädt innerhalb von 2 Feldern um einen fertigen eigenen Marktplatz oder ein Kontor oder handelt dort an fremden Siedlungen nach deren Handelsmenü. Heimschicken geht nur in 2 Feldern Nähe seines Gebäudes; die Ladung kommt dort ins Lager, soweit Platz ist. Geht sein Heimatgebäude verloren (Abriss, Brand, aufgegebene Insel), verschwindet er samt Ladung. Die KI nutzt keine Marktwagen.
- Betrifft: GDD §15, Feature-Matrix §8
- Ersetzt: –

### DD-061 – Kontor-Handelsmenü, Handel an fremden Kontoren, Schiffsverkauf
- Datum: 2026-12-20
- Status: Gültig
- Entscheidung: Jede Siedlung hat ein Handelsmenü mit Angeboten pro Ware: Kaufen bis zu einem Höchstbestand oder Verkaufen über einem Mindestbestand, je mit eigenem Preis. Plätze nach Kontorstufe I–IV: 4/6/8/10. Preise standardmäßig wie beim Händler in derselben Richtung, erlaubt von 50 % seines Verkaufspreises bis 200 % seines Kaufpreises; Waren ohne Händlerpreis sind nicht handelbar, die Grenze liegt zwischen 0 und der Lagerkapazität. Einzelkäufe gelten ganz oder gar nicht. Schiffe aller anderen Spieler und der KI dürfen an fremden Kontoren anlegen und nach diesen Angeboten handeln, ohne Handelspakt; das Geld geht direkt zwischen den Spielern. Handelsrouten dürfen fremde Kontore anfahren und dort nur angebotene oder gesuchte Waren handeln (Laden = kaufen, Entladen = verkaufen, so viel wie möglich; fehlt ein Angebot, meldet die Route es). Schiffe können für 1 bis 1 000 000 Taler zum Verkauf gestellt und von anderen Spielern mit freiem Flottenplatz gekauft werden, wenn sie frei sind (keine Route, Befehle oder Reparatur); Ladung, Zustand und Position gehen mit. Die KI aktualisiert alle 3 Minuten ihr Handelsmenü zu Händlerpreisen: Verkauf über 80 % Lagerfüllung (behält 60 %), Kauf von Mangelwaren bis 50 t auf höchstens der Hälfte der Plätze.
- Begründung: Diplomatie fehlt noch; Handel soll trotzdem zwischen Spielern möglich sein (Nutzerentscheidung).
- Betrifft: GDD §14.3, §15.1–15.4, Feature-Matrix §3, §7, §8
- Ersetzt: Handel nur am neutralen Händler

### DD-060 – Großes Handelsschiff, große Werft, Flottenlimit, Beladung, Reparatur
- Datum: 2026-12-20
- Status: Gültig
- Entscheidung: Großes Handelsschiff (6 × 50 t, 76 % der Geschwindigkeit des kleinen, 160 Lebenspunkte, 45 Holz, 5 Stoffe, 10 Werkzeug, 1600 Taler) nur aus der großen Werft (4×4, 2800 Taler, 10 Werkzeug, 25 Holz, 6 Ziegel, Betrieb 150/30, ab 500 Kaufleuten), die auch kleine Schiffe etwa 1,8-mal schneller baut. Ein voll beladenes Schiff ist 20 % langsamer (linear). Flottenlimit: Start 4, jede Hafenmeisterei (2×2 an der Küste, 400 Taler, Betrieb 10, ab 120 Siedlern) +4, höchstens 20; Bauaufträge zählen mit, ältere Flotten über dem Limit bleiben erhalten. Hafenmeisterei kostet 400 Taler, 4 Holz, 6 Ziegel, 2 Werkzeug und braucht keine Straße. Entwickler-Schiffe ignorieren das Limit. Reparatur an einer eigenen Werft in Anlegeweite: eine volle Reparatur kostet die halben Bautaler plus Bauholz und -stoffe (kein Werkzeug), anteilig zum Schaden und aufgerundet, und dauert den fehlenden Anteil der Bauzeit der Werft; sie ruht, solange das Schiff außer Reichweite ist, und zählt nicht zum Flottenlimit.
- Begründung: Flottenlimit und Hafenmeisterei sind Nutzerentscheidungen; übrige Werte aus Anno 1602.
- Betrifft: GDD §13.2, §13.5, §13.6, Feature-Matrix §7
- Ersetzt: Kein Flottenlimit, nur kleines Handelsschiff

### DD-059 – Auswanderung und Verfall
- Datum: 2026-12-20
- Status: Gültig
- Entscheidung: Liegt die Zufriedenheit eines Hauses 120 s unter 30, ziehen pro Minute 10 % der Bewohner aus (mindestens 1), auch bis 0. Ein Haus ohne Bewohner verfällt nach 300 s zur Ruine (gezählt ab dem ersten leeren Intervall, Ruine wie nach einem Brand). Häuser mit Pest und Siedlungen ohne fertigen Marktplatz sind ausgenommen, damit neue Kolonien nicht sofort verfallen. Die mittlere KI senkt die Steuer, sobald ein Haus unter 30 fällt.
- Betrifft: GDD §5.2, §19.3, Feature-Matrix §4
- Ersetzt: Rückgang nie unter 1 Bewohner

### DD-058 – Pflasterstraßen, Plätze und Zierbaum
- Datum: 2026-12-20
- Status: Gültig (Tempo der Plätze ersetzt durch DD-150)
- Entscheidung: Pflasterstraße ab 15 Siedlern (5 Taler, 1 Ziegel pro Feld), 1,5-mal so schnell; ein eigener Feldweg wird durch Überbauen zum vollen Preis gepflastert, ein Feldweg auf Pflaster ändert nichts. Plätze I (ab 200 Siedlern), II und III (ab 250 Bürgern) kosten je 10 Taler und 2 Ziegel pro Feld (kein Werkzeug), zählen als Weg, sind 2-mal so schnell und unterscheiden sich nur im Muster. Nicht auf Strand oder Fluss. Das Tempo gilt für Lagerkarren, Marktwagen und Träger der Verarbeiter (Erntearbeiter und Steinmetze nicht); ein Schritt zählt mit dem langsameren seiner beiden Felder. Wegesuche wägt die Felder nach Tempo, solange es schnelle Wege gibt. Abriss ohne Erstattung. Zierbaum (1×1, 15 Taler, 5 s Bauzeit, kein Unterhalt, keine Straße, ab 250 Bürgern) ist reine Dekoration und brennt nicht.
- Betrifft: GDD §9.2, §11.11, Feature-Matrix §5, §16
- Ersetzt: Ein einziger Straßentyp

### DD-057 – Bodenqualität und Wassermühle
- Datum: 2026-12-20
- Status: Gültig
- Entscheidung: Inseln haben grüne und braune Bodenflecken (25–35 % von Gras und Wald, nie Strand oder Fels; faire Startinseln erhalten dasselbe Muster gedreht). Felder auf braunem Boden wachsen 1,5-mal langsamer, Bäume nicht; der Boden wird aus der Karte abgeleitet (nicht gespeichert) und im Client braun getönt. Die mittlere KI bepflanzt bei gleichem Abstand zuerst grünen Boden. Die mittlere KI kauft fehlende Bedarfsgüter beim Händler nach, gründet bei anhaltendem Mangel weitere Produktionsinseln und räumt für fehlende Stufendienste Wohnhäuser frei. Die Wassermühle macht wie die Windmühle Mehl aus Getreide (gleiche Kosten und Freischaltung) und steht wie in Anno 1602 zur Hälfte (2 Felder) auf einem geraden Flussabschnitt ohne Kurve und zur Hälfte an Land (Seen zählen nicht).
- Betrifft: GDD §3, §8, Feature-Matrix §2, §5
- Ersetzt: –

### DD-056 – Endliche Erzvorkommen, große und tiefe Erzmine, Goldminen
- Datum: 2026-12-20
- Status: Gültig
- Entscheidung: Jeder Eisenberg hat einen Vorrat (kleiner Berg 80 t, großer Berg ab 28 Felsfeldern 240 t), den seine Erzminen abbauen. Eine Erzmine lässt sich zur großen Erzmine ausbauen (ab 250 Bürgern, 1400 Taler, 25 Holz, 8 Ziegel, 12 Werkzeug), die den Vorrat um die Hälfte erhöht. Ist er erschöpft, lässt sich die Mine zur tiefen Erzmine ausbauen (ab 450 Bürgern, 1800 Taler, 30 Holz, 7 Ziegel, 15 Werkzeug), die unbegrenzt fördert (1,4 t pro Minute). Gold bleibt unerschöpflich, bis zu 8 Goldminen pro Berg. Der Bonus der großen Erzmine gilt einmal pro Berg; weitere große Minen dort bringen keinen Vorrat, führen aber zur tiefen Mine. Auf einem erschöpften Berg lassen sich keine neuen Erzminen bauen. Ausbauten kosten die Baukosten der Zielstufe, wirken sofort und behalten Gebäude und Lager. Ist ein Berg leer, melden alle Besitzer einer Mine dort „Mine erschöpft“.
- Begründung: Dreistufiger Abbau ist Nutzerentscheidung; Werte der tiefen Erzmine aus Anno 1602.
- Betrifft: GDD §8.2, §8.11, Feature-Matrix §2
- Ersetzt: Unerschöpfliche Eisenvorkommen (DD-006/DD-007 bleiben sonst gültig)

### DD-055 – Ruhekosten, Abholsperre, Auslastung, Baumaterial-Sperre
- Datum: 2026-12-20
- Status: Gültig
- Entscheidung: Stillgelegte Gebäude zahlen die Anno-Ruhekosten (`idleUpkeepPerMinute`: Erz- und Goldminen 20 statt 60, kleine Werft 20 statt 100, große Werft 30 statt 150, Kanonengießerei 25 statt 40, Steinmetz 0), ohne bekannten Wert 25 %. Werften zahlen ohne Bauauftrag weiter volle Kosten (die mittlere KI ist auf diesen Geldfluss abgestimmt). Pro Betrieb kann die Abholung durch die Lagerkarren (Kontor, Marktplatz) gesperrt werden; Träger der Verarbeiter holen weiter selbst ab. Betriebe zeigen ihre Auslastung in Prozent (gleitender Schnitt über etwa 5 Zyklen, sekündlich). Pro Siedlung lässt sich Baumaterial für Hausaufstiege sperren: Aufstiege, die Waren kosten, sind dann blockiert (Grund „Baumaterial gesperrt“), das Haus bleibt aufstiegsberechtigt.
- Betrifft: GDD §10.5, §12.3, Feature-Matrix §4, §5
- Ersetzt: Pauschal 25 % Betriebskosten im Stillstand

### DD-054 – Mittlere KI lagert Produktion aus und baut eine zweite Stadt
- Datum: 2026-12-20
- Status: Gültig
- Entscheidung: Sobald ihre Kolonien stehen, lagert die mittlere KI flächenintensive Ketten (weitere Nahrungsketten und Genussmittel) auf Kolonien aus, deren Insel sie trägt; die Heimatinsel behält Werkzeug, Dienste, Stoffe und eine Nahrungs-Grundversorgung. Findet ein Verarbeiter einer Kolonie (Goldschmied) dort keinen Platz, steht er in der Heimat und die Kolonie verschifft seine Rohstoffe. Ist die Heimatinsel voll, gründet die KI auf der freien Insel mit der meisten offenen Fläche eine zweite Stadt mit eigenen Wohnhäusern, Diensten, Fischern, Förstern und Aufstiegen; sie übernimmt die Stoffkette und die Verarbeiter (Schneider, Brennerei, Tabakwaren, Goldschmied), für die die Heimat keinen Platz mehr hat. Die Handelsroute zur zweiten Stadt bringt Baustoffe, die Bedarfsgüter ihrer Bewohner und die Rohstoffe ihrer Verarbeiter und nimmt die dort hergestellten Bedarfsgüter mit nach Hause. Fehlt in der vollen Heimat ein Bauplatz für einen Stufendienst, reißt die KI einen Block aus Wohnhäusern, doppelt abgedeckten Diensten und (sobald die zweite Stadt steht) Schaffarmen und Webereien ab. Ziel: erste Aristokraten innerhalb von 240 Spielminuten auf der Standardkarte (erreicht nach etwa 170).
- Betrifft: GDD §21.4, Feature-Matrix §12 (KI-Wirtschaft), `Ai/MediumAi.cs`, `Ai/MediumAi.Citizens.cs`, `Ai/MediumAi.City.cs`
- Ersetzt: Ausbau, Dienste und Aufstiege nur auf der Heimatinsel (DD-052 bleibt gültig).

### DD-053 – Live-Punkteliste aller Spieler über der Minimap
- Datum: 2026-12-20
- Status: Gültig
- Entscheidung: Während der Partie zeigt das HUD eine Rangliste aller Spieler mit ihren Punkten, sortiert nach Punkten, rechts über der Minimap (das Baumenü endet darüber und überlappt nicht). Punkte: fertige, nicht abgebrannte Gebäude geben 1 Punkt je 50 Baumünzen (mindestens 1); Bewohner geben je nach Stufe Pioniere 1, Siedler 2, Bürger 3, Kaufleute 5, Aristokraten 8 Punkte; jede hergestellte Ware gibt 1 Punkt. Die Punkte bilden grob den Aufwand ab und sollen nicht in Millionen ausufern. Die Punkte beeinflussen den Sieg nicht.
- Begründung: Spieler sollen live sehen, wie sie im Vergleich stehen; Gewichte richten sich nach der Schwierigkeit.
- Betrifft: GDD §26.2, Feature-Matrix „Neu im Rework“, `Systems/ScoreRules.cs`, `tiers.json` (`scorePerResident`)
- Ersetzt: –

### DD-052 – Mittlere KI nutzt die vollständige Wirtschaft und beliebig viele Produktionsinseln
- Datum: 2026-12-19
- Status: Gültig
- Entscheidung: Die mittlere KI soll die gesamte derzeit modellierte Wirtschaft selbstständig nutzen und ihre Bevölkerung bis zur höchsten verfügbaren Stufe entwickeln. Reicht die Fruchtbarkeit und die Rohstoffverfügbarkeit auf zwei Siedlungsinseln nicht aus, darf sie weitere eigene Siedlungsinseln ausschließlich nach wirtschaftlichem Bedarf anbinden; eine feste Grenze von zwei Inseln gibt es nicht.
- Begründung: Die KI soll die neuen Produktionsketten und Bewohnerstufen vollständig einsetzen und mehr als zwei Inseln nutzen, wenn dies den wirtschaftlichen Ausbau ermöglicht.
- Betrifft: GDD §21.1, §21.2, §21.4, Feature-Matrix §12
- Ersetzt: Vorherige implizite Annahme einer Hauptinsel mit höchstens einer Kolonie in `MediumAi`.

### DD-051 – Feuer erst mit freigeschalteter Feuerwehr und ausreichend großer Siedlung
- Datum: 2026-12-19
- Status: Gültig
- Entscheidung: Ein zufälliger Brand kann in einer Siedlung erst ausbrechen, wenn ihr Besitzer die Feuerwehr freigeschaltet hat und die betroffene Siedlung selbst die Bevölkerungsanforderung der Feuerwehr erfüllt. Bei der aktuellen Freischaltung sind dafür mindestens 15 Einwohner der Stufe Siedler oder höher in dieser Siedlung nötig. Eine ausreichend große andere Siedlung desselben Spielers genügt nicht.
- Betrifft: GDD §19.1, DD-049
- Ersetzt: Brandausbrüche ohne Fortschritts- und lokale Siedlungsgrößeprüfung aus DD-049.

### DD-050 – Pest: Immunität, schwächere Ansteckung, erst mit erreichbarem Arzt
- Datum: 2026-12-19
- Status: Gültig
- Entscheidung: Nach der Genesung ist ein Wohnhaus 15 Minuten gegen die Pest immun. Die Ansteckungschance pro Prüfung sinkt von 0,25 auf 0,05. Die Pest trifft nur Spieler, die den Arzt freigeschaltet haben (ab 50 Bürgern), und bei ihnen nur Häuser ab der Stufe Bürger. Pionier- und Siedlerhäuser erkranken nie und stecken niemanden an; vorher gibt es keine Pest.
- Begründung: Mit DD-049-Werten infizierte die Pest bei Siedlern in 2 Minuten alle Häuser, steckte sie nach der Genesung sofort wieder an und war ohne Arzt nicht aufzuhalten.
- Betrifft: GDD §19.2, DD-049
- Ersetzt: Ansteckungschance 0,25 und Pest ohne Immunität und ab Spielbeginn aus DD-049.

### DD-049 – Feuer und Feuerwehr, Pest und Arzt wie in Anno 1602
- Datum: 2026-12-19
- Status: Gültig
- Entscheidung: Feuer: Jedes fertige Gebäude außer Kontor, Straßen, Brücken, Kai und Feldern kann zufällig (mit dem Match-Seed) in Brand geraten. Ein Brand springt nach etwa 30 s auf benachbarte Gebäude über; nach etwa 60 s brennt das Gebäude ab. Eine Feuerwehr, die das Gebäude in ihrer Reichweite hat und per Straße verbunden ist, schickt einen Löschkarren; erreicht er den Brand, ist er gelöscht. Ein abgebranntes Gebäude wird zur Ruine: Bewohner und Waren darin sind verloren, die Ruine blockiert die Felder, bis man sie kostenlos abreißt. Pest: Zufälliger Ausbruch in einem Wohnhaus; die Seuche greift auf Wohnhäuser in der Nähe über. Infizierte Häuser verlieren laufend Bewohner und Zufriedenheit. Häuser in Reichweite eines Arztes werden nicht angesteckt, und infizierte Häuser in seiner Reichweite heilen nach kurzer Zeit. Ohne Arzt klingt die Pest erst nach längerer Zeit ab. Feuerwehr wie Anno: 2×2, 150 Taler, 5 Holz, 3 Werkzeug, Reichweite 15, ab 15 Siedlern. Arzt wie Anno: 2×2, 450 Taler, 4 Holz, 9 Ziegel, 4 Werkzeug, Reichweite 16, ab 50 Bürgern (anno-capsu „building_industry_data“). In der Lobby schaltet die Option „Katastrophen“ Feuer und Pest ab; standardmäßig ist sie an. Entwicklerszenarien schalten sie aus, außer wo sie Feuer oder Pest testen. Raten, Zeiten und Verluste sind Balancewerte in den Content-Daten.
- Begründung: Wie Anno 1602; Feuerwehr und Arzt waren bis zu Feuer und Pest zurückgestellt (DD-046).
- Betrifft: GDD §11.8, §19.1, §19.2, §19.5, §20.5
- Ersetzt: Offene Formulierung in GDD §19.1–19.2 („abhängig von definierten Bedingungen“).

### DD-048 – Verbrauch und Produktion wie in Anno 1602
- Datum: 2026-12-19
- Status: Gültig
- Entscheidung: Verbrauch und Produktionsmengen kommen so nahe wie möglich an Anno 1602 heran. Ein Spielzyklus von Anno 1602 gilt als eine Minute. Verbrauch pro Bewohner und Minute = Wert der Anno-Tabelle (anno-capsu „population_per_industry“, Angabe je 80 Einwohner) geteilt durch 80, z. B. Nahrung 0,95/80 ≈ 0,012 für alle Stufen. Produktion pro Minute nach Charlies Messreihe (anno-capsu „production_efficiency“), z. B. Fischer 0,75, Jäger 2, Forsthaus 2,8, Schaffarm 1,95 Wolle, Webstube 1,95 Stoff aus 3,9 Wolle, Zuckerrohr 2,3, Brennerei 2,5, Tabak 1,9, Tabakwaren 2,0, Gewürze und Kakao 1,4, Weingut 1,15, Baumwolle 3,1, Rinderfarm 2,3, Fleischer 2,4, Getreidefarm 3, Mühle 3, Bäckerei 3, Steinmetz 2,9, Erzschmelze 1,9, Werkzeugschmiede 1,65, Goldmine 0,75, Goldschmied 1,25, Waffen je 1,15. Verhältnisse von Rohstoff zu Ware wie Anno. Ernte-Plantagen erreichen die Rate mit der Anno-Feldzahl. Damit versorgt ein Betrieb ungefähr so viele Einwohner wie in Anno (Fischer 63, Webstube 283, Brennerei 363). Betriebskosten sind schon Anno-Werte. Die Steuern pro Bewohner sind nicht belegt und werden so abgestimmt, dass die Wirtschaft trägt.
- Begründung: Wunsch des Nutzers, Verbrauch und Produktionszeiten „möglichst nahe an Anno 1602“.
- Betrifft: GDD §6.3, §8, DD-045
- Ersetzt: Verbrauchswerte aus DD-045 (pro Haus wie vorher) und die eigenen Zykluszeiten der Betriebe.

### DD-047 – Häuser steigen ab wie in Anno 1602
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Fehlt einem Haus der Stufe 2 oder höher eine Ware oder ein Versorgungsgebäude, das für den Aufstieg in seine Stufe nötig war, länger als eine Toleranzzeit, steigt es eine Stufe ab. Die Bewohner werden auf die Höchstzahl der niedrigeren Stufe gekürzt. Kurze Lieferengpässe innerhalb der Toleranz schaden nicht. Pioniere steigen nicht weiter ab.
- Betrifft: GDD §5.7
- Ersetzt: „Häuser verlieren nur Bewohner, steigen nicht ab“.

### DD-046 – Kaufleute, Aristokraten und Freischaltungen wie in Anno 1602
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Alle fünf Stufen wie in Anno 1602. Bürger → Kaufleute braucht Kakao, Kirche und Badehaus. Kaufleute → Aristokraten braucht Kleidung, Schmuck, Hochschule und Theater. Kaufleute verbrauchen Nahrung, Stoffe, Alkohol, Gewürze, Tabakwaren und Kakao; Aristokraten Nahrung, Alkohol, Gewürze, Tabakwaren, Kakao, Kleidung und Schmuck (keine Stoffe mehr). Neue Versorgungsgebäude mit Anno-Kosten, -Größe und -Reichweite: Kirche (4×3, 1600/7/25/7, Reichweite 20, ab 150 Bürgern), Badehaus (4×3, 1200/5/19/6, 19, ab 210 Bürgern), Hochschule (3×3, 750/5/19/6, 14, ab 250 Kaufleuten), Theater (3×3, 1200/5/19/2, 19, ab 300 Kaufleuten). Hausaufstieg kostet Baumaterial wie Anno (Kaufleute 3 Holz, 9 Ziegel, 3 Werkzeug; Aristokraten 3/12/3). Alle Freischaltungen von Gebäuden und Kontorstufen folgen der Anno-1602-Tabelle (anno-capsu „building_industry_data“), z. B. Rinderfarm 30 Pioniere, Getreidekette 75 Siedler, Steinmetz 15 Siedler, kleine Werft 120 Siedler, Baumwolle und Kakao 200 Bürger, Goldmine 150 Bürger, Goldschmied 250 Kaufleute, Kontor II/III/IV ab 30 Siedlern/100 Bürgern/250 Kaufleuten. Feuerwehr, Arzt und Galgen kommen erst mit Feuer, Pest und Räubern.
- Begründung: Wunsch des Nutzers, alle Stufen, Häuser und Aufstiege „so wie in Anno 1602“.
- Betrifft: GDD §5.3, §5.5, §5.8, §11.8, DD-034, DD-044
- Ersetzt: Vorläufige Freischaltungen aus DD-044, die Kontor-Schwellen 50/150/300 Siedler aus DD-034 und die Demo-Freischaltungen aus DD-005.

### DD-045 – Bewohner pro Haus wie in Anno 1602
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Ein Haus fasst wie in Anno 1602 höchstens 2 Pioniere, 6 Siedler, 15 Bürger, 25 Kaufleute oder 40 Aristokraten. Steuern und Verbrauch pro Bewohner werden so neu abgestimmt, dass die Wirtschaft trägt.
- Begründung: Wunsch des Nutzers, die Stufen wie in Anno 1602 zu machen.
- Betrifft: GDD §5.3
- Ersetzt: DD-027, DD-042.

### DD-044 – Fehlende Produktionsketten wie in Anno 1602
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Alle noch fehlenden Produktionsketten funktionieren wie in Anno 1602, mit den Baukosten aus Anno 1602 (`docs/research/Anno1602.md`). Jagdhütte: Wild im Wald → Nahrung, ab Spielbeginn. Baumwollplantage: Baumwollfelder → Wolle (keine eigene Ware Baumwolle), die bestehende Weberei verarbeitet sie. Weingut: Rebfelder → Alkohol direkt, ohne Brennerei. Kakaoplantage: Kakaofelder → Kakao. Schneiderei: Stoffe → Kleidung. Goldmine in seltenen Goldvorkommen im Berg (wie die Eisenmine) → Gold → Goldschmiede (1 Gold → 2 Schmuck). Schwertschmiede: Eisen → Schwerter. Büchsenmacher: Eisen + Holz → Musketen. Kanonengießerei (3×3): Eisen + Holz → Kanonen. Vorläufig, bis Kaufleute, Aristokraten und Militär kommen: Kakao, Kleidung, Schmuck und Waffen haben nur den Händler als Abnehmer, und Gebäude, die Anno 1602 erst mit Kaufleuten freischaltet, werden über eine Bürgerzahl freigeschaltet.
- Begründung: Wunsch des Nutzers, die Wirtschaft soll „einfach mal gleich funktionieren wie bei Anno 1602“.
- Betrifft: GDD §8.3, §8.5–8.7, §8.10, §8.13–8.16, Feature-Matrix §2 und §5
- Ersetzt: GDD §8.5 „Cotton Plantation → Textile Fibre“ (jetzt Wolle wie in Anno 1602).

### DD-043 – Wirtshaus wie in Anno 1602
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Das Wirtshaus ist wie in Anno 1602 ein Versorgungsgebäude für Unterhaltung, das selbst keinen Alkohol verbraucht. Alkohol bleibt ein Bedarf der Bewohner, den sie über den Marktplatz bekommen (für den Aufstieg zu Bürgern nötig, DD-040). Freigeschaltet ab 50 Siedlern, Reichweite 12, Betriebskosten 15 Taler pro Minute, 3×2 Felder, Baukosten 250 Taler, 4 Holz, 6 Ziegel, 3 Werkzeug.
- Begründung: Wie in Anno 1602 (anno-capsu FAQ: Tavern ab 50 Siedlern, Reichweite 11–12, kein Warenverbrauch des Gebäudes; Alkohol im Verbrauch der Bevölkerung).
- Betrifft: GDD §5.5, §11.8, DD-040
- Ersetzt: Vorläufige Freischaltung ab 100 Siedlern und Reichweite 8 aus dem Bürger-Paket.

### DD-042 – Bürgerhaus fasst 25 Bewohner
- Datum: 2026-12-18
- Status: Superseded by DD-045
- Entscheidung: Ein Bürgerhaus (Stufe 3) fasst 25 Bewohner. Steuern und Verbrauch werden auf diesen Wert abgestimmt.
- Betrifft: GDD §5.3, DD-027
- Ersetzt: „Werte der Stufen 3–5 werden eigens abgestimmt“ für Stufe 3.

### DD-041 – Keine 50-%-Fruchtbarkeit
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Fruchtbarkeit bleibt ja/nein pro Pflanze und Insel. Die 50-%-Stufe aus Anno 1602, bei der die Hälfte der Felder verdorrt, gibt es nicht.
- Betrifft: GDD §3.3
- Ersetzt: Offene Frage zur Anno-Stufe 0/50/100 %.

### DD-040 – Aufstieg Siedler → Bürger wie GDD
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Siedler steigen zu Bürgern auf, wenn sie Alkohol und mindestens eine der Waren Gewürze oder Tabakwaren bekommen und im Einzugsbereich von Wirtshaus und Schule wohnen (zusätzlich zu Nahrung, Stoffen, Marktplatz und Kapelle). Bürger verbrauchen Nahrung, Stoffe, Alkohol, Tabakwaren und Gewürze. Neue Gebäude: Wirtshaus, Schule, Tabakplantage, Tabakverarbeitung (2 Tabak → 1 Tabakwaren), Gewürzplantage; Kosten und Flächen nach Anno 1602.
- Betrifft: GDD §5.5, §8.8, §8.9, §11.5, §11.8
- Ersetzt: Vorläufiges Progressionsmodell für Stufe 3.

### DD-039 – Klimamodus in der Lobby: Nord/Süd, zufällig oder fair
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Die Lobby bietet drei Klimamodi für die Plantagen-Fruchtbarkeiten. **Nord/Süd** wie Anno 1602: Inseln in der nördlichen Kartenhälfte können Tabak, Wein und Zuckerrohr tragen, Inseln in der südlichen Hälfte Kakao, Baumwolle und Gewürze; jede Insel bekommt eine Auswahl aus ihrer Zone. **Zufällig**: keine Zonen, jede Insel bekommt eine zufällige Auswahl aus allen Plantagenpflanzen. **Fair**: keine Zonen, jeder Spieler erreicht jede Plantagenpflanze in vergleichbarer Entfernung von seiner Startinsel. Getreide hängt in allen Modi weiter von der eigenen Inselfruchtbarkeit ab (DD-025). Der Klimamodus ist Teil der Karten-ID.
- Betrifft: GDD §3.3, §3.6, §3.7, DD-019
- Ersetzt: Reine Inselliste ohne Klimazonen.

### DD-038 – Fischerhütte braucht normales Land dahinter
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Eine Fischerhütte lässt sich nicht an einer Strandecke bauen, an der rundherum nur Strand und Wasser liegen. Mindestens ein direkt angrenzendes Feld (nicht diagonal) muss normales Land derselben Insel sein (Gras oder Wald, kein Strand, kein Fluss), auf dem eine normale Straße gebaut werden kann: frei oder schon mit eigener Straße belegt.
- Begründung: Die Hütte soll immer über eine normale Straße angebunden werden können, nicht nur über Kai.
- Betrifft: GDD §8.3, DD-015
- Ersetzt: Fischerhütte musste nur die Küste berühren.

### DD-037 – Kontor ist 3×3 mit Steg am Strand
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Das Kontor belegt 3×3 Felder. Die vordere Reihe (3 Felder an der Kaiseite) ist der Steg, die hinteren 2×3 Felder sind das Kontorgebäude. Das Gebäude muss ganz auf bebaubarem Land stehen. Der Steg liegt am Strand: Jedes Stegfeld ist Strand oder freies Meer, nie Gras, Wald oder Fels. Wie bisher liegt vor dem Steg mindestens eine Meerkachel zum Anlegen, Flüsse und Seen zählen nicht, und das Kontor rastet beim Gründen automatisch zum Wasser gedreht ein.
- Betrifft: GDD §4.2, DD-021, DD-022
- Ersetzt: Die 3×2-Grundfläche des Kontors und die Regel aus DD-022, dass die Kaireihe auch auf normalem Land stehen darf.

### DD-036 – Territorium ist kreisförmig
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Wie in Anno 1602 ist das Gebiet von Kontor und Marktplatz kreisförmig, nicht quadratisch. Die Reichweiten aus DD-035 bleiben: Kontor 16 (alle Stufen), Marktplatz 15, gemessen von der Mitte der Grundfläche zu den Feldmitten. Nie über die eigene Insel hinaus; wer zuerst baut, behält umstrittene Felder.
- Betrifft: GDD §4.3, DD-035
- Ersetzt: Quadratische Form aus DD-035.

### DD-035 – Territorium wie in Anno 1602
- Datum: 2026-12-18
- Status: Form superseded by DD-036 (Reichweiten gelten weiter)
- Entscheidung: Kontor und Marktplatz geben so viel Gebiet wie in Anno 1602: ein Quadrat um das Gebäude, Kontor Reichweite 16, Marktplatz Reichweite 15 (alle Kontorstufen gleich). Gemessen wird wie bisher von der Mitte der Grundfläche; ein Feld gehört dazu, wenn seine Mitte in jeder Achse höchstens die Reichweite entfernt ist. Das Gebiet reicht weiterhin nie über die eigene Insel hinaus, und wer zuerst baut, behält umstrittene Felder. Die Versorgungsreichweiten (Marktplatz-Einzugsbereich, Kapelle) ändern sich nicht.
- Begründung: Gleich viel Bauland wie in Anno 1602. Quelle: anno-capsu FAQ, Tabelle „Building Size and Coverage (square radius)“: Market place 15, Warehouse I–IV 16/6 (Bedeutung von „/6“ unbelegt).
- Betrifft: GDD §4.3
- Ersetzt: Kreisförmiges Gebiet mit Kontor Radius 14 und Marktplatz Radius 12.

### DD-034 – Kontorstufen I–IV mit Anno-Lagerwerten
- Datum: 2026-12-18
- Status: Gültig, Freischaltung ersetzt durch DD-046
- Entscheidung: Das Kontor lässt sich wie in Anno 1602 in vier Stufen ausbauen. Die Grundkapazität pro Ware und Insel beträgt 30 / 50 / 75 / 100 (Kontor I–IV), jede Lagererweiterung addiert weiterhin +50. Ausbaukosten wie in Anno 1602: Kontor II 180 Taler, 7 Holz, 3 Werkzeug; Kontor III 250 Taler, 4 Holz, 6 Ziegel, 4 Werkzeug; Kontor IV 250 Taler, 4 Holz, 10 Ziegel, 5 Werkzeug. Freigeschaltet wird nach Einwohnerzahl: Kontor II ab 50 Siedlern, III ab 150 Siedlern, IV ab 300 Siedlern (später auf Bürger und Kaufleute umstellbar). Startladung und Balance werden an die kleinere Grundkapazität angepasst.
- Betrifft: GDD §7.4, §11.2, DD-028
- Ersetzt: Feste Grundkapazität 100 pro Ware und Insel.

### DD-033 – Häuser holen Waren nur vom Marktplatz
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Wie in Anno 1602 erreichen Waren die Wohnhäuser nur über einen Marktplatz in Reichweite. Kontor und Lagererweiterungen versorgen Häuser nicht mehr direkt; sie bleiben Lager, Handelsplatz und Ausgangspunkt der Marktkarren.
- Betrifft: GDD §6.3, §6.4
- Ersetzt: Versorgung der Häuser aus dem Insellager über jedes Lagergebäude, auch das Kontor.

### DD-032 – Betriebe haben Arbeiterzahlen wie in Anno 1602
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Wie in Anno 1602 hat jeder Betrieb eine feste Arbeiterzahl. Sie zählt zur angezeigten Gesamt-Einwohnerzahl des Spielers (HUD, Statistik), beeinflusst aber die Produktion nicht. Freischaltungen, Steuern und Siegbedingungen zählen weiterhin nur Bewohner der Wohnhäuser. Bevölkerung wird weiterhin pro Wohnhaus aggregiert simuliert; Arbeiter sind nur ein Zählwert pro Betrieb.
- Betrifft: GDD §5.1
- Ersetzt: Betriebe ohne Arbeiterzahl.

### DD-031 – Abrechnung alle 10 Sekunden
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Steuern und laufende Kosten werden alle 10 s gebucht, angezeigt werden sie pro 60 s. Das Rework weicht damit bewusst von Anno 1602 (Abrechnung jede Minute) ab.
- Betrifft: GDD §12.6
- Ersetzt: –

### DD-030 – Schiffe haben Laderäume
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Schiffe laden in Laderäumen, nicht in einer gemeinsamen Tonnage wie in Anno 1602. Das kleine Handelsschiff hat 4 Laderäume zu je 50. Größere Schiffe bekommen mehr oder größere Laderäume.
- Betrifft: GDD §13.4
- Ersetzt: –

### DD-029 – Gebäude haben eine Bauzeit
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Gebäude brauchen 15–60 s Bauzeit; nur das Kontor und der Hausaufstieg sind sofort fertig. Das Rework weicht damit bewusst von Anno 1602 ab, wo Gebäude sofort stehen.
- Betrifft: GDD §10.3
- Ersetzt: Offene Formulierung „kurze Bauanimation oder konfigurierbare Bauzeit“.

### DD-028 – Lager wächst mit Kontor-Ausbau und Lagererweiterung
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Die Lagerkapazität pro Ware und Insel wächst auf zwei Wegen: Der Kontor-Ausbau I–IV wie in Anno 1602 hebt die Grundkapazität, jede Lagererweiterung addiert weiterhin +50. Die Werte der Kontorstufen sind noch offen.
- Betrifft: GDD §7.4, §11.2
- Ersetzt: Lagerkapazität nur über Lagererweiterungen (100 pro Ware und Insel, +50 je Erweiterung).

### DD-027 – Eigene Bewohnerzahlen pro Haus
- Datum: 2026-12-18
- Status: Superseded by DD-045
- Entscheidung: Ein Haus fasst 8 Pioniere oder 15 Siedler, nicht 2 und 6 wie in Anno 1602. Die Werte für Bürger, Kaufleute und Aristokraten werden eigens abgestimmt.
- Betrifft: GDD §5.3
- Ersetzt: –

### DD-026 – Kontor lässt sich auf leerer Insel abreißen
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Wie in Anno 1602 lässt sich ein Kontor abreißen, sobald auf der Insel keine anderen eigenen Gebäude mehr stehen. Damit gibt der Spieler die Insel auf.
- Betrifft: GDD §4.2
- Ersetzt: Kontor kann nicht abgerissen werden.

### DD-025 – Getreide braucht Fruchtbarkeit
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Die Getreidefarm braucht weiterhin eine Insel mit Getreide-Fruchtbarkeit. Anders als in Anno 1602 wächst Korn nicht überall. Weiden für Rinder und Schafe gehen weiterhin überall.
- Betrifft: GDD §3.3
- Ersetzt: –

### DD-024 – Startkapital 8.000 Taler
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Das Standard-Startkapital beträgt 8.000 Taler, „Reich“ 20.000; in der Lobby frei überschreibbar. Das Rework weicht damit bewusst von Anno 1602 (10.000, auf „leicht“ 20.000) ab.
- Betrifft: GDD §4.1
- Ersetzt: –

### DD-023 – Minimap dreht sich mit der Kamera
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Die Minimap ist immer wie die Kamera ausgerichtet: Die Blickrichtung der Kamera zeigt auf der Minimap nach oben, rechts auf dem Bildschirm ist rechts auf der Minimap. Dreht der Spieler die Kamera (Q/E), dreht sich die Minimap mit. Bei der Standardausrichtung (45°) erscheint die Karte als Raute; das Kamerafeld ist ein achsparalleles Rechteck. Klicks und Rechtsklicks auf die Minimap werden entsprechend zurückgerechnet.
- Begründung: Man erkennt auf der Minimap leichter, wo man sich befindet und in welche Richtung man sich bewegt.
- Betrifft: GDD §26 (Kamera, Minimap-Navigation)
- Ersetzt: Nordausgerichtete Minimap

### DD-022 – Kai des Kontors darf ins Wasser ragen
- Datum: 2026-12-18
- Status: Superseded by DD-037 (Steg im Meer bleibt erlaubt); Darstellung als Holzsteg superseded by DD-095
- Entscheidung: Wie der Anlegesteg in Anno 1602 darf die vordere Reihe des Kontors (Kaireihe, 3 Kacheln) auf Land, Strand oder Meer stehen. Die hintere Reihe (3 Kacheln) muss normales bebaubares Land sein. Der Kai muss am Meer liegen: Mindestens eine Kachel der Kaireihe ist Meer, oder alle Kacheln vor der Kaireihe sind Meer. Vor dem Kai liegt mindestens eine Meerkachel zum Anlegen. Flüsse und Seen zählen nicht als Meer. Kai-Kacheln im Wasser sperren den Schiffsverkehr und werden als Holzsteg auf Pfählen dargestellt. Das Kontor rastet weiterhin automatisch zum Wasser gedreht ein.
- Begründung: Mehr Bauplätze an schrägen, gestuften Küsten, an denen hinter dem Kai noch drei normale Bauplätze liegen.
- Betrifft: GDD §4.2, DD-021
- Ersetzt: Die Bedingung aus DD-021, dass das ganze Kontor auf Land steht und alle Kacheln vor der Kaiseite Meer sind.

### DD-021 – Kontor steht immer mit dem Kai zum Wasser
- Datum: 2026-12-18
- Status: Gültig, Platzierungsbedingung erweitert durch DD-022
- Entscheidung: Wie in Anno 1602 lässt sich das Kontor nur so gründen, dass seine Kaiseite (lange Vorderseite mit Kran und Kisten) zum Wasser zeigt. Jede Kachel direkt vor der Kaiseite muss schiffbares Wasser sein. Beim Gründen rastet das Kontor automatisch an der nächsten passenden Küstenstelle ein und dreht sich zum Wasser; freies Drehen gibt es nicht. Wo mehrere Wasserseiten möglich sind (Landspitze), wechselt R zwischen ihnen. Schiffe legen vor der Kaiseite an.
- Betrifft: GDD §4.2, DD-001, DD-015
- Ersetzt: Freie Drehung des Kontors, das nur die Küste berühren musste.

### DD-020 – Keine Bäume auf Strand
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Bäume lassen sich nur auf Gras und gerodetem Wald pflanzen, nicht auf Strand. Strand bleibt wie in DD-015 Küstengebäuden und dem Kai vorbehalten. Felder brauchen weiterhin Gras.
- Betrifft: GDD §8.1, DD-011, DD-015
- Ersetzt: Technische Annahme, dass Bäume auch auf Strand wachsen.

### DD-019 – Inselgrößen wie Anno 1602, 1–10 Spieler und frei wählbare Weltgröße
- Datum: 2026-12-18
- Status: Gültig
- Entscheidung: Die Inselklassen folgen den fünf Größen von Anno 1602 (Rahmen lit 30×30, mit 40×40, med 50×52, big 70×60, lar 100×90 Kacheln, geschätzt rund 60 % Land): Winzig ca. 350–550, Klein ca. 700–1000, Mittel ca. 1200–1700, Groß ca. 2100–2900, Riesig ca. 4600–6200 Landkacheln. Die Lobby wählt kleinste und größte Klasse aus diesen fünf Stufen. Die Startinsel hat die Klasse Groß (außer beim gemeinsamen Start auf einer riesigen Insel). Generierte Karten gibt es für 1 bis 10 Spieler; auch allein kann man eine extrem große Welt mit sehr vielen Inseln erzeugen. Riesige Inseln liegen nicht mehr nur in der Kartenmitte, es können mehrere über die Karte verteilt sein. Die Weltgröße stellt man über die Inselanzahl ein: „Auto“ leitet sie sinnvoll aus der Spielerzahl ab (4 Spieler ≈ 20 Inseln wie Anno 1602), sonst eine feste Zahl von 6 bis 80 Inseln; die Kartenfläche folgt daraus, bis etwa 1000×1000 Kacheln. Faire Karten mit 5–10 Spielern haben kachelgenau identische Startinseln (Form, Berge, Flüsse, nur um 90° gedreht), gleiche Abstände zu den Nachbarn und gleich viel Rohstoff- und Ackerland in der Nähe; die übrige Welt ist nicht gespiegelt. Sehr große Karten dürfen länger generieren (Richtwert bis etwa 1,5 s). Nachtrag: Ist die größte erlaubte Klasse kleiner als Groß, schrumpft die Startinsel mit auf diese Klasse (mit entsprechend weniger Wald und Bauland). Beim gemeinsamen Start wächst das gemeinsame Festland mit der Spielerzahl (rund 2300 Land je Spieler, bei 4 Spielern bis etwa 9200, also größer als Riesig), sodass jeder so viel Platz hat wie auf einer eigenen Startinsel. Alle generierten Karten sind quadratisch. Solo „Auto“ erzeugt 60 Inseln; Lobby-Standard: Inseln Auto, Klassen Winzig bis Groß.
- Begründung: Bauland soll sich wie in Anno 1602 anfühlen; große Runden und Solo-Spiele auf riesigen Welten.
- Betrifft: GDD §3.1, §3.6, §3.7, §4.1, DD-018
- Ersetzt: Inselklassen Klein/Mittel/Groß/Riesig mit 150–499/500–1099/1100–2399/4400–7000 Land, Startinsel 1100–1800 Land, 2–4 Spieler, riesiger Kontinent immer in der Mitte, Kartengröße fest je Klassenkombination (DD-018).

### DD-018 – Spannende Inselformen, Größenklassen und Seen mit Mindestgröße
- Datum: 2026-12-18
- Status: Gültig, runde Seeform und „Kleine Inseln haben keine Seen“ superseded by DD-166, Größenklassen, Lobby-Grenzen und Kontinent in der Mitte teilweise superseded by DD-019
- Entscheidung: Der Kartengenerator erzeugt neben rundlichen Inseln auch spannende, an Anno 1602 angelehnte Inselformen: Bucht/Hufeisen, Halbinseln/Landzungen, Doppelinsel/Hantel, Sichel/langgezogen und weitere interessante Typen. Inseln bleiben immer spielbar (Landzungen und Landbrücken breit genug zum Bauen, keine wilden Fransen). In der Lobby stellt man die kleinste und die größte erlaubte Inselgröße als Größenklassen ein: Klein, Mittel, Groß, Riesig; die Einstellung ist Teil der Karten-ID. Eine riesige Insel bietet bis zu 4 Spielern problemlos Platz zum Bauen nebeneinander. Ist Riesig erlaubt, können mehrere Spieler auf derselben riesigen Insel starten (Häfen weit auseinander, faire Abstände), zusätzlich gibt es neutrale riesige Inseln zum Expandieren. Seen haben eine Mindestgröße und eine runde, organische Form; ihre Größe wächst mit der Insel: mittel 12–20, groß 18–30, riesig 25–45 Kacheln. Kleine Inseln haben keine Seen. Lobby-Grenzen: kleinste Insel Klein, Mittel oder Groß; größte Insel Mittel, Groß oder Riesig; Standard Klein bis Groß. Ist die größte Klasse Mittel, sind auch die Startinseln mittelgroß (etwas weniger Land, Wald und Bauland). Ist Riesig erlaubt, liegt immer ein riesiger Kontinent in der Kartenmitte; ein eigener Lobby-Schalter „Gemeinsamer Start“ legt fest, ob die Spieler dort zusammen starten (sonst bleibt er neutral). Auf einem fairen gemeinsamen Kontinent bekommt jeder Spielersektor eine eigene kleine Händlerinsel; Flüsse auf riesigen Inseln: 1–2 je Spielerbereich, keiner schneidet einen Spielerbereich quer durch. Die Karte Four Isles wird mit einem richtigen See neu generiert.
- Betrifft: GDD §3.1, §3.4, §3.6, §4.4, DD-016, DD-017
- Ersetzt: Seen mit 3–9 Kacheln (DD-017, technische Annahme); nur rundliche Inselformen mit festen Größen je Inselart.

### DD-017 – Flüsse entspringen am Berg, im See oder queren die Insel
- Datum: 2026-12-18
- Status: Gültig, Flüsse von Küste zu Küste superseded by DD-166
- Entscheidung: Jeder Fluss hat einen sichtbaren Ursprung. Er entspringt entweder am Fuß eines Gebirges und fließt ins Meer, oder er fließt aus einem kleinen See auf der Insel ins Meer, oder er schneidet die ganze Insel von Küste zu Küste durch. Ein Fluss darf nie mitten auf der Insel aus dem Nichts entstehen oder im Nichts enden. Technische Annahmen bis zu einer weiteren Entscheidung: Ein See ist ein eigenes Gelände, nicht bebaubar, nicht begehbar, ohne Brücke und ohne wirtschaftlichen Nutzen; die Flussanzahl je Inselgröße aus DD-016 gilt weiter.
- Betrifft: GDD §3.4, §3.6, DD-016
- Ersetzt: Flussquellen im Inselinneren ohne Berg oder See (DD-016, Kartengenerierung).

### DD-016 – Flüsse auf Inseln mit Holzbrücke
- Datum: 2026-12-17
- Status: Gültig
- Entscheidung: Wie in Anno 1602 können Inseln kleine Flüsse haben. Ein Fluss ist ein eigenes Gelände, eine Kachel breit, und fließt aus einem Gebirge oder dem Inselinneren ins Meer. Schiffe können nicht hineinfahren, Gebäude und normale Straßen dürfen nicht darauf stehen, und die Insel bleibt eine zusammenhängende Insel. Straßen queren einen Fluss nur über die Holzbrücke, einen neuen Straßentyp, der kachelweise nur auf Flusskacheln gebaut wird und wie in Anno 1602 10 Taler und 2 Holz je Feld kostet. Die Brücke zählt im Wegenetz wie eine Straße; Fußgänger und Karren queren Flüsse nur über Brücken. Die Anzahl der Flüsse hängt zufällig von der Inselgröße ab: kleine Inseln 0–1, mittlere 0–2, große 0–3. Es soll beides geben: faire, gespiegelte Karten, auf denen gespiegelte Inseln genau dieselben Flüsse haben, und zufällige Karten, auf denen alle Varianten möglich sind, damit Spielrunden möglichst unterschiedlich werden. Flüsse haben vorerst keinen wirtschaftlichen Nutzen (keine Fischerei, keine Fruchtbarkeit).
- Betrifft: GDD §3.1, §3.4, §3.6, §3.7, §9.2, docs/research/Anno1602.md
- Ersetzt: Inseln ohne Binnengewässer; Brücke in §9.2 nur als vorgesehener Straßentyp ohne Regeln.

### DD-015 – Küstenkacheln nur für Küstengebäude und Kai
- Datum: 2026-12-17
- Status: Gültig (teilweise ersetzt durch DD-158: auch Mauern, Tore, Palisaden und Wachtürme)
- Entscheidung: Wie in Anno 1602 sind Strandkacheln der Küste vorbehalten. Dort dürfen nur Küstengebäude (Kontor, Fischerhütte, Kleine Werft) und der neue Kai stehen. Normale Gebäude und normale Straßen sind auf Strand nicht erlaubt. Der Kai ist ein Uferweg, der kachelweise wie eine Straße gezogen wird, nur auf Strand liegen darf und im Wegenetz wie eine Straße zählt (Anbindung, Karren, Fußgänger). Küstengebäude brauchen mindestens eine Kachel direkt am Wasser; der Rest des Footprints darf auf Strand oder ins Landesinnere ragen. Ein Kai-Feld kostet wie in Anno 1602 15 Taler und 2 Ziegel. Pioniere ohne Ziegel müssen diese beim Händler kaufen; die KI meidet dann Bauorte, die einen Kai erfordern.
- Betrifft: GDD §4.2, §9.2, §10.1, docs/research/Anno1602.md
- Ersetzt: Vorläufige technische Annahme, dass Strand wie Gras bebaubar ist und Küstengebäude nur eine Kachel neben Wasser berühren müssen.

### DD-014 – Gerodeter Wald wird zu Gras
- Datum: 2026-12-17
- Status: Gültig
- Entscheidung: Eine Waldkachel ohne Baum, ob gerodet oder durch ein abgerissenes Gebäude oder eine entfernte Straße freigeworden, gilt als normales Gras. Sie sieht aus wie Gras (Gelände und Minikarte), Felder dürfen dort angelegt werden und Schaf- und Rinderfarmen zählen sie als Weide. Wird dort wieder ein Baum gepflanzt, ist die Kachel wieder Wald mit Waldboden. Ein gefällter natürlicher Baum, der nachwächst, bleibt Wald.
- Betrifft: GDD §8.18, DD-011, DD-012
- Ersetzt: Gerodete Waldkacheln behielten Waldboden und zählten nicht als Gras.

### DD-013 – Arbeiter aller Spieler sind sichtbar
- Datum: 2026-12-17
- Status: Gültig
- Entscheidung: Förster, Bauern, Steinmetze, Bergleute und Träger aller Spieler sind für jeden Spieler sichtbar, auch auf Inseln, die er nicht erkundet hat. Die Erkundung verrät weiterhin nur Vorkommen und Fruchtbarkeit. Im Multiplayer sehen Host und Gäste dieselben Arbeiter, Bäume und Felder.
- Betrifft: GDD §8.18, DD-006
- Ersetzt: Ausblenden der Arbeiter auf nicht erkundeten Inseln (Client-Annahme, kein DD).

### DD-012 – Natürliche Bäume im eigenen Gebiet lassen sich roden und überbauen
- Datum: 2026-12-17
- Status: Gültig
- Entscheidung: Bäume aus der Kartengenerierung, die im Gebiet des Spielers stehen, kann der Spieler mit Abreißen entfernen, kostenlos und ohne Rückerstattung. Gerodete Kacheln wachsen nicht von selbst nach; der Spieler kann dort wieder Bäume pflanzen. Gebäude und Straßen dürfen weiterhin auf Waldkacheln gebaut werden und räumen die Bäume dabei weg. Natürliche Bäume außerhalb des eigenen Gebiets bleiben unberührt.
- Betrifft: GDD §8.18, DD-011
- Ersetzt: Die Einschränkung aus DD-011, dass nur selbst gepflanzte Bäume und Felder entfernt werden können.

### DD-011 – Bäume und Felder werden angelegt, geerntet und wachsen nach
- Datum: 2026-12-17
- Status: Gültig
- Entscheidung: Wie in Anno 1602 fällt der Förster selbst Bäume: Sein Arbeiter läuft zu einem ausgewachsenen Baum in seinem Umkreis, fällt ihn und trägt das Holz zurück. Jede Baumkachel, ob natürlicher Wald oder gepflanzt, wächst danach von selbst wieder nach. Der Spieler kann auf freien Kacheln für ein paar Münzen Bäume pflanzen; der Förster pflanzt nicht selbst. Ackerbaubetriebe (Getreidefarm, Zuckerrohrplantage und künftig Tabak, Baumwolle, Gewürze, Kakao, Wein) brauchen vom Spieler angelegte Felder ihrer Pflanze im Umkreis. Der Bauer läuft zu einem reifen Feld, erntet es und trägt die Ware zurück; das Feld wächst danach nach. Felder lassen sich nur anlegen, wenn die Insel für die Pflanze fruchtbar ist. Schaf- und Rinderfarm weiden weiterhin auf freiem Gras. Auf normalen Karten sind anfangs keine Felder angelegt, Wälder sind natürlich vorhanden; nur Szenarien dürfen fertige Felder enthalten. Kosten und Wachstumszeiten sind vorläufige Balancing-Werte.
- Betrifft: GDD §8.1, §8.18, §10.1, DD-005
- Ersetzt: Zählung freier Graskacheln als Anbaufläche und stehender Waldkacheln als Holzquelle aus DD-005; gerodete Bäume wachsen nicht mehr nach (Annahme 0.0.1).

### DD-010 – Fußgänger laufen auch diagonal
- Datum: 2026-12-17
- Status: Gültig
- Entscheidung: Fußgänger auf freiem Feld, also Träger der Verarbeiter und Steinmetze, laufen in acht Richtungen. Ein diagonaler Schritt ist nur erlaubt, wenn beide angrenzenden geraden Nachbarkacheln begehbar sind. Ein Diagonalschritt kostet 1,4-mal so viel Zeit wie ein gerader Schritt (ganzzahlig 14 zu 10), damit die Laufgeschwindigkeit in jede Richtung gleich wirkt. Der Weg mit der kürzesten Laufzeit gewinnt. Die Reichweite des Steinmetzes von 7 Kacheln wird in diesem Maß gemessen. Karren bleiben auf der Straße.
- Begründung: Laufwege sollen sich natürlich anfühlen und zum quadratischen Einzugsgebiet passen.
- Betrifft: GDD §9.5, DD-008, DD-009
- Ersetzt: Ausschließlich gerade Fußwege aus DD-008 und DD-009.

### DD-009 – Verarbeiter holen ihre Rohstoffe selbst
- Datum: 2026-12-17
- Status: Gültig
- Entscheidung: Wie in Anno 1602 schickt jeder Verarbeiter einen Träger zu Fuß zu einem Erzeuger in seinem quadratischen Einzugsgebiet und trägt die Ware zurück. Reichweiten: Weberei 15, Windmühle 10, Bäckerei 15, Fleischer 10, Brennerei 12, Erzschmelze 10, Werkzeugschmied 15, Steinmetz 7. Ist kein Erzeuger mit Ware in Reichweite, holt der Träger sie aus Marktplatz oder Kontor in Reichweite. Erzeuger, deren Ware ein Verarbeiter holt, brauchen keine Straße: Schaffarm, Getreidefarm, Rinderfarm, Zuckerrohrplantage, Windmühle und Erzschmelze. Gebäude, deren Ware ins Lager muss, brauchen weiterhin eine Straße für die Karren: Weber, Bäcker, Fleischer, Brennerei, Werkzeugschmied und Förster. Erzeuger mit Straßenanschluss können weiterhin auch von Karren abgeholt werden.
- Betrifft: GDD §8, §9.1 und §9.5
- Ersetzt: Straßenpflicht für alle Produktionsgebäude und die Belieferung der Verarbeiter ausschließlich über Karren aus dem Lager.

### DD-008 – Steinbruch im Berg und Steinmetze aus der Umgebung
- Datum: 2026-12-17
- Status: Gültig
- Entscheidung: Der Steinbruch wird direkt in den Berg gesetzt. Er bietet zwei Arbeitsplätze. Steinmetze gehen von nahe gelegenen Steinmetzgebäuden zum Steinbruch, bauen dort Stein ab und bringen ihn zur Verarbeitung zurück.
- Betrifft: GDD §3.4 und §8.2
- Ersetzt: Platzierung des Steinbruchs neben dem Berg aus DD-006 und DD-007 sowie die eigenständige Förderung durch den Steinbruch.

### DD-007 – Eisenmine im Berg mit Straßenanschluss am Stollen
- Datum: 2026-12-17
- Status: Gültig für Eisenminen. Steinbruch durch DD-008 ersetzt.
- Entscheidung: Die Eisenmine wird direkt in einen eisenhaltigen Berg eingebaut. Zur Abholung muss die Straße bis zum Stolleneingang führen. Der Steinbruch bleibt am Berg.
- Betrifft: GDD §3.4, §8.11 und §9
- Ersetzt: Die Platzierung der Eisenmine neben dem Berg aus DD-006. Die übrigen Regeln bleiben bestehen.

### DD-006 – Gebirge, Abbau und Inselerkundung
- Datum: 2026-12-16
- Status: Gültig mit Änderungen durch DD-007 und DD-008
- Entscheidung: Inseln erhalten größere Berge. Steinbrüche müssen am Berg liegen, Eisenminen an einem Berg mit Eisenerz. Ein Arbeiter geht zum Abbau. Durch Erkundung erfahren Spieler, welche Vorkommen ein Berg enthält und welche Pflanzen auf der Insel gedeihen.
- Betrifft: GDD §3.4, §3.5, §8.2 und §8.11
- Ersetzt: Gemeinsame Nutzung beliebiger Felsen im Umkreis durch Steinbruch und Eisenmine in der Demo.

### DD-005 – Bauflächen und Produktionsketten der Demo
- Datum: 2026-12-16
- Status: Gültig mit Änderungen durch DD-011 (Felder und Wald)
- Entscheidung: Die Demo erhält angepasste Gebäudegrößen und Küstenplatzierung, neu abgestimmte Baukosten und Freischaltungen, nutzbare Weiden, Wälder und Anbauflächen sowie überarbeitete Warenverhältnisse und Ziegel als Baustoff. Die Fischerhütte belegt eine Küstenkachel. Die Recherche in docs/research/Anno1602.md dient als Referenz.
- Betrifft: GDD §8 und §10.1
- Ersetzt: Bisherige Werte und vereinfachte Flächennutzung der Demo, ergänzt DD-001.

### DD-004 – Hybride Synchronisation für gehostete Partien
- Datum: 2026-12-15
- Status: Gültig
- Entscheidung: Wir erproben die lokale Simulation von hostbestätigten Befehlen mit optimistischer Darstellung, Prüfsummen und Wiederherstellung einzelner Gäste. Bei erfolgreichem Vergleich wird das Verfahren für Direct Connect und Steam übernommen.
- Begründung: Den Datenverkehr reduzieren, ohne dass langsame Mitspieler die Partie aufhalten.
- Betrifft: GDD §22.5, §28.7 und §28.12, technical/Multiplayer.md
- Ersetzt: Konkretisiert die Architekturwahl aus DD-003. Die Anforderungen an die Reaktionszeit gelten weiter.

### DD-003 – Reaktionszeit bei gehosteten Partien
- Datum: 2026-12-15
- Status: Gültig
- Entscheidung: Für Direct Connect und Steam soll die Steuerung beim Gast möglichst direkt reagieren. Vor einem Architekturwechsel werden Lockstep und Host-Simulation mit lokaler Vorhersage verglichen. Die Auswahl richtet sich nach den Ergebnissen.
- Begründung: Beim Gast reagiert das Schiff nach einem Fahrbefehl spürbar verzögert.
- Betrifft: GDD §18.1, §22.5 und §28.7, technical/Multiplayer.md
- Ersetzt: Keine frühere Entscheidung. Die Architektur bleibt bis zur Auswertung offen.

### DD-002 – Direktverbindung ohne Steam im Prototyp
- Datum: 2026-12-15
- Status: Gültig
- Entscheidung: Im Prototyp können Spieler ohne Steam eine Partie hosten und ihr per Direktverbindung beitreten. Steam bleibt parallel unterstützt.
- Begründung: Zwei Clients auf demselben Rechner sollen schon vor der Steam-Einrichtung zusammen spielen können.
- Betrifft: GDD §22.1 und §22.5, technical/Multiplayer.md
- Ersetzt: Keine frühere Entscheidung. Ergänzt den Prototyp um einen Zugang für lokale Tests.

### DD-001 – Gebäude werden auf einem festen Kachel-Grid platziert
- Datum: 2026-12-15
- Status: Gültig
- Entscheidung: Gebäude werden wie in klassischen Insel-Aufbauspielen auf einem festen, quadratischen Kachel-Grid platziert. Jedes Gebäude hat einen rechteckigen Footprint aus ganzen Kacheln (z. B. 1×1, 2×2, 3×3), die Bauvorschau rastet auf Kacheln ein und zeigt pro Kachel gültig/ungültig. Straßen werden kachelweise gebaut und per Drag als Kachel-Linie gezogen. Drehung erfolgt in 90°-Schritten. Gebiet, Fruchtbarkeit, Küste und Bebaubarkeit werden ebenfalls pro Kachel ausgewertet. Freie (nicht gerasterte) Platzierung gibt es nicht.
- Begründung: Für den Nutzer sehr wichtig; das Bauen soll sich wie im klassischen Vorbild anfühlen.
- Betrifft: GDD §10.1, §10.4, §28.10
- Ersetzt: offene Formulierung „definiertes Bauraster“ in GDD §10.1
