# In-game GUI mockup in Penpot

Status: done
Created: 2026-12-22 · Updated: 2026-12-22
Next step: none. Follow-up is a client handoff to rebuild the in-game UI from these frames.

## Goal

Analyse every in-game GUI element the client offers (HUD, panels, build menu, selection panels,
fleet, trade, diplomacy, military, statistics, notifications, pause/save) and design a professional,
desktop-grade mockup of the whole in-game GUI in Penpot (file "Island Economy Rts"), including a
consistent goods icon set that can be exported to the client. Mockup only: no client code changes.

## Acceptance criteria

- [ ] Inventory of all in-game views, their elements, data, actions and states (WP-0 result below)
- [ ] Goods icon set: one consistent style, every good of the content data, each icon a component
      on its own board (exportable as SVG/PNG at 32/64 px)
- [ ] In-game design system additions on its own page (HUD tokens, resource chip, panel, tab, tooltip,
      notification, progress, slot) built on the menu design system of page "00 Design System"
- [ ] 1920x1080 frames for every in-game view, split over several pages (no page with > ~8 frames)
- [ ] Every view has exactly one clear primary action; mechanics are explained in planned tooltips
- [ ] No AI tells: no em/en dash, "·", semicolons, curly quotes, arrows or ellipsis in texts or layer
      names; no coloured left border on cards, no gradient blobs, no emoji, no glassmorphism, no
      decoration without a use for the player

## Constraints

- User brief 2026-12-22: professional, serious desktop game; UI/UX principles; every element useful;
  readable but fitting font; tooltips for mechanics instead of overloaded panels; clear primary action
  per view; goods icons close to reference icons from the web, all in one style, quick to export;
  usability and clarity are top priority; split work over pages so Penpot does not crash.
- Penpot limits (from menu-mockup): <= 30 text shapes per call, changing `characters` of an existing
  text does not re-render, recreate the text shape instead.
- Feature set must match what client + simulation actually offer (WP-0). UX necessities may be added
  and are marked "New" in the frame notes; they are proposals until the user confirms.

## Context pointers

- `.claude/handoffs/2026-12-22-menu-mockup.md` – menu design system decisions (fonts, palette, rules)
- `client/scripts/Game/*`, `client/scripts/UI/*`, `client/scenes/*` – in-game HUD and panels
- `src/IslandEconomyRTS.Simulation/Content/Data/*` – goods, buildings, tiers (icon list, real values)
- `docs/research/Anno1602-FeatureMatrix.md` – feature scope

## Work packages

### WP-0 Explore in-game GUI [x]
Agent: Explore
Do: Inventory of every in-game view/panel, element, shown data, actions, states, hotkeys; list of all
goods, buildings by category, population tiers and needs from content data.
Result: done. All UI built in code (Hud.cs, UI/Panels/*, Game/MatchControls.cs, UI/Minimap.cs, ChatPanel.cs).
Views: top bar (coins+net, settlement, 24 goods as clipped text, population, 7 text buttons, clock, speed,
menu), victory banner, toasts (max 5, not clickable), permanent 4-line key hint, construction sidebar
(tools, surfaces, 7 categories, text-only 2-col grid, locked = 55% alpha), placement preview + cursor
tooltip, selection panels bottom left (Building: production/residence/warehouse/Kontor/shipyard/castle/
defence/service, Ship single+multi, Unit, MarketCart), windows (Cargo, Free Trader, Foreign trade, Trade
offers, Trade routes, Finance, Cities C, Ships L, Diplomacy Y (German!), Statistics G graphs, Events N,
Pirate nest, Native village), minimap 210 px diamond, large map M, score list, chat, match menu/game
over modal, reconnect overlay, health bars, debug F8/F7.
Hotkeys: WASD/QE/wheel, Home, Tab, F focus, Space pause, F1-F3 speed, C Y L G N M, T K B Del/X, R rotate,
Ctrl+1-9 groups, V U H O units, Alt bars, Enter chat, F5 save.
UX problems: goods bar text only + no low/full flags, 7 text buttons, tiers/happiness hidden, BBCode
walls, no primary emphasis, disabled reasons only in tooltips, Esc closes 4/14 windows, toasts not
clickable + no priority, no production table (GDD 26.5), no finance history, routes not on map, no
fertility/territory overlay toggles, no font, no icons.
Content: 25 goods (coins, wood, tools, bricks, food, cloth, alcohol, tobacco_products, spices, cocoa,
clothes, jewelry, wool, sugarcane, grain, iron_ore, cattle, tobacco, gold, bast, flour, iron, swords,
muskets, cannons), iconId = icon_<id>. 5 tiers Pioneers..Aristocrats. 5 ships, 4 land units.
GDD UI requirements: docs/GameDesignDocument.md §26 (lines 2552-2696).

## Screen concept (WP-1..5)

- HUD: top bar 48 px (settlement switcher, treasury + net/min, population + tier counts, pinned goods,
  victory progress, 4 window buttons Economy G / Fleet L / Diplomacy Y / Events N, clock, speed, menu);
  bottom-centre dock (Build = primary, Road T, Quay K, Bridge B, Demolish X); selection panel bottom
  left; minimap + layer toggles + score bottom right; notifications stack right.
- Windows consolidated (proposal): Economy (Goods, Population, Finance, Statistics), Fleet (Ships,
  Trade routes), Diplomacy, Events. Cities list becomes settlement switcher + Population tab.
- Pages: 10 Ingame Design System, 11 Icons, 12 HUD + build, 13 Selection panels, 14 Economy windows,
  15 Fleet and trade, 16 Diplomacy and world, 17 Overlays and system. Each frame gets a Notes board.

### WP-1 Penpot audit + in-game design system [x]
Agent: inline (Penpot MCP)
Do: Read page "00 Design System" tokens, create page "10 Ingame Design System" with HUD components.
Result: done. Page "10 Ingame Design System": "DS 1 Foundations" (colour tokens with usage, player
colours, type scale, spacing, radius and elevation, layout zones), "DS 2 Components and states"
(buttons, pills, keycaps, resource chip states, goods cell, condition rows, build card states,
notification priorities, tooltip types, rules for every view, icon rules) and the shared HUD main
components. Final audit: no em or en dash, middle dot, semicolon, ellipsis, curly quotes or arrows
in any text or layer name on all 11 pages (menu pages 00 and 01 had 14 semicolons, fixed).

### WP-2 Goods icon set [x]
Agent: inline (Penpot MCP)
Do: Page "11 Goods Icons": one 64x64 board per good, shared grid, stroke and palette rules, components.
Result: done. Page "11 Icons": board "Goods icons" (25 components icon_<id>, path Icons / Goods, 64 px,
3/4 view, light top left, 3 tones, outline 2.5 px #1C1611, exports SVG + PNG 1x/2x) and board "UI icons"
(62 monoline components ui_<name>, 24 px, stroke 1.75 #ECE5D5: windows/HUD, build tools, cat_*, tier_*,
states/actions). SVG sources live only in Penpot storage during the session; re-export from Penpot.

### WP-3 Core HUD frames [x]
Depends on: WP-1, WP-2
Do: Page "12 Ingame HUD": default HUD, build menu, building selected, residence selected, warehouse.
Result: done. Page "12 Ingame HUD and build": H01 Default HUD (notifications, treasury tooltip),
H02 Build menu open (drawer, cards by tier, locked, missing material, building tooltip), H03 Placing
a building (reach, supplier badges, footprint, mode banner, cursor tooltip), H04 Island stock dropdown.
Shared main components on page 10 board "Shared HUD parts": World backdrop, Top bar, Build dock, Map
cluster (goal + score + minimap + layer toggles). Data set: 449 residents (412 Pioneers, 37 Settlers),
goal 37/140 Settlers, Trading Post II capacity 50. Selection panels moved to WP-3b (page 13).
Helpers (session storage): frame, notes, panel, btn, pill, bar, cell, tooltip, notif, card, gicon,
uicon, tw/th (text size estimates: Penpot computes text size async, never read t.width right away).

### WP-3b Selection panels [x]
Result: Page "13 Ingame selection panels": S01 Weaver waiting for input, S02 Settler House upgrade
blocked, S03 Trading Post, S04 Ship docked, S05 Land units. Each with Notes board. H02 and H02b reworked
after DD-086 into one 1000 x 212 build panel (pin P). Hover = raised + grey outline, placing = brass.
Gotchas: a new child added to a main component does not reach existing instances (replace the
instances), shape proxies are not === so indexOf on children fails, use setParentIndex(n) directly.

### WP-4 Management screens [x]
Result (partial): Page "14 Ingame economy windows": E01 Goods overview (table + deficit detail with
Build Weaver primary), E02 Population (tier cards, unlock progress), E03 Finance (30 min chart, per
minute lines, tax sliders with preview and Apply). E04 Statistics is described in E03 notes (tab only).
Page "15 Ingame fleet and trade": F01 Fleet list (primary Assign route), F02 Trade route editor docked
left 600 wide, F03 Cargo transfer (primary Unload all). Page "16 Ingame diplomacy and world": D01
Diplomacy (players, relation factors, agreements, offers, other parties natives and pirates, primary
Propose trade agreement). Natives and pirates are covered by "Other parties" instead of own frames.
Cleanup pass TODO (Cloth use was too high, real use 37 Settlers x 0.005625 = 0.2 / min):
H01 urgent notification text ("out of Cloth" -> "runs out of Cloth", 4 t left, about 20 min),
H04 Cloth row "Empty in 2 min" -> 20 min and "-1.6 / min" -> "-0.2 / min", H04 tooltip "used 1.6",
E01 Cloth row Used 1.6 / Balance -1.6, pill "Deficit 1.6 / min", "runs out in 2 min",
"Afterwards ... +0.3" -> "+1.7". Tax numbers in E02/E03 are illustrative, check tax formula.
Found cloth text ids: page 12 "Isla Verde is out of Cloth" ...adcf, "Empty in 2 min" ...d529,
"-1.6 / min" ...5ec8, "+0.3 / min" ...3f05 (check which row), tooltip "used 1.6" ...e39c. Page 14:
"1.6" ...d5f7, "-1.6" ...cc6f, "+0.3" ...ede4 (check row), "Deficit 1.6 / min" ...5e53, "runs out in
2 min" ...d919, three stacked "Afterwards ... +0.3" texts ...286b, ...abdd, ...4dd7 (keep one).
Weaver 2 Wool -> 1 Cloth per 31 s = 1.9 / min, needs 2 Sheep Farms, so Afterwards is about +1.7 / min.
Cleanup done 2026-12-22: all cloth numbers fixed. Also fixed a story contradiction: the island already
has a Weaver that waits for Wool (H01, S01), so O01, E01 and the H04 tooltip now point to Go to Sheep
Farm instead of Build Weaver. storage.retext used indexOf (always -1) and could drop the new text
under a background, patched to findIndex by id; hidden texts in H04 and E01 were raised.
Also: helper storage.text must sanitize "/" in layer names (trailing "/" is rejected by Penpot).
Depends on: WP-3
Do: Page "13 Ingame Panels": fleet/ship, trade route editor, statistics, finances, diplomacy, military.
Result:

### WP-5 Overlays and system [x]
Result: Page "17 Ingame overlays and system": O01 Events log N (unresolved first, priority chips,
detail with fix list, primary Build Weaver), O02 Match menu (scrim above HUD, primary Resume Esc),
O03 Victory (HUD hidden, standings, primary Return to main menu, defeat and MP variants in notes),
O04 Reconnecting (attempt 3 of 20 as in ReconnectOverlay.cs, primary Retry now), O05 Player lost
with host banner after the 90 s wait (DD-078, primary Wait 90 s longer) and chat open (All, Team,
Private, system lines). Tooltip catalog moves to the design system docs on page 10.

## Decisions

- 2026-12-22: Reuse menu design system (Spectral + Source Sans 3, ink-teal, parchment, brass primary)
  so menu and in-game read as one product.

- 2026-12-22: DD-086 (user): one build panel bottom centre, pinnable with P, max about 10 % of a 1080p
  screen (1040 x ~210 px), still fully useful (tabs, search, cards with name + cost by tier, tooltips).
  Not two modes (big drawer plus compact bar): user rejected the big drawer covering half the screen.

## Open questions

- Code contradicts DD-086: client/scripts/UI/Hud.cs BuildConstructionMenu is a fixed right sidebar.
  Needs a client handoff when the in-game UI is rebuilt.
