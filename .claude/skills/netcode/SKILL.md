---
name: netcode
description: Change multiplayer code, such as the network protocol/codec, snapshots, transports (in-process, TCP, Steam Networking Sockets), Steam lobby/session, command routing, host-authoritative validation, multiplayer game speed, reconnect, multiplayer saves, or latency handling. Use for any change to the protocol, transports, snapshot contents, enum values sent over the wire, or Steam integration (GDD §22, §28.7, §29.7).
---

# Netcode workflow

Read `docs/technical/Networking.md` first if it exists, otherwise GDD §22 and §28.7. The model is
**host-authoritative**: clients send commands, the host validates and executes them and sends
state. Lockstep is still being evaluated (§28.7, §33). Don't add anything that rules it out, such as
wall-clock or unseeded randomness in the sim.

## Rules

- **Explicit encoding only.** Fixed primitive types in a fixed order. Never serialize Godot
  objects, `BinaryFormatter`, reflection-based JSON of sim classes, or memory layouts.
- **Version bump**: any change to the wire format (new field, changed order, new enum value used
  in snapshots) bumps the protocol version. Old versions must be rejected cleanly, without crashing.
  The save game format has its own version (§23.3); bump it too when the serialized state changes.
- **Auth**: the host sets `PlayerId` from the session or connection. Never trust it from the payload.
  Validate ownership for every entity id in a command (buildings, ships, trade routes, units).
- **Game speed**: only the host changes it, and only within the multiplayer speed rules (§22.7).
- **Isolation**: Steam code lives behind a transport interface in its own project or folder. The
  simulation and tests must build and run without Steamworks.
- **Bounds**: the decoder checks lengths and counts before allocating. Malformed packets must
  not throw out of the receive loop or allocate unbounded memory.
- **Bandwidth**: the world is large (thousands of buildings, aggregated inventories). Prefer
  deltas or per-system intervals for slow state (finances, population) over full snapshots every tick.

## Tests (required for protocol changes)

- Round-trip encode/decode of a snapshot and of each command type.
- A wrong magic value or version is rejected.
- A truncated or oversized payload is rejected.
- Host and remote over an in-process transport: a remote command arrives, is validated, and the
  remote's state matches the host state.
- A spoofed `PlayerId` in a remote command has no effect.

## Latency

Responsiveness is a top priority (§1.4 Responsive Controls, §18.1). If a change adds a round trip
before local feedback appears, flag it in the handoff and to the user.
