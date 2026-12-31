# Multiplayer, saves and recovery

## Hybride Synchronisation (DD-004)

Direct Connect und Steam verwenden für neue und geladene Partien dieselbe hybride Synchronisation. Der Host prüft Eingaben und bestimmt die Reihenfolge. Jeder Gast simuliert die bestätigten Schritte lokal. Eigene Schiffe reagieren über die lokale Vorhersage sofort, Bauwerkzeuge zeigen eine Platzierungsvorschau. Die Wirtschaft verarbeitet ausschliesslich bestätigte Eingaben. Es gibt keinen spekulativen Rollback der ganzen Spielwelt.

- Beim Beitritt erhält der Gast einen komprimierten Spielstand. Danach überträgt der Host pro Schritt die Sequenznummer, den Tick, die Geschwindigkeit und die akzeptierten externen Befehle mit der vom Host ermittelten Spieler-ID. KI und Wirtschaft laufen auf beiden Seiten im selben Tick. Die KI-Befehle werden dadurch genau einmal ausgeführt.
- Während der Pause können Befehle die Sequenznummer erhöhen, ohne dass sich der Tick ändert. Die Bestätigung eines Fahrbefehls wird der nachfolgenden Sequenz zugeordnet.
- Alle 40 fortgeschrittenen Ticks, bei einfacher Geschwindigkeit alle zwei Sekunden, vergleicht der Gast den SHA-256-Wert des serialisierten Spielzustands mit dem Host. Bei einer Abweichung, Sequenzlücke oder fehlerhaften Ausführung fordert er einen neuen Spielstand an. Der Host liefert höchstens eine angeforderte Reparatur pro Sekunde und Gast.
- Der Host wartet während der Partie auf keine Tickbestätigung. Der Gast kann bis zu zwölf Schritte pro Aufruf nachholen. Nach fünf aufeinanderfolgenden Aufrufen am Limit fordert er nur dann einen aktuellen Spielstand an, wenn noch ein weiterer Simulationsschritt zur Verarbeitung ansteht. Bei zwei Reparaturen mit weniger als zehn Sekunden Abstand erhält nur dieser Gast für den Rest der Verbindung vollständige Snapshots. Die übrigen Spieler simulieren weiter. Entwicklungsbefehle und zu grosse Befehlsstapel lösen einmalig einen vollständigen Snapshot für alle aus.
- F8 zeigt im Entwicklungsmodus die Zahl der lokal ausgeführten Schritte, Snapshots und Reparaturen. Beim Host ist die Zahl der Gäste mit Snapshot-Rückfall sichtbar. F7 ist auch im Standalone-Build verfügbar.

### F7

Im Einzelspieler zeigt F7 die Bildrate. Im Multiplayer kommen Ping, Jitter, Datenraten und der Synchronisationsstatus hinzu. Die Zähler laufen pro Verbindung weiter, auch wenn die Anzeige ausgeblendet ist. Die Graphen und die Messung der Datenraten starten beim Einblenden neu.

- **Resyncs** zählt beim Gast angeforderte Wiederherstellungen, beim Host die empfangenen Anfragen aller Gäste. Ein Anstieg kann auch durch Rückstand ausgelöst werden. Eine Korrektur kann schon abgeschlossen sein, wenn du F7 öffnest.
- **Snapshots** zählt beim Gast die empfangenen vollständigen Spielstände. Der erste beim Beitritt ist normal. Beim Host zählt **Snaps sent** die Sendungen an alle Gäste. Zusätzliche Snapshots können beispielsweise durch Entwicklungsbefehle entstehen.
- **RTT** ist die letzte gemessene Umlaufzeit. **Jitter** ist der absolute Unterschied der letzten beiden RTT-Messungen. Bis zwei Antworten vorliegen, steht dort ein Strich. Der Host zeigt für beide Werte jeweils das Maximum der verbundenen Gäste.
- **Download** und **Upload** zeigen die Datenraten der Spielnachrichten über etwa eine Sekunde, ohne TCP- oder Steam-Overhead. Beim Host sind es alle Verbindungen zusammen.

| Sync | Bedeutung |
| --- | --- |
| Grün · OK | Derzeit kein bekanntes Problem. Der Zähler Resyncs bleibt nach einer früheren Reparatur erhöht. |
| Gelb · Catch-up | Dieser Rechner hat viele Schritte auf einmal nachgeholt. Der Host kann den lokalen Rückstand eines Gasts nicht direkt sehen. |
| Orange · Resync | Eine Wiederherstellung steht an oder wurde gerade durchgeführt. |
| Rot · Fallback | Der Gast erhält laufend vollständige Snapshots. Beim Host betrifft das mindestens einen Gast. |
| Grau · Offline / No peers | Keine aktive Verbindung. |

Kurzzeitige Meldungen für Catch-up und Resync bleiben etwa zwei Sekunden sichtbar. Nach einer Anfrage zeigt F7 beim Gast dauerhaft die Spielzeit und den Grund der letzten Anfrage in dieser Verbindung. Das Godot-Log enthält zusätzlich den Host-Tick und die Sequenznummer unter `Network resync`.

- **Backlog** bedeutet, dass nach 60 nachgeholten Schritten noch weitere Arbeit anstand. Das allein belegt keine abweichenden Spielzustände.
- **Checksum** bedeutet, dass sich die Prüfsummen unterschieden. **Tick** und **Speed** zeigen jeweils eine Abweichung bei Spielzeit oder Geschwindigkeit.
- **SequenceGap** steht für eine Lücke in der Reihenfolge. **Command** bedeutet, dass der Gast einen bestätigten Befehl nicht ausführen konnte. **ReplayError** kennzeichnet eine Ausnahme bei der Verarbeitung.

Mit `ISLAND_LONG_REPLAY=1 dotnet test -c Release IslandEconomyRTS.slnx --filter FullyQualifiedName~ReplayDurationTests` läuft der 4×-Test über 62 400 Schritte mit virtueller Uhr, KI und Gastbefehlen. Er prüft den Gleichlauf bei regelmässiger Verarbeitung. Der separate Test `CatchingUpExactlyAtThePollLimitDoesNotRequestAnotherSnapshot` deckt die Grenze von 60 Schritten ab.

### Vergleich mit vollständigen Snapshots

`dotnet run -c Release --project tools/Benchmark -- --hybrid` vergleicht zwei Sitzungen ab demselben gespeicherten Zustand mit 200 Schiffen und 20 Routen. Nach zwei Sekunden Aufwärmzeit laufen zehn simulierte Sekunden bei einfacher Geschwindigkeit und zwei Gastbefehlen pro Sekunde. Die Befehle fallen auf reguläre Snapshot-Ticks. Anschliessend pausiert nur die Verarbeitung beim Gast für 20 Ticks. Der Test vergleicht den vollständigen Zustand nach dem Messfenster und nach dem Aufholen.

Messung am 15.12.2026 auf macOS arm64. Jede Zelle zeigt den bisherigen Wert → Hybrid. Die Dauer pro Schritt umfasst die jeweilige Sitzungsverarbeitung. p95 ist der Wert, den 95 % der Schritte einhalten.

| Gebäude | Host → Gast in B/s | Host p95 in ms | Gast p95 in ms | Aufholen in ms |
| ---: | ---: | ---: | ---: | ---: |
| 516 | 140 138 → 780 | 3,20 → 0,56 | 9,66 → 0,57 | 35,21 → 5,93 |
| 2 060 | 435 617 → 784 | 6,90 → 0,47 | 11,95 → 0,40 | 30,33 → 2,29 |
| 8 234 | 1 621 149 → 785 | 15,58 → 0,92 | 39,12 → 1,02 | 114,12 → 8,17 |

Beim grössten Spielstand sendete der Gast in beiden Verfahren 230 B/s. Die höchste gemessene Verarbeitungszeit beim Gast sank von 54,95 auf 10,92 ms. Alle Zustände stimmten überein. Der In-Process-Test erfasst Protokollnachrichten einschliesslich Prüfsummen, Ereignissen und Bestätigungen. Er schliesst Beitritt, Grafik, Socket- und Steam-Overhead aus. Die Datenmenge hängt von Befehlen und Ereignissen ab. Plattformübergreifende Tests und eine echte Steam-Partie stehen aus.

## Reaktionszeit (DD-003)

Für Direct Connect und Steam gilt dasselbe Ziel. Entscheidend ist, wie schnell sich das eigene Schiff nach dem Befehl beim Gast sichtbar bewegt. Vor einem Wechsel der Synchronisation vergleichen wir auch die Auswirkungen von Latenzschwankungen, langsamen Mitspielern und grossen Spielständen.

### Frühere Messung der Schiffssteuerung vor DD-004

Der Host entscheidet weiterhin über den Spielzustand. Beim Gast zeigt die lokale Vorhersage sofort die Bewegung eigener Schiffe an. Sie verwendet dieselben Bewegungsregeln auf einer separaten Kopie. Bis zur Bestätigung steuert das Schiff auf das Ziel zu. Anschliessend nutzt es die Wegpunkte des Hosts. Die Anzeige gleicht Positions- und Winkelabweichungen über 120 ms aus. Bei einer Ablehnung, Pause oder einem Verbindungsabbruch gilt wieder der Zustand des Hosts. Ohne frische Daten stoppt die Vorhersage nach 400 ms und endet nach einer Sekunde. Andere Schiffe bleiben interpoliert. Direct Connect und Steam nutzen dieselbe Client-Logik. Die Vorhersage selbst benötigt keine zusätzlichen Nachrichten.

Für einen Vergleich im Repository ausführen

```sh
dotnet run -c Release --project tools/Benchmark -- --network-load
dotnet run -c Release --project tools/Benchmark -- --latency
tools/build/network-smoke.sh 27962
```

- Der Lasttest misst vollständige Snapshots und spielt dieselben Befehle in einer zweiten Simulation ab. Bei 8 234 Gebäuden und 200 Schiffen ergaben sich rund 1,62 MB/s pro Gast und 28 ms für das Einlesen und den Neuaufbau je Snapshot. Die reinen Befehle benötigten bei zwei Aufträgen pro Sekunde rund 203 B/s. Das ist eine Untergrenze ohne Synchronisation, Prüfsummen und Korrekturen. Die Zustände stimmten lokal überein. Plattformübergreifender Gleichlauf ist offen.
- Das Zeitmodell vergleicht bei 60 FPS die bisherige Darstellung, lokale Vorhersage und eine Lockstep-Variante, die auf alle Eingaben wartet. Bei 80 ms RTT und bis zu 15 ms Schwankung pro Richtung ergibt das im Median 133, 17 und 117 ms. Kommt eine weitere Eingabe erst nach 180 ms an, steigt der Lockstep-Median auf 250 ms. Das Modell setzt keinen produktiven Lockstep-Transport voraus. Auch Lockstep könnte Vorhersage ergänzen.
- Der TCP-Test verwendet zwei echte Godot-Prozesse ohne Grafikausgabe. Gemessen wird ab dem Fahrbefehl nach der ersten Zielvalidierung bis zur ersten horizontalen Änderung am Schiffsknoten. Die Zeit bis zur tatsächlichen Bildschirmausgabe ist darin nicht enthalten. Der Test prüft zusätzlich, ob der Host die Bewegung bestätigt hat.

Messung vom 15.12.2026 mit je drei Läufen und maximal 100 FPS. Die zweite Testreihe nutzte einen lokalen TCP-Proxy mit 40 ± 15 ms zusätzlicher Verzögerung pro Richtung. Die letzte Spalte erfasst Phasen ohne Positionsänderung nach dem Anfahren innerhalb der ersten 850 ms.

| Verbindung | Erste Bewegung vorher | Mit Vorhersage | Längster Stillstand vorher → nachher |
| --- | --- | --- | --- |
| TCP lokal | 45–49 ms | 15–18 ms | 180 → 0 ms |
| TCP mit Verzögerung | 158–177 ms | 14 ms | 90 → 0 ms |

## Local multiplayer

Der Prototyp unterstützt zusätzlich zu Steam direkte TCP-Partien ohne Steam. Host und Gast können auf demselben Rechner laufen (DD-002).

Build once using the [README](../../README.md). Start two copies of the client. Launch each with `-- --no-steam` to skip Steam initialization even when Steam is installed.

1. In the first window open **Multiplayer → Direct Connect**. Keep TCP port `27960` or choose a free port. Select **Host Direct Match**, keep slots 1 and 2 as **Player**, set **Max connections** and click **Open Lobby**.
2. In the second window open **Multiplayer**. Set the same TCP port. Enter `127.0.0.1` in **Host IP or name** on the same computer, or the host's LAN IPv4 address on another computer. Select **Join Direct Match**. The guest lands in the lobby, gets the free player slot automatically and can chat.
3. The host can still change every setting, then clicks **Start Match** and confirms. Empty player slots are closed, everyone without a slot watches as a spectator. Use Continuous Game and the same team for cooperative play with separate inventories and finances. There is no shared treasury or team victory.

Hosting listens on all IPv4 interfaces. TCP has no encryption, authentication or NAT traversal. Use localhost or a trusted test LAN.

For a two-player Quick Play match, run these commands in separate terminals from the repository root, host first. In PowerShell use `& $env:GODOT` in place of `"$GODOT"`.

```sh
"$GODOT" --path client -- --no-steam --direct-host 27960
"$GODOT" --path client -- --no-steam --direct-join 127.0.0.1:27960
```

`--direct-host` opens a Quick Play lobby and starts as soon as the guest took slot 2. Found separate settlements and check ownership, other players' construction and time controls. Have the guest change a tax rate and verify the host sees the result. Only the host can save or change speed. For a repeatable regression run `tools/build/network-smoke.sh 27961` with GODOT set (Windows: `tools/build/network-smoke.ps1 -Port 27961`; `SPECTATOR=1` or `-Spectator` adds a third process that joins as a spectator). Use GAME_BINARY with the absolute executable path for a standalone build. Both processes must report NETWORK SMOKE PASSED. The test checks tax changes, ship motion, the first checksum interval, uninterrupted guest replay and a round trip of host state in memory.

## Steam checklist

1. Use two machines, different logged-in accounts and matching builds. Enable the overlay. Run the editor build without `--no-steam`. Debug builds fall back to development App ID 480. For release exports configure the project's actual ID through Settings and restart, or set `SteamAppId` before launch. A release build refuses 480. Check both main menus show the correct Steam names.
2. Choose **Multiplayer → Create Steam Lobby**, keep two **Player** slots, optionally add an AI, and click **Open Lobby**. Use **Invite Friends**. On the other machine accept the invitation while the game is open, or use **Browse Steam Lobbies**. **Join Friends** opens the Steam overlay. The guest connects to the host right away and sees the same lobby screen as over TCP.
3. Check membership by leaving and joining again. Confirm unrelated 480 lobbies are absent. Check slot switching, the spectator list, lobby chat and a settings change on the guest. The host selects **Start Match** and confirms. Verify both machines see the same islands and names, then test construction, cargo, commands and host pause.
4. Save and restore as below. Repeat with host and guest exchanged. Test loss of a guest, then loss of the host. Record versions, OS, architecture, App ID and outcomes in the [matrix](Platforms.md). Live Steam remains unverified.

## Restore a game

Press **F5** or **Esc → Save game** on the host between ticks. Optionally enter a name in the menu. Wait for confirmation before leaving. In singleplayer choose **Load Game** or **Continue** for the latest compatible singleplayer save. **Open Folder** locates the game data. Autosaves rotate through three files at the Settings interval (default five real minutes of active play).

For multiplayer, record each player's port, cargo, treasury and active route before saving. Leave the match on both machines. The original host opens **Multiplayer → Join Saved Match**.

- **Steam Lobby** creates a friends-only lobby, **Direct Host** listens on the chosen port. Both open the lobby with locked settings; its player slots are the saved human players (defeated ones are locked). Joiners get their saved slot automatically (Steam ID, then name), otherwise the first free one as a placeholder that the original owner can still claim. Everyone can switch to another free slot before the host starts. Whoever takes a slot becomes that player (`SeatAssignment`), so a save no longer needs its original host or Steam accounts. Unclaimed saved players stay inactive and can only come back by Steam ID.
- AI state resumes automatically. Compare the initial snapshot with the recorded values. Unpause and watch the next delivery, then have the guest issue a command. A disconnected client returns to the menu. If the host retains state it can save before leaving. There is no host migration or guaranteed recovery after losing the host.

## Chat und Wiederverbinden (DD-078)

Chat und Anwesenheit gehören zur Sitzung (`IslandEconomyRTS.Networking`), nicht zum Simulationszustand. Sie ändern weder Prüfsummen noch Spielstände.

- **Chat:** Clients senden `ChatSend(Kanal, Ziel, Text)`. Der Host bestimmt den Absender aus der Verbindung, bereinigt den Text (Steuerzeichen entfernt, höchstens 200 Zeichen) und begrenzt auf 5 Zeilen in 5 s. `Alle` geht an alle Menschen, `Team` an Menschen mit gleicher Team-Nummer, `Privat` an Ziel und Absender. Ungültige Ziele beantwortet der Host mit einer Systemzeile nur an den Absender. Absender 0 kennzeichnet Systemzeilen (Beitritt, Abbruch, Rückkehr, Pause, Fortsetzung). In der Lobby und für Zuschauer siehe DD-079 unten.
- **Slots:** Der Host vergibt beim Beitritt ein zufälliges 16-Byte-Token (nur im Speicher des Hosts). Ein Client meldet sich damit erneut an, Steam-Spieler alternativ über ihre Steam-ID. Reservierte Slots bekommt kein Fremder. Kommt ein Token zurück, während der alte Socket noch offen ist, ersetzt der Host die alte Verbindung. Ein Kick widerruft das Token. Direkt verbundene Gäste speichern Adresse und Token in `settings.cfg`, damit „Rejoin last match“ auch nach einem Absturz funktioniert.
- **Pause:** Mit „Pause and wait“ hält der Host die Simulation an wie beim Warten auf Spieler. Es werden keine Ticks ausgeführt, die Determinismus bleibt unberührt. Ein Countdown läuft (Standard 90 s). Danach wählt der Host „Wait 90 s more“ oder „Continue without X“. Besiegte Spieler und freiwilliges Verlassen lösen keine Pause aus. Mit „Keep running“ läuft die Partie weiter, der Slot bleibt trotzdem reserviert.
- **Status:** `SessionStatus` (Name, Zustand, Ping je Mensch sowie Pause und Restsekunden) sendet der Host bei Änderungen, während einer Pause jede Sekunde und sonst alle 5 s.
- **Client:** Bricht die Verbindung ab, verbindet das Overlay automatisch neu (bis zu 20 Versuche, Abstände 1, 2, 4, dann 5 s). Danach übernimmt es den Replay-Zustand über einen neuen Snapshot.

Test: `ReconnectTests` und `ChatTests` decken beide Transporte ab. `RECONNECT=1 tools/build/network-smoke.sh` startet zwei Prozesse. Der Gast trennt seinen Socket und muss Slot 2 zurückbekommen. Danach müssen ein Befehl und eine Chatzeile in beide Richtungen ankommen, und der Host muss pausiert und fortgesetzt haben.

## Lobby und Zuschauer (DD-079)

Die Lobby ist Sitzungsdaten (`Session/LobbyState.cs`), die Simulation kennt sie nicht. TCP und Steam teilen dieselbe Lobby; die Steam-Lobby dient nur zum Finden und Einladen, ihre Mitglieder verbinden sich sofort per `SteamTransport`, und der Host lässt nur aktuelle Mitglieder der Steam-Lobby zu.

- **Ablauf:** `HostSession(contentHash, transport, LobbyState)` startet ohne Simulation. Auf `Hello` antwortet der Host mit `LobbyWelcome(MemberId)`; Mitglieds-IDs beginnen bei 1000 und kollidieren nie mit Spieler-IDs. `LobbyState` (Mitglieder mit Platz oder Zuschauer, Ping, Host, Max connections, Spielstand ja/nein, Einstellungen als JSON) geht bei jeder Änderung und alle 2 s an alle. Clients senden `LobbyAction(TakeSlot|LeaveSlot, Platz)`; abgelehnte Wünsche beantwortet der Host mit einer Systemzeile. Mehr Verbindungen als „Max connections“ (2 bis 16, inklusive Host und Zuschauer) lehnt er mit `LobbyFull` ab.
- **Plätze:** Jeder tritt als Zuschauer bei und bekommt automatisch den ersten freien „Player“-Platz. Wer seinen Platz verlässt, wird nicht wieder automatisch eingesetzt. Ändert der Host die Einstellungen, werden Mitglieder auf nicht mehr gültigen Plätzen zu Zuschauern.
- **Start:** `LobbyState.BuildStart()` schließt leere Spielerplätze (neue Partien), vergibt die Spieler-IDs in Platzreihenfolge und setzt `HostPlayerId`. `StartMatch(sim, plan)` schickt jedem Sitzenden `Welcome(PlayerId, Token)`, jedem Zuschauer `Welcome(0)`, und danach einen Snapshot auf derselben Verbindung.
- **Zuschauer:** Befehle werden mit `NotAuthorized` abgelehnt, Zuschauer bekommen nur globale Ereignisse und stehen mit ihrer Mitglieds-ID in `SessionStatus`. Im Chat haben sie einen eigenen Team-Kanal. Während der Partie kommen Neue nur als Zuschauer hinein (solange Max connections reicht); freie Plätze vergibt der Host nach dem Start nie, nur Token oder eigene Steam-ID holen einen Platz zurück. Der Client zeigt alle Inseln als erkundet, kein Baumenü, das Banner „Spectating“ und einen neutralen Siegtext.
- **Spielstände:** `LobbyState.ForSave` sperrt die Einstellungen und besiegte Spieler. Zuordnung: Steam-ID, dann Name, sonst erster freier Platz als Platzhalter, den der ursprüngliche Besitzer übernehmen kann. `SeatAssignment.Apply` setzt vor dem ersten Tick Name, Steam-ID und `HostPlayerId`.

Test: `LobbyTests` (beide Transporte), `LobbyStateTests`, Codec-Roundtrips. `SPECTATOR=1 tools/build/network-smoke.sh` bzw. `network-smoke.ps1 -Spectator` lässt einen dritten Prozess als Zuschauer beitreten; sein Befehl muss abgelehnt werden.

## Format and protocol

`user://saves/*.iesave` stores the eight-byte IERTSSAV magic, length-prefixed JSON header and gzip-compressed UTF-8 GameState JSON. Header fields include save format (12; road kind for Kai tiles since 6, DD-015; bridges since 7, DD-016; run-length territory since 8, DD-019; Trading Post tier since 9, DD-034; formats 7 and 8 still load as tier I; downgrade timer since 10; disasters since 11; Anno economy since 12), game version, content hash, map ID, UTC time, tick and players. Since the UI rebuild (DD-087) the header also carries an additive summary for the Load game screen: seed, victory condition and per player colour, AI difficulty, treasury, settlements and residents per tier. These fields are optional, older saves read them as null and the menu shows unknown, so the format version stays the same. Files are written via a flushed temporary file and rename. Format 23 (DD-161) makes the city gate 3x2: `SaveGameSerializer` turns each 2x2 city gate of an older save into four 1x1 gates. This only matters where a content mismatch is allowed (benchmark), the game itself rejects saves from before the change by content hash. Unknown maps, unsupported format versions (below 7 or newer than the game) and mismatched content hashes are rejected. Treat earlier balance and map saves as incompatible. Back up saves before updating content.

Stable IDs connect inventories, reservations, carts, buildings, ships, orders and routes. Match settings, Steam IDs, RNG, next ID, speed, AI and victory progress are included. Load rebuilds runtime caches. Camera, sounds, Godot nodes, connections and unprocessed command queues are excluded.

`ITransport` carries an explicit little-endian IERN envelope (protocol 4, message type byte). MessageCodec bounds messages to 32 MiB and commands to 64 KiB. A versioned hello checks game and content compatibility. The host derives player identity from the connection and validates ownership and commands. Remote development commands are rejected. Acknowledgments link client command sequence numbers to outcomes.

Snapshots contain tick, sequence, speed, the compressed state and a flag indicating snapshot fallback. Since protocol 4 a zero snapshot interval in Welcome selects replay. The snapshot-only reference mode sends a full state every five advanced ticks and after commands. Both peers need matching protocol versions. Save format 2 records each player’s island surveys and their first discovery ticks. Save format 3 and protocol 5 add the quarry slot, path and trip of each stonemason workshop (DD-008). Save format 4 and protocol 6 add the carrier source, cargo, path and progress of each processor (DD-009). Protocol 7 changes pedestrian timing to diagonal walking (DD-010); the save format is unchanged. Save format 5 and protocol 8 add tile vegetation (planted trees, crop fields and felled natural trees with their growth tick) and the `plant` and `clearVegetation` commands (DD-011). Save format 6 and protocol 9 add the road kind (`Road` or `Quay`, the Kai on beach tiles) to every road tile and the optional `kind` field of the `placeRoad` command; a missing `kind` means a normal road (DD-015). Save format 7 and protocol 10 add the `Bridge` road kind (wooden bridge on river tiles) and the river terrain (DD-016). Save format 8 and protocol 11 store the per-tile territory run-length encoded (`{"length":N,"runs":[value,count,...]}`, DD-019 large maps); format 7 saves still load, because the reader also accepts the plain array. Save format 9 and protocol 12 add the Trading Post tier of each settlement and the `upgradeTradingPost` command (DD-034); older saves load with tier I, but their content hash differs because the balance data changed. Save format 10 and protocol 13 add the residence downgrade timer (`unmetEntryTicks`) and the `residenceDowngraded` event (DD-047); older saves start the timer at 0. Save format 11 and protocol 14 add the disasters switch, the disaster RNG stream and the fire, ruin, fire cart and plague state (DD-049). Save format 12 and protocol 15 add the Anno economy state of DD-055 to DD-064: pickup block, utilization and building material lock (with the `setPickupBlocked` and `setBuildingMaterialLock` commands), mountain ore reserves, residence emigration and decay timers, ship build-or-repair orders, trade offers, ship sale prices, market carts, monument progress and tax tolerances, and settlement, ship and cart names. Later commands of that package (`upgradeMine`, `repairShip`, `setTradeOffer`, `clearTradeOffer`, `buyFromSettlement`, `sellToSettlement`, `setShipForSale`, `buyShip`, the market cart commands and the rename commands) and the new enum values (road kinds, production status, route stop kind, events) were appended without a further bump. New fields are omitted when default, so format 11 saves load with full mountains, no offers, no carts and default names. Save format 16 and protocol 20 add the `attackShipUnits` command, each player's conquest counts per victim and triumphal arch credits, and the `TriumphalArchUnlocked` event (DD-077). Save format 17 adds `MatchConfig.DisconnectPolicy` and `DisconnectWaitSeconds`; older saves load as "Pause and wait" with 90 s. Protocol 21 adds the reconnect token to Hello and Welcome and the `ChatSend`, `Chat` and `SessionStatus` messages (DD-078). Protocol 22 adds the member id to Welcome and the `LobbyWelcome`, `LobbyState` and `LobbyAction` messages and `RejectReason.LobbyFull` (DD-079); the save format is unchanged. Protocol 25 adds the host-only `continueMatch` command (Keep playing after a victory), the `MatchContinued` event and the optional `Victory.Continued` save field; older saves read it as false, so the save format stays 18. Protocol 26 adds the lobby name to the lobby state, so guests on every transport see the title the host gave the lobby; the save format is unchanged. Protocol 27 and save format 19 add the stone bridge road kinds; `placeRoad` builds the matching bridge on river tiles for every road kind, so peers with older rules would diverge (DD-093). Protocol 28 splits the replay checksum: every collection of the state is spread over ten parts, the host sends one part every 20 ticks with its number, so the whole state is still checked every 200 ticks without a 35 to 42 ms pause in large matches. The save format is unchanged. Protocol 30 adds the recent trades per good (`Market`) to the state for the market rate (DD-100); older saves load without any, so the save format stays 19. Protocol 31 changes how the neutral trader's stock refills and drains (DD-104); the save format is unchanged. Protocol 32 lets a Marketplace reach over the territory border when 3 of its tiles are inside (DD-106); the save format is unchanged. Protocol 33 adds the tons and coins traded per trade offer (`TradeOffers[].Totals`) to the state (DD-108); older saves load without any, so the save format stays 19. Protocol 34 and save format 20 add the ship order kind `FoundSettlement` with its site: `foundSettlement` out of range now sends the ship there instead of being rejected (DD-109). Protocol 35 lets `mountCannons` take missing cannons from the island stock of the own Trading Post the ship is docked at (DD-111); the save format is unchanged. Protocol 36 fells, harvests and plants at the end of the work instead of on arrival (DD-124); the save format is unchanged. Protocol 37 lets the Free Trader ships pick targets, waiting times and courses at random from their own stream `TraderRng` (DD-125); the save format stays 20, the two new fields are optional. Protocol 38 sends fire carts from fire to fire and lets them work on each one for a while (DD-129); the save format is unchanged, the new field `FireCartWorkTicks` is optional. Protocol 39 adds the four AI difficulties and AI attacks with the event `AiInvasionLaunched` (DD-133). Protocol 40 adds further victory conditions and team victories (DD-134); the save format is unchanged, the new fields `HadSettlement` and `WinnerTeam` are optional. Save format 21 and protocol 42 add stances, guard posts, last attackers and new order kinds for units and ships (DD-154, DD-155). Save format 22 and protocol 43 add the cannonballs in the air (`Cannonballs`), the current speed of land units and the event `CannonFired` (DD-156); older saves load without any cannonballs. Saves before format 7 cannot be loaded. Resource visibility is a gameplay rule. Peers receive the complete map and simulation state for replay, so the protocol does not conceal data from modified clients. TCP and Steam share the same message format. Steam lobbies filter project, version and content metadata. SteamNetworkingMessages supplies reliable P2P delivery. Use the Steam checklist above to check live relay performance and recovery.
