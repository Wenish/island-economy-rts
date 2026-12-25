# Free Trader ships sail with some randomness

Status: done
Created: 2026-12-25 · Updated: 2026-12-25
Next step: none

## Goal

Free Trader ships no longer follow each other in a line. They spread out with random targets, stays and courses, and harbours with a
fair offer are still served first (DD-125).

## Acceptance criteria

- [x] Offers first, one ship per offer harbour, weighted random cruise otherwise
- [x] Random stays, idle times and first departure, slight bows over open water without a stop
- [x] Own seeded stream `TraderRng`, older saves seed it on load, save format stays 20, protocol 37
- [x] Tests green, client builds, smoke test and TCP regression pass

## Context pointers

- `src/IslandEconomyRTS.Simulation/Systems/Maritime/FreeTraderShipSystem.cs` – all rules and tuning constants
- `tests/IslandEconomyRTS.Tests/Maritime/FreeTraderShipTests.cs` – routing tests on the Late Game world

## Result

- Late Game world, 4 traders, 50 settlements, 2 game hours without offers: ship pairs with the same target 56.7 % before, 0.4 % after.
- Ship systems in the same world: 2.3 µs per tick before, 4.9 µs after (budget 50 ms).
- Not checked: Steam transport, the windowed bench (another task was using Godot), the look in a running match (only recorded tracks).
