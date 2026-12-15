# Play guide

Follow [setup](../README.md) first. Quick Play opens a continuous game with one Medium AI. For a race select **Singleplayer → Economic Skirmish** in the victory selector or launch scenario 7. Choose the standard start, normal speed and the default target for the walkthrough.

## From the first port to 350 Settlers

1. Select your ship and choose **Found Settlement**. Place the 3×3 Trading Post on a free coast near the ship. Its cost is 500 coins, 10 wood and 3 tools. Remaining goods enter that island's inventory up to capacity. Your other islands have separate stock.
2. Drag a road from the edge of the post. Connect a Forester near trees and a Fisherman's Hut on the coast. Rotate with R. Green tiles are valid, red tiles show obstructions and amber indicates another requirement such as cost. Read the cursor hint before placing. Right-click or Escape cancels.
3. Build a Marketplace and drag a rectangle of Pioneer Residences near it. Aim for at least ten houses. Roads must touch the footprints on an edge. Click a building to check connections, goods and work status. Carts carry goods to and from warehouses. Keep food and wood coming in before expanding.
4. Check **Finance** for income after upkeep. Raising taxes trades happiness for revenue. At 50 Pioneers connect a Sheep Farm and Weaver on a sheep-fertile island. Supply cloth before upgrading. At 60 Pioneers add a Chapel near the residential district. Keep some Pioneers as you expand.
5. Click a full house and check the upgrade requirements. Eight residents, food, Marketplace access, 70 happiness, 120 coins, 3 wood and 2 tools are required. Upgrade manually or enable automatic upgrades. Settlers need food and cloth for growth. Marketplace and Chapel coverage improve happiness. A full Settler house holds 15, so plan for at least 24 upgraded houses.
6. Buy tools at the central Free Trader. Select the ship, right-click the pier, wait for docking, trade, return to your post and unload. Tools cannot be produced locally. At 50 Pioneers a connected Small Shipyard can build another ship for 1,200 coins, 25 wood, 10 tools and 5 cloth.
7. Dock at your post, load supplies for a second post and local production, then sail to Cane Key in the northeast. Found there. Once you have 15 Settlers, grow sugarcane and distil alcohol for a happiness bonus. Leave enough wood and tools to build roads and facilities.
8. Open **Trade Routes**, create a route and add both posts. Load alcohol at Cane Key and unload it at home. Add the reverse supply leg for wood if needed. Save the route, select the ship, assign it and resume. Check warnings after a full circuit. Manual orders suspend automatic work until resumed.
9. Expand food, cloth, storage and service coverage as the population grows. The first player to reach the configured Settler count wins. The result screen lists scores and duration. Continuous Game has no target.

## Controls

| Input | Action |
|---|---|
| WASD or arrows, middle drag, optional edge scrolling | Pan |
| Wheel, Q/E, Home, Tab, F | Zoom to cursor, rotate, return home, cycle islands, focus selection |
| Left click or drag, Shift, Ctrl/Cmd + 1–9 | Select, extend, store a group. Press the digit to recall. |
| Right click water or harbour, Shift + right click | Move or dock, queue a subsequent order |
| T, R, Delete/X | Roads, rotate footprint, demolish |
| Space, F1/F2/F3 | Pause, 1×/2×/4×. Only the host controls multiplayer speed. |
| F7 | Toggle 10-second FPS and ping graphs, jitter, traffic and sync status. On a guest, check **Resyncs** for repairs requested since joining, even if the overlay was hidden. See [F7 diagnostics](technical/Multiplayer.md#f7). |
| Escape, F5, F8 | Menu after cancelling tools, save on authority, development panel |

Opening the menu leaves the simulation running. Pause explicitly before planning. In Settings adjust camera movement, edge scrolling, fullscreen, UI scale, sound and autosaves.

## Launch a scenario

Use **Development Scenarios** or any one of these commands. Numbers 1–8 work in the same order. In Windows PowerShell substitute `& $env:GODOT` for `"$GODOT"`. With a packaged executable replace `"$GODOT" --path client` with its path.

```sh
"$GODOT" --path client -- --scenario exploration
"$GODOT" --path client -- --scenario economy
"$GODOT" --path client -- --scenario population
"$GODOT" --path client -- --scenario maritime
"$GODOT" --path client -- --scenario finance
"$GODOT" --path client -- --scenario performance
"$GODOT" --path client -- --scenario skirmish
"$GODOT" --path client -- --scenario save_resume
```

| # | Check |
|---|---|
| 1 | Sail around obstacles and found a settlement. |
| 2 | Follow wool from farm to Weaver and cloth to inventory. |
| 3 | Inspect Pioneer and Settler needs, then interrupt a service road. |
| 4 | Watch a route between two islands and dock at the trader. |
| 5 | Recover from low treasury by adjusting taxes and upkeep. |
| 6 | Use F8 to inspect load. The menu lets you change building, residence, ship and route counts. |
| 7 | Play the complete economic race against Medium. |
| 8 | Press F5 during transit, leave, then Continue. Compare cargo and route progress. |

For AI versus AI run `dotnet run -c Release --project tools/Benchmark -- --pacing --mode ai --minutes 60`. Only Medium has distinct behaviour. Easy, Hard and Unbeatable currently run Medium. For two humans, co-op with separate economies, Steam and saved matches see [multiplayer](technical/Multiplayer.md).
