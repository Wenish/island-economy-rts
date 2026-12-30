# Zoom ohne Frame-Ruckler

Status: done
Created: 2026-12-30 · Updated: 2026-12-30
Next step: fertig

## Goal

Beim Rein- und Rauszoomen ruckelt das Bild für ein paar Frames. Die Ursache messen und nur diesen Pfad glätten, ohne sichtbare Zoom-Stufen (DD-094).
Spielerhinweis: F9-Audiofenster offen, Zoom und Kamerafahrt allgemein.

## Acceptance criteria

- [x] Zoom-Bench p99 und Hitch-Zahl klar unter dem Ausgangswert
- [x] Look unverändert, keine sichtbaren Zoom-Stufen
- [x] Client baut, Smoke-Test grün
- [x] Im Spiel: Mausrad und Tastenzoom von nah bis fern
- [x] Mit offenem F9-Fenster bleiben Zoom und Kamerafahrt flüssig

## Constraints

- Client ändert keinen Spielzustand; Kamera läuft unabhängig vom Tick (§28.11)
- DD-094: Herauszoomen vereinfacht fließend, der Spieler darf keine Stufen sehen
- High bleibt das heutige Bild
- F9 bleibt das Debugfenster aus DD-139; nur der gemessene Aufwand sinkt

## Context pointers

- `client/scripts/UI/AudioDebugPanel.cs` – F9-Fenster
- `client/scripts/Audio/AudioDebug.cs` – Log bei jedem One-Shot
- `docs/technical/Platforms.md` – Performance-Test

## Work packages

### WP-1 Messen [x]
Agent: inline
Result:
Westerholm-Save ohne F9: Zoom nicht langsamer als Still. Mit offenem F9 bei 144 FPS: `AudioDebug` 8–12 ms, davon Log-Neuaufbau 6–9 ms und Live-Liste ~3 ms. Jeder neue Logeintrag hat das Fenster sofort neu gebaut; Kamerafahrt und Zoom ändern hörbare Weltsounds und füllen das Log.

### WP-2 Kamera-Reihenfolge und Snap [x]
Result:
Nicht der gemessene Hotspot auf dem Spieler-Save. Messänderungen an Kamera und Vegetation zurückgenommen.

### WP-3 Hotspot beheben [x]
Files: `client/scripts/UI/AudioDebugPanel.cs`
Result:
Fenster aktualisiert höchstens alle 0,15 s. Log- und Loop-Zeilen werden wiederverwendet statt neu erzeugt. Fehlende Dateien einmal beim Öffnen. Katalog erst beim ersten Öffnen.

### WP-4 Prüfen [x]
Result:
Nach dem Fix, Westerholm-Save, 144 FPS, F9 offen: Zoom max 7,1 ms, Pan max 6,9 ms, 0 Frames >16,7 ms. Vorher Zoom max 34,7 ms mit `AudioDebug` 8–12 ms. Client baut. Smoke-Test bestanden. AudioDebugTests 4 passed.

## Decisions

- 2026-12-30: nur den gemessenen Hotspot ändern — Look und DD-094 bleiben
- 2026-12-30: Ursache auf dem Spieler-Save war das offene F9-Fenster, nicht die Kamera selbst

## Open questions

- keine
