# Spontane Brände nur bei Wohnhäusern [done]

## Ziel
Zufällige Brandentstehung (DD-049 Zündung) nur noch bei Wohnhäusern (`BuildingDefinition.IsResidence`). Andere Gebäude brennen nur durch Übergreifen eines Nachbarbrands (8-Nachbarschaft, unverändert). Entspricht Anno 1602.

## Plan
1. `Systems/FireSystem.cs`: `FireRules.CanRandomlyIgnite` und die Zündschleife auf `def.IsResidence` beschränken, Doku anpassen. Keine Datenänderung nötig (Merkmal existiert).
2. `tests/.../Disasters/FireTests.cs`: Zufallstest auf Wohnhaus umstellen, neue Tests für Produktionsgebäude (kein Zufallsbrand, Übergreifen).
3. Doku: `docs/DesignDecisions.md` (neuer DD, ersetzt Zündumfang aus DD-049), `docs/GameDesignDocument.md` §19.1, `docs/research/Anno1602-FeatureMatrix.md` Zeile Feuer.
4. `verify`, dann Commits nach Thema und Push.

## Dateien
- src/IslandEconomyRTS.Simulation/Systems/FireSystem.cs
- tests/IslandEconomyRTS.Tests/Disasters/FireTests.cs
- docs/DesignDecisions.md, docs/GameDesignDocument.md, docs/research/Anno1602-FeatureMatrix.md

## Ergebnis
- Keine Datenänderung nötig: `BuildingDefinition.IsResidence` existiert bereits.
- `FireRules.CanRandomlyIgnite` und Zündschleife in `FireSystem` prüfen `def.IsResidence`. Ausbreitung unverändert.
- Tests: Zufallstest auf Wohnhaus umgestellt; neu: Produktionsgebäude bei Freischaltung nicht zufällig entzündbar, Übergreifen auf Weberei neben brennendem Haus.
- Doku: DD-081 (DesignDecisions), GDD §19.1 und Versionstabelle 0.35, Feature-Matrix Zeile Feuer.
- `dotnet test`: 1432/1432 grün, Client-Build grün. Godot-Headless nicht gelaufen (keine Szenen geändert).
