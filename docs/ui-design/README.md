# UI design reference (from Penpot "Island Economy Rts")

Source of truth for the client UI rebuild (DD-084, DD-085, DD-086, DD-087). Everything here was
exported from the Penpot file on 2026-12-22.

- `frames/*.jpg`: every mockup frame at 1920 x 1080 (open with an image viewer or the Read tool).
- `specs/<page>-<frame>.txt`: exact shape tree of each frame. One line per shape:
  `<type> "<layer name>" x,y wxh fill <hex[@opacity]> stroke <hex/width/align> r<radius> shadow <dx,dy,blur,color@op> op<opacity>`
  and for texts `font <family> <weight> <size> [ls<tracking>] [uppercase] <colour> [align] "<text>"`.
  Coordinates are relative to the frame's top left, in px at 1920 x 1080 (UI scale 100 %).
  Type letters: B board, R rectangle, T text, P path, G group, E ellipse.
  Use `grep -n '"Button' specs/12-hud-h01-default-hud.txt` style searches instead of reading whole files.
- Icons: `client/assets/icons/goods/icon_<id>.svg` (64 px, 25 goods) and
  `client/assets/icons/ui/ui_<name>.svg` (24 px monoline, 62 glyphs, stroke #ECE5D5).
- Fonts: `client/assets/fonts/` Spectral (Regular, Medium, SemiBold) and Source Sans 3 (variable wght), OFL.

## Tokens

| Token | Hex | Use |
|---|---|---|
| bg | #0E171C | screen background, window scrims, keycaps |
| surface | #15222A | windows, top bar, dock, panels |
| surface2 | #1B2B34 | rows, cards, cells |
| raised | #22343E | hover, selected row, secondary button fill |
| line | #2D424D | dividers, quiet borders |
| lineStrong | #3D5662 | inputs, secondary button outline |
| text | #ECE5D5 | main text, icons |
| text2 | #AEB6B2 | secondary text |
| text3 | #7C8885 | hints, labels, overlines, hover outline |
| brass | #C9A24A | the one primary action per view (text on brass #1B150A, key hint #6B5828) |
| brassHover | #D9B562 | primary hover |
| focus | #8CC3D6 | keyboard focus ring, info, full storage |
| success | #7DB07E | positive balance, met condition, ready |
| warning | #D9A441 | risk, running low |
| danger | #C8573F | loss soon, destructive |
| scrim | #070B0E | modal backdrop at 55 to 72 % |

Player colours 1 to 8: #3E7CC4 #C24A3C #4F9A58 #D1B43A #8A5AB8 #D27A35 #3FA5A5 #B8B8B0, always with name and slot number.

Type scale: Display Spectral SemiBold 56 (menu title), Victory Spectral 44, screen title Spectral SemiBold 32,
window/modal title Spectral 28, detail heading Spectral 24, section title Spectral Medium 22,
body Source Sans 3 Regular 16 (menu) / 15 (in-game rows, buttons), UI control Source Sans 3 SemiBold 15,
secondary Source Sans 3 14 / 13, overline Source Sans 3 SemiBold 11 to 12 uppercase tracking 1.2.
Numbers use tabular figures (OpenType `tnum`). Text is never smaller than 13 px at 100 %.

Spacing 4 8 12 16 24 28 32. Window padding 28, panel padding 16, list row height 60, primary button
height 44 (menu 52), compact button 36. Radius: 4 inputs and keycaps, 6 cards rows tooltips,
8 panels banners, 10 windows modals, 11 pills. Only windows, modals, banners and tooltips cast a shadow.

## Rules that apply to every view

1. One brass primary action per view. It names the next useful step ("Go to Sheep Farm", not "OK").
   Primary sits bottom right of the content column in a fixed footer, Back bottom left. Enter = primary, Esc = back.
2. Button kinds: primary (brass fill), secondary (raised fill + lineStrong outline), ghost (text only,
   navigation), danger (outline only, always followed by a confirmation). Disabled actions stay
   visible and say why (next to a disabled primary, in the tooltip elsewhere).
3. Numbers carry a unit and a direction: 0.2 t / min, +142 / min, about 20 min.
4. Plain sentences. No em or en dash, no middle dot, no semicolons, no ellipsis character, no curly
   quotes, no arrows. Long single-line text is cut with three dots and shows in full in a tooltip.
5. No coloured side stripes on cards. State shows through icon, word, outline or fill. Colour never alone.
6. Esc closes the top layer first: tooltip, menu, tool, window, then the match menu.
7. Every list row has a jump: Go to, Review or Show on map.
8. Tooltips open after 400 ms hover or on keyboard focus, max 380 px wide, title + 1 to 3 sentences +
   footer line with default or consequence. Types: label (name + hotkey), mechanic, building.
   Tooltips never hold the only copy of a number the player needs to act.
9. Nothing leaves the screen. Pages never scroll, only named regions inside panels. Scrollbars 6 px,
   visible while content overflows. Sticky table headers. Dialog max height = screen height - 128.
   Popups keep 16 px to screen edges and flip above when there is no room below. Dropdowns show max
   8 items. New chat lines only follow the bottom when the player is at the bottom, otherwise a
   "3 new messages" button appears. Every label survives 35 % longer text.
10. Layout: content column max 1600 px centred, margins min 64 px. Auto UI scale = screen height / 1080,
    never below 80 % (1280 x 720 runs at 80 % = 1600 x 900 logical), manual override 80 to 150 %.
    21:9: column stays 1600, lobby chat becomes a fixed 400 px side panel when width >= 2200.

## In-game layout zones (1920 x 1080)

- Top bar: full width, 48 high. Settlement switcher (Tab), treasury + net / min, population + tier
  counts, pinned goods of the island under the camera, All goods (H04), window buttons Economy G,
  Fleet L, Diplomacy Y, Events N (unread badge), clock, speed (Space, F1 to F3), menu (Esc).
- Notifications: top right, 340 wide, at most 3 (urgent, warning, info), newest on top, the rest
  collapse into a chip. Click jumps to the place. Urgent stays until solved or closed, others fade
  after 12 s into the Events log.
- Selection panel: bottom left, 420 wide, also hosts the chat when open.
- Build panel: bottom centre, 1000 x 212, pinnable with P (DD-086). Build dock: bottom centre 316 x 64,
  always visible (Build, Road T, Quay K, Demolish X). The frames still show the old Bridge B tool, roads
  build bridges by themselves now (DD-093).
- Map cluster: bottom right, goal, score, minimap, layer toggles (Territory, Routes, Pirates). The frames
  still show a Fertility toggle here, it moved to the large map (DD-115).
- Windows open at 240,140 with 1440 x 800 and leave top bar, dock and map cluster visible. Docked
  editors such as the trade route editor take the left 600.
- Goods chip thresholds: low under 10 minutes of use or under 20 % of capacity (amber + falling trend
  icon), empty soon under 25 minutes with no production, red + warning icon when empty while needed,
  blue bar when full.

## Frame notes

The notes boards of the Penpot file, per frame. "New" marks what the client did not have before.

### Menu flow (frames/01-*.jpg, specs/01-menu-*.txt)

- **Start picture and loading screen** (DD-119, not in Penpot): old hand-drawn sea chart, ink and washes on yellowed
  paper. `SeaChart` draws it, `sea_chart.gdshader` adds paper and pen, the islands are those of the main menu. The boot
  splash is a picture of it. After a change render it again with `Godot --path client -- --no-steam
  --splash-shots=<dir>` (needs a window) and copy `boot_splash.png` to `client/assets/splash/`. The same call saves the
  loading screen at 16:9, 21:9 and 16:10.
- **01 Main menu**: Primary Continue loads the latest compatible save. Without a save, Singleplayer
  becomes primary. If a multiplayer match is still running, Rejoin takes its place. Every entry says
  where it leads (right-aligned hint), no tooltips needed. Steam status once, bottom left. Development
  scenarios only in debug builds. A long save name is cut with three dots.
- **02 Multiplayer, lobby browser**: Primary Join lobby for the selected row, Create lobby secondary
  (Ctrl N). One hub replaces Multiplayer, Browse, Steam lobby and Connecting. List shows map, victory,
  players and ping. Details panel lists every rule before joining. Other game versions stay visible,
  greyed out, with the reason. List scrolls under a sticky header, details panel scrolls on its own,
  tabs, search and footer fixed.
- **03 Create lobby (dialog)**: replaces Create Steam lobby, Host direct match and Join saved match.
  Continue saved match lists multiplayer saves, saved players get their old slot back. Max connections
  explained in a tooltip, range 2 to 16 in a stepper. Body scrolls, title and buttons fixed.
- **04 Direct connect**: Primary Connect. Click on a recent address fills both fields. Hosting yourself
  lists local IP addresses with Copy. Port and security note in a tooltip. Recent list shows last 5,
  local address list scrolls after 4 adapters.
- **05 Connecting**: modal, Esc returns. Three steps show where it hangs. Only action Cancel.
- **06 Connecting, failed**: failed step stays visible with what to do next. Primary Try again. For a
  version mismatch Back becomes primary. Long errors wrap, dialog grows to max height, then scrolls.
- **07 Singleplayer, match setup**: Primary Start match. Same layout as the lobby. Players: own row and
  AI rows, Add AI opponent instead of ten Closed rows. AI levels not available yet listed but disabled
  ("Later"). Natives Off, Few, Normal, Many. Victory target stays visible, disabled for Continuous.
  Players list scrolls from 5 rows, earlier on low screens (at least 2 rows stay visible), Add AI
  opponent stays fixed under it. Rules panel scrolls with sticky section titles. The map panel takes the
  remaining height: preview 376 px down to 200 px, map fields scroll when they do not fit.
- **08 Lobby, host**: Primary Start match opens the confirmation (09). One players table with ping,
  status and row menu (Move to spectators, Kick). Lobby opens as soon as it is created. Ready status
  for guests, host may start anyway. Slots and spectators scroll together, chat log scrolls above a
  fixed input, tab content scrolls under fixed tabs (see 08b).
- **09 Start confirmation**: sums up who plays, who is not ready, which slots close. Enter confirms,
  Esc cancels, summary updates live.
- **10 Lobby, guest**: Primary I'm ready, then Not ready in secondary style. Guests pick their colour,
  taken colours disabled and show who has them. Settings are read-only text, not disabled inputs.
  Open slots offer Take. Watch as spectator one click away. Colour list (8) opens upward without room.
- **11 Load game**: Primary Load game. Delete asks for confirmation. Details panel shows map,
  population, players. Saves that cannot be loaded stay listed with the reason.
- **12 Settings, display**: Primary Apply, only enabled with changes, dots mark changed rows. Back with
  unsaved changes asks Apply or Discard. Display tab: window mode, resolution, auto UI scale, 21:9
  layout, VSync, frame limit (+ monitor, 3D render scale). Steam App ID moves to Advanced. Category
  list fixed, settings panel scrolls, footer fixed.
- **21:9 main menu / lobby, 1280 x 720 lobby**: see rule 10.

### HUD and build (frames/h0*.jpg, specs/12-hud-*.txt)

- **H01 Default HUD**: world is the focus, HUD at the edges. Primary Build in the dock. Removed: the
  permanent 4-line key hint (shortcuts move into tooltips and Settings, Controls). Tooltips on treasury,
  population per tier with happiness, every goods chip (stock, capacity, production and use / min),
  every icon button (name and key).
- **H02 Build menu open**: one 1000 x 212 panel. Click card starts placement. Hover raises the card with
  a grey outline, card being placed gets brass outline. Enter picks hovered card, Esc or Build closes
  unless pinned. Pin (P). Tabs: all 7 categories with name and icon, locked categories readable in
  text3 with unlock in tooltip. Cards grouped by unlocking tier: art tile with output good, name,
  coin cost, missing material icon + amount in red, locked cards with a lock in the art tile and the progress, tier icon and "42 / 75"
  (DD-127, differs from the Penpot frame, the tooltip shows it as a bar). Search via
  icon or typing, replaces the tab row, matches name, good or tier word. Card row scrolls sideways
  (wheel, chevron, drag), right edge fades. Building tooltip: name, footprint, purpose sentence,
  recipe with icons and cycle time, cost, upkeep, placement need, balancing hint, controls line.
- **H02b Kept open while placing**: Esc first cancels the building, second Esc closes only when unpinned.
  Never overlaps selection panel or map cluster. Card tooltip opens above the panel.
- **H03 Placing a building**: tool stays active after each placement. Mode banner names the building
  and the 3 controls. Footprint green ok, red blocked tile, amber rule broken (coast, river, mountain
  edge), reason is the first line of the info card. The card sits fixed top left under the top bar
  instead of at the cursor, so it never hides the site (DD-098, differs from the Penpot frame). Dashed reach area of the carrier, raw-good
  producers inside get a badge (plus in reach, cross too far). Service buildings tint the houses they
  would serve green, houses in reach without a shared road amber, the fire station does so for every
  building it protects. The same marks show while the building is selected (DD-099). Info card: status pill, cost with
  icons (missing red), suppliers in reach, houses served, road state, expected output / min (New).
- **H04 Island stock dropdown**: opens from All goods. Primary Open goods overview (G). Sorted by
  urgency, filter chips. Row: icon, name, state text, stock / capacity with bar, net / min, pin toggle.
  Pinned goods show in the top bar (default Wood, Tools, Bricks, Food, Cloth, Alcohol). Max 640 high.

### Selection panels (frames/s0*.jpg, specs/13-sel-*.txt)

- **S01 Production building**: primary always targets the current blocker (Go to Sheep Farm, Build road,
  Clear ruin, Repair). Order: status pill + efficiency, production flow with stock and cycle progress,
  suppliers in reach with state, facts (carrier, upkeep, workers). Secondary Pause, Demolish (icon,
  confirmation with refund). Status words: Producing, Waiting for input, Output full, No road, Missing
  fertility, No resource, Paused, No workers, Burning. Hovering a supplier row highlights it on the map.
- **S02 Residence**: primary Upgrade, disabled with the reason in one line below. Happiness with trend,
  growth needs with supply level, services in reach, upgrade checklist (plus met, cross not met, lock
  needs unlock), taxes. Upgrade automatically option with tooltip, applies to Ctrl+click selection.
- **S03 Trading Post**: primary Trade menu, Trade routes secondary. Tabs Stock, Trade offers, Ships docked,
  constant height. Stock grid 3 columns sorted by urgency. Click title to rename (1 to 32 chars).
  "Keep building material" toggle (was Lock building material) with tooltip. Demolish only when nothing
  depends on it, confirmation names the consequence.
- **S04 Ship docked**: primary Transfer cargo when docked at own post (F03), Assign route at sea, Trade
  at the Free Trader. One tile per hold, empty outlined. Route card with state pill, click opens editor.
  Orders Stop (U), Unload all, Repair, Found settlement, Sell ship, Mount cannon, disabled ones say why.
  Multi selection: "3 ships" with list.
- **S05 Land units**: primary Attack move (V). One row per unit type with count, role, health, click
  keeps only that type, Shift+click removes. Orders Stop U, Hold H, Heal, Dismiss (danger), Formation O.
  Enemy units same panel without orders. Control group number tag on the title.

### Windows (frames/e0*, f0*, d01, o0*.jpg)

- **E01 Economy, goods**: per good stock, capacity, produced, used, import, export, balance, trend for one
  island or all. Primary follows the selected deficit. Rows sort by balance, deficits first, column
  headers sort. Detail pane: chain, steps, sellers with price. Scope selector top right.
- **E02 Economy, population**: tier cards (reached filled, unreached outlined with start condition), needs
  in percent, unlock progress, scope selector. Primary Show houses missing <good> (highlights on map).
  Key C opens this tab (old Cities window).
- **E03 Economy, finance**: 30 min income/expense chart sampled every 10 s, hover values. Six finance
  lines + construction spending. Tax sliders preview coins / min and happiness, nothing changes until
  Apply (primary), Reset. Debt: red value + "In debt" pill, limit -5000 in tooltip. Statistics tab keeps
  the existing graphs in this chart style with a goods list on the left.
- **F01 Fleet**: name, type, status pill, route, cargo, health, upkeep, jump. Primary Assign route to the
  idle ship (else New route). Click selects and closes, crosshair jumps without closing, double click
  renames. Count against fleet limit in the header.
- **F02 Trade route editor**: docks left 600, map stays live. Primary Save route, edits are drafts,
  Unsaved changes + Revert, closing asks once. Numbered brass stop markers and dashed legs on the map.
  Stop cards with move up/down/remove and instruction rows. Add stop by clicking a post on the map or
  from the list. Ships on the route, Assign selected ships. Warnings inline at the stop.
- **F03 Cargo transfer**: primary Unload all, Load all (New) fills free holds with the next stop's goods.
  Click 10 t, Shift all, Ctrl 1 t. Drag and drop. Not docked: message + Dock at nearest post.
  Free Trader and foreign posts use the same layout with prices, primary Buy or Sell.
- **D01 Diplomacy**: players, relation value with factor lines, agreements, incoming offers banner with
  expiry, tribute amount with presets, Declare war danger with confirmation listing effects. Primary
  follows the state (Propose trade agreement, Offer peace, Offer alliance). Other parties: natives and
  pirates. Peaceful mode hides Declare war. English only.
- **O01 Events log**: unresolved first (badge counts these), priority chips, topic tabs, Show resolved,
  Mute per kind. Detail with fix list, primary = fix of the selected event. Every row has a jump.
  Fires are urgent until they are out, burned down buildings until the ruin is cleared (DD-103).
- **O02 Match menu**: Esc when nothing else is open. Primary Resume. Last save time visible. Scrim covers
  the HUD. Multiplayer: game keeps running, only host sees Pause for everyone and Save.
- **O03 Victory**: HUD hidden, standings sorted by goal value then score, own row raised and marked
  "you". Primary Return to main menu, Keep playing and Show statistics secondary. Defeat variant same
  layout. Multiplayer: Keep playing host only, others Return to lobby.
- **O04 Reconnecting**: attempt counter (of 20), time to next attempt, host name, primary Retry now.
  Policy line only for Pause and wait. Failure state "Could not reconnect".
- **O05 Player lost, chat open**: banner with countdown for everyone, host gets Wait 90 s longer
  (primary) and Continue without <name> after the wait. Chat with Enter, tabs All, Team, Private,
  newest next to the input, system lines grey with time, private blue, channel tag, counter near the
  200 limit, Esc closes. Chat sits above the selection panel area and hides it while open.
