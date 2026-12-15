# Multiplayer, saves and recovery

## Reaktionszeit (DD-003)

Für Direct Connect und Steam gilt dasselbe Ziel. Entscheidend ist, wie schnell sich das eigene Schiff nach dem Befehl beim Gast sichtbar bewegt. Vor einem Wechsel der Synchronisation vergleichen wir auch die Auswirkungen von Latenzschwankungen, langsamen Mitspielern und grossen Spielständen.

## Local multiplayer

Der Prototyp unterstützt zusätzlich zu Steam direkte TCP-Partien ohne Steam. Host und Gast können auf demselben Rechner laufen (DD-002).

Build once using the [README](../../README.md). Start two copies of the client. Launch each with `-- --no-steam` to skip Steam initialization even when Steam is installed.

1. In the first window open **Multiplayer → Direct Connect**. Keep TCP port `27960` or choose a free port. Select **Host Direct Match**, leave slot 2 as **Human (remote)** and click **Host Match**.
2. In the second window open **Multiplayer**. Set the same TCP port. Enter `127.0.0.1` in **Host IP or name** on the same computer, or the host's LAN IPv4 address on another computer. Select **Join Direct Match**.
3. The host waits until every remote human slot is filled. Leave extra slots closed or add an AI. Use Continuous Game and the same team for cooperative play with separate inventories and finances. There is no shared treasury or team victory.

Hosting listens on all IPv4 interfaces. TCP has no encryption, authentication or NAT traversal. Use localhost or a trusted test LAN.

For a two-player Quick Play match, run these commands in separate terminals from the repository root, host first. In PowerShell use `& $env:GODOT` in place of `"$GODOT"`.

```sh
"$GODOT" --path client -- --no-steam --direct-host 27960
"$GODOT" --path client -- --no-steam --direct-join 127.0.0.1:27960
```

Found separate settlements and check ownership, other players' construction and time controls. Have the guest change a tax rate and verify the host sees the result. Only the host can save or change speed. For a repeatable regression run `tools/build/network-smoke.sh 27961` with GODOT set. Use GAME_BINARY with the absolute executable path for a standalone build. Both processes must report NETWORK SMOKE PASSED. The test checks two tax changes and round-trips host state in memory.

## Steam checklist

1. Use two machines, different logged-in accounts and matching builds. Enable the overlay. Run the editor build without `--no-steam`. Debug builds fall back to development App ID 480. For release exports configure the project's actual ID through Settings and restart, or set `SteamAppId` before launch. A release build refuses 480. Check both main menus show the correct Steam names.
2. Choose **Multiplayer → Create Steam Lobby**, set a remote Human slot, optionally add an AI, and create the lobby. Check host identity, displayed slots and team colours. Use **Invite Friends**. On the other machine accept the invitation while the game is open, or use **Browse Steam Lobbies**. **Join Friends** opens the Steam overlay.
3. Check membership by leaving and joining again. Confirm unrelated 480 lobbies are absent. Each guest checks **Ready**. The host selects **Start Match**. Verify both machines see the same islands and names, then test construction, cargo, commands and host pause.
4. Save and restore as below. Repeat with host and guest exchanged. Test loss of a guest, then loss of the host. Record versions, OS, architecture, App ID and outcomes in the [matrix](Platforms.md). Live Steam remains unverified.

## Restore a game

Press **F5** or **Esc → Save game** on the host between ticks. Optionally enter a name in the menu. Wait for confirmation before leaving. In singleplayer choose **Load Game** or **Continue** for the latest compatible singleplayer save. **Open Folder** locates the game data. Autosaves rotate through three files at the Settings interval (default five real minutes of active play).

For multiplayer, record each player's port, cargo, treasury and active route before saving. Leave the match on both machines. The original host opens **Multiplayer → Join Saved Match**.

- **Steam Lobby** creates a friends-only lobby. Invite the original accounts. The saved host and every human Steam ID must match. Ready up and start. The host assigns slots using verified peer identities.
- **Direct Host** listens on the chosen port for a TCP save. Rejoin in the original order using **Join Direct Match**. TCP assigns free human slots in order and cannot restore Steam identities.
- AI state resumes automatically. Compare the initial snapshot with the recorded values. Unpause and watch the next delivery, then have the guest issue a command. A disconnected client returns to the menu. If the host retains state it can save before leaving. There is no host migration or guaranteed recovery after losing the host.

## Format and protocol

`user://saves/*.iesave` stores the eight-byte IERTSSAV magic, length-prefixed JSON header and gzip-compressed UTF-8 GameState JSON. Header fields include save format (1), game version, content hash, map ID, UTC time, tick and players. Files are written via a flushed temporary file and rename. Unknown maps, unsupported format versions and mismatched content hashes are rejected. Treat earlier balance and map saves as incompatible. Back up saves before updating content.

Stable IDs connect inventories, reservations, carts, buildings, ships, orders and routes. Match settings, Steam IDs, RNG, next ID, speed, AI and victory progress are included. Load rebuilds runtime caches. Camera, sounds, Godot nodes, connections and unprocessed command queues are excluded.

`ITransport` carries an explicit little-endian IERN envelope (protocol 1, message type byte). MessageCodec bounds messages to 32 MiB and commands to 64 KiB. A versioned hello checks game and content compatibility. The host derives player identity from the connection and validates ownership and commands. Remote development commands are rejected. Acknowledgments link client command sequence numbers to outcomes.

Snapshots contain tick, sequence, speed and the compressed state. The host sends one at join, every five advanced ticks and after commands. Clients apply authoritative snapshots and interpolate positions. TCP and Steam share the same message format. Steam lobbies filter project, version and content metadata. SteamNetworkingMessages supplies reliable P2P delivery. Full snapshots limit scalability, especially at higher speeds.
