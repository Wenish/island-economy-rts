---
name: godot-client
description: Work on the Godot 4 C# presentation layer in client/, such as scenes, orthographic camera, selection, HUD and panels (construction, population, statistics, finances, fleet, trade route editor, diplomacy), input, building/ship/unit visuals, visual residents and carts, animation, interpolation, command feedback markers, and debug overlays. Use when the task touches client/scenes, client/scripts, assets, or anything the player sees or clicks.
---

# Godot client workflow

## Rules

- The client **never changes game state**. Input becomes an `IGameCommand` and is submitted to the
  simulation or transport. Visuals read snapshots or the sim state (§28.4).
- Show local feedback right away (move marker, placement preview, selection ring, sound) within one
  frame. Don't wait for the command to be confirmed (§18.1, §28.12). Keep "feedback shown" and
  "command executed" separate.
- Rendering, camera and UI run per frame (`_Process`), the sim at 20 Hz. Interpolate ship and unit
  positions between snapshots. Never tie camera, input or UI to the tick or the game speed (§28.11).
- Animation follows sim state, never the other way round (§18.6). No gameplay timing in AnimationPlayer.
- Scale: thousands of buildings, aggregated population (§28.9, §28.12). Visual residents, carts and
  production effects are presentation-only. Prefer MultiMeshInstance3D or pooled nodes over one full
  scene tree per object. Don't give every entity its own `_Process`.

## 3D assets

Models, shaders, terrain, light: follow `docs/art-direction/` (style, production guide, checklist). Render with
`tools/build/art-shots.sh` and look at the picture before you call it done.

## Where things are

- Main scene and scripts live in `client/scenes/` and `client/scripts/`.
- Run `grep -rn "void \|class " client/scripts` to find entry points before reading.
- UI design references: GDD §26 and `docs/design/UserInterface.md` (if it exists).

## Editing scenes

- Prefer building nodes in C# or small `.tscn` files. When editing `.tscn` text, keep the
  `[ext_resource]` ids and `uid://` values consistent. Never invent `uid://` strings. Let Godot
  create them on the headless build.
- New C# scripts get a `.uid` sidecar from Godot. Don't write it by hand.

## Verify

```bash
dotnet build client/IslandEconomyRTS.Client.csproj --nologo -v q -clp:ErrorsOnly 2>&1 | tail -20
tools/godot/Godot_mono.app/Contents/MacOS/Godot --headless --build-solutions --quit 2>&1 | grep -iE "error|warn" | head -20
```

Visual behaviour can't be checked headless. List what the user should look at in-game
(the steps to see the change) in the final report.

## Feature matrix

When a player-facing feature (panel, overlay, tool, setup option) is added or changed, update its
row in `docs/research/Anno1602-FeatureMatrix.md` (status, "So hier", reference). Deliberate
differences from Anno 1602 get the status `bewusst anders` with the reason. Features Anno 1602 doesn't
have go into the table "Neu im Rework".
