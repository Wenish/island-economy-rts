# Client UI rebuild from the Penpot design

Status: done
Created: 2026-12-22 · Updated: 2026-12-22
Next step: none. Follow-ups: host cannot seat a spectator (protocol change), Steam guests see "<host>'s match"
as lobby title, selection panels with tabs are 426 px instead of 420, lobby browser map marks are white.

## Goal

Rebuild the whole Godot client UI exactly as designed in Penpot (DD-084..087): menu, multiplayer hub,
lobby / match setup, and the complete in-game GUI (HUD, build panel, selection panels, windows,
overlays). Result must be an intuitive, professional desktop game UI that fits Anno 1602 gameplay,
with usability, simplicity and fun first. User 2026-12-22: "komplett so umsetzen, Feinheiten und
Details der Beschreibungen beachten", answer open questions yourself.

## Acceptance criteria

- [x] Every frame in `docs/ui-design/frames/` has a matching client view that looks like the frame
      (tokens, fonts, icons, spacing, states) and behaves as its notes in `docs/ui-design/README.md` say
- [x] Fonts Spectral + Source Sans 3, goods and UI icons from `client/assets/icons/` used everywhere
- [x] UI scale: auto = screen height / 1080, min 80 %, manual 80..150 %; nothing leaves the screen at
      1280 x 720, 1920 x 1080, 2560 x 1080
- [x] One brass primary per view, Enter = primary, Esc = back / closes the top layer first
- [x] No AI tells in any player-visible string: no em/en dash, middle dot, semicolon, ellipsis char,
      curly quotes, arrows (grep check in WP-10)
- [x] `dotnet test IslandEconomyRTS.slnx` green, client builds, Godot headless build ok,
      smoke test and chains scenario test pass (smoke has a pre-existing CheckMiningRig failure,
      see menu-features handoff, do not make it worse)
- [x] Windowed screenshots of the main views compared against the frames (WP-10)
- [x] Feature matrix rows updated

## Constraints

- Client never mutates game state. Only existing commands via `UiActions` / `SimDriver`. If a "New"
  feature needs a new simulation command, follow the `sim-feature` rules (command, host validation,
  tests, save/protocol version review) or make it client-side when it can be derived from state.
- UI built in C# code (current style), no big .tscn files. Never write `.uid` files by hand.
- Keep the public test hooks used by `client/scripts/Game/SmokeTest.cs`, `ScenarioTest.cs`,
  `MilitaryScenarioTest.cs`, `PirateScenarioTest.cs`, `NetworkSmoke.cs` working (Hud.Finance,
  Hud.Cities, Hud.ShipList, Hud.Statistics, Hud.Events, Hud.BuildingPanel, Hud.ShipPanel, Hud.Cargo
  with "CargoButton"/"DockButton"/"load_*"/"<dir>_<res>_1" button names, Hud.Routes API, Hud.Trader,
  Hud.Performance, Hud.NativeVillage, Hud.Minimap, Hud.UnitPanel, ConstructionTabs /
  InspectConstructionTab / ShowConstructionTab). If a window is merged into a tabbed window, keep the
  property as a facade (e.g. `Hud.Finance.Open()` opens Economy on the Finance tab) or update the
  test in the same WP.
- Text rules: English, plain sentences, see README rule 4. Numbers with unit and direction.
- Godot on Windows: `tools/godot/Godot_v4.8-stable_mono_win64/Godot_v4.8-stable_mono_win64_console.exe`
  (CLAUDE.md lists the macOS path). In a git worktree `tools/godot/` is missing: use the absolute
  path `C:/Users/Jonas/Documents/GitHub/island-economy-rts/tools/godot/...`.
- Penpot is not reachable for subagents. Everything needed is in `docs/ui-design/`.

## Context pointers

- `docs/ui-design/README.md` – tokens, rules, layout zones, notes per frame (read first)
- `docs/ui-design/frames/*.jpg` – visual reference per frame (Read tool shows images)
- `docs/ui-design/specs/*.txt` – exact positions, sizes, colours, fonts, texts per frame (grep them)
- `client/assets/fonts/`, `client/assets/icons/goods/`, `client/assets/icons/ui/` – exported assets.
  Penpot SVGs contain a `frame-background` rect without fill (renders black in ThorVG) and CSS
  `style=` attributes. WP-1 cleans them.
- `client/scripts/UI/UiTheme.cs` – current theme (replace)
- `client/scripts/Core/Palette.cs` – current colours (UiPanel, UiText, ...)
- `client/scripts/Core/AppSettings.cs:27-150` – UiScaleAuto / UiScale / ContentScaleFactor
- `client/project.godot` – viewport base 1600x900, stretch canvas_items, aspect expand
- `client/scripts/Menu/*.cs` – menu screens, `MenuScreen.cs` base, `MainMenu.cs` stack host
- `client/scripts/UI/Hud.cs` – HUD (top bar 165, selection slot 242, minimap 281, scoreboard 299,
  windows 343, construction menu 374, tooltip 598, toasts 722, input 906)
- `client/scripts/UI/Panels/*.cs` – windows and selection panels, `UiWindow.cs` window base
- `client/scripts/UI/UiActions.cs` – command submission from UI
- `client/scripts/Game/MatchControls.cs`, `ReconnectOverlay.cs`, `UI/ChatPanel.cs`, `UI/Minimap.cs`
- `.claude/handoffs/2026-12-22-ingame-gui-mockup.md` – WP-0 inventory of the old in-game UI
- `.claude/handoffs/2026-12-22-menu-mockup.md` – WP-0 inventory of the old menu

## Work packages

### WP-0 Gap list: mockup features vs. simulation/client [x]
Agent: Explore
Do: For every element in the README frame notes that shows data or triggers an action, find whether
sim state / command / client code exists. List gaps with the cheapest way (client-derived vs new command).
Result: done. Full list with path:line pointers and the 6 gap decisions in
`.claude/handoffs/2026-12-22-ui-rebuild-gaps.md` (every later WP reads its section there). Nearly everything
exists. Real gaps: keep playing after victory (new host meta command, WP-9), population in SaveHeader
(WP-2), import/export per island (client-derived, WP-6), no post-match lobby (guests return to main menu).

### WP-1 Foundation: assets, theme, scale, UI kit [x]
Agent: task-worker
Files: `tools/ui/clean_svg.py` (new), `client/assets/**`, `client/scripts/UI/UiTheme.cs`,
`client/scripts/UI/Kit/*.cs` (new), `client/scripts/Core/Palette.cs`, `client/scripts/Core/AppSettings.cs`
(scale only), `client/project.godot` (viewport base), a dev gallery screen `client/scripts/UI/Kit/UiGallery.cs`
reachable with `-- --ui-gallery [--screenshot=<png>]` via `LaunchOptions.cs`/`MainMenu.cs`.
Do:
1. SVG cleanup script: remove `frame-background` rects and `display: none` groups, inline CSS style
   into attributes, set UI icon strokes to #FFFFFF (tinted by modulate). Run it on all icons, keep
   output in place. Check they import headless.
2. Fonts: `UiFonts` with Spectral Regular/Medium/SemiBold and Source Sans 3 variations (400, 600, 700)
   via FontVariation, tabular figures (`tnum`) variant for numbers.
3. `UiTokens` (all README tokens, player colours, spacing, radius, sizes) and a new `UiTheme` built from
   them (Button kinds via theme type variations: PrimaryButton, SecondaryButton, GhostButton,
   DangerButton; LineEdit, OptionButton + popup, CheckButton as toggle, SpinBox stepper, TabBar,
   ScrollContainer with 6 px always-visible bars, ItemList, PanelContainer variants Surface/Card/Window,
   TooltipPanel, ProgressBar, HSlider, separators). Keep `Palette.Ui*` names compiling (map to tokens).
4. UI scale: logical design size 1920x1080 at 100 %, auto = height/1080 clamped to >= 0.8, manual
   override 0.8..1.5 from AppSettings. 3D render unaffected.
5. Kit widgets (C#, small, reusable): Btn factory (kind, text, key hint, icon, tooltip, disabled
   reason), IconButton (24 px ui icon, label tooltip with hotkey), Keycap, Pill (tone: neutral, success,
   warning, danger, info, brass), Overline label, GoodsIcon/UiIcon TextureRects (cached by id,
   tintable), ResourceChip (top bar), GoodsCell (icon, number, bar, state colours), ConditionRow
   (plus / cross / lock + text + value), ProgressBar thin, RichTooltip (custom tooltip via
   `_MakeCustomTooltip`: label / mechanic / building types, 400 ms, max 380 px), ScrollRegion,
   DataTable (sticky header, sortable columns, flexible name column, row hover/selected, ellipsis +
   full-text tooltip), ModalDialog (scrim, fixed title + footer, scrolling body, max height
   screen-128, Enter/Esc), WindowFrame (title Spectral 28, close X, tabs, footer with primary right),
   Toast/NotificationCard, SegmentedControl, Stepper, Toggle row, Dropdown helper (max 8 items, flips up).
6. UiGallery showing every component and state like `frames/design-system.jpg` and
   `frames/ds-2-components-and-states.jpg`. Take a windowed screenshot and compare.
Check: client build, Godot headless build without import errors, gallery screenshot looks like the DS frames.
Result: Kit in `client/scripts/UI/Kit/` (UiTokens, UiFonts, UiIcons, UiStyles, Ui factories, KitButton, KitLabel +
TextFit, RichTooltip, Badges, GoodsWidgets incl. BuildCard, Controls: ScrollRegion/Segmented/Stepper/TabStrip/
RadioCard/ToggleSwitch, PopupLayer + Dropdown, DataTable, Frames: ModalDialog/WindowFrame/NotificationCard,
UiGallery, README.md with API + token table). New `UiTheme` with variations, `Palette.Ui*` mapped to tokens.
`tools/ui/clean_svg.py` cleaned all 87 SVGs + writes `importer="keep"` .import files; icons rasterised at exact px.
Scale: viewport 1920x1080 (window override 1600x900), `AppSettings.ApplyUiScale` (auto h/1080 and w/1600, min 0.8,
manual 0.8..1.5 capped to a 1600x900 canvas), tooltip delay 0.4 s. Gallery: `-- --ui-gallery [--screenshot=x.png]`, 5 pages.
Verified: client build ok, headless editor build/import clean, gallery screenshots match DS frames, smoke test PASSED,
dotnet test 1528 passed. Leftovers: MenuScreen title colours still old (WP-2), window min size 1280x720 not enforced,
Godot added `NativeView.cs.uid` / `NativeVillageWindow.cs.uid` for older files (commit them).

### Track A (menu) – worktree, after WP-1

### WP-2 Menu screens [x]
Agent: task-worker
Depends on: WP-1
Files: `client/scripts/Menu/*` except MatchSetupScreen*, `MainMenu.cs` shell
Do: frames 01, 02, 03, 04, 05, 06, 11, 12, 21:9 main menu. New menu shell (backdrop + legibility
scrim + content column + fixed footer), MainScreen with Continue / Rejoin logic, Multiplayer hub
(tabs Steam lobbies / Direct connect, list + details, create lobby dialog), connecting modal with 3
steps and failed state, Load game with details and delete confirm, Settings with category list,
Display tab, dirty dots, Apply / Discard prompt, Records, Scenarios only in debug builds.
Check: client build, smoke test, windowed screenshots vs frames.
Result:

### WP-3 Match setup and lobby [ ]
Agent: task-worker
Depends on: WP-1 (after WP-2 in the same worktree)
Files: `client/scripts/Menu/MatchSetupScreen*.cs`, `MapPreview.cs`
Do: frames 07, 08, 08b, 09, 10, 21:9 lobby, 1280x720 lobby. Players table (slot rows, ping, status,
row menu, Add AI opponent, colour dropdown with taken colours), rules panel with sticky sections and
tooltips from the tooltip catalog, map panel, chat panel (scroll rules, new messages button), start
confirmation dialog, guest view with read-only settings, Ready / Not ready, spectators.
Check: client build, `tools/build/network-smoke.sh` equivalent or TCP lobby smoke, screenshots.
Result:

### Track B (in-game) – main tree, after WP-1

### WP-4a HUD shell: top bar, notifications, map cluster, stock dropdown [x]
Agent: task-worker
Depends on: WP-1, WP-0
Files: `client/scripts/UI/Hud.cs` (split into `UI/Hud/*.cs` partials or new classes), `UI/Minimap.cs`
(cluster frame + layer toggles only)
Do: frames H01, H04 and the shared HUD parts. Remove the permanent key hint. Settlement switcher,
treasury chip with tooltip, population with tier counts, pinned goods chips with states and
thresholds, All goods dropdown, window buttons with unread badge, clock, speed segmented, menu.
Notifications (max 3, priority, click jumps, fade into Events). Map cluster: goal card, score list,
minimap frame, layer toggles. Esc layering helper used by all later WPs.
Result: Hud split into `UI/Hud/`: TopBar (switcher popup, treasury/population rich tooltips, pinned ResourceChips in a
shrinking strip, window buttons + unread badge, clock, curse pill, speed segmented), Notifications (Notice record,
SimEventType -> urgent/warning/info in NotificationRules, max 3 that fit above the map cluster, "N more in Events",
urgent resolve rules, 12 s fade, client "runs out of" cards for need goods), MapCluster (goal, score, clipped minimap,
layer toggles), StockDropdown (H04), GoodsStock (thresholds), EscapeStack (`Hud.Escape`, MatchControls uses it),
BuildDock (Build toggles the old menu, now bottom centre) + HudConstruction/HudEvents partials. `Hud.OpenWindow/
ToggleWindow(HudWindow)`: Economy G = Finance, Fleet L = ShipList, Goods = Statistics (remap in WP-6/7). Minimap
layers territory/fertility/routes/pirates, AppSettings ShowTerritory/ShowFertility/ShowRoutes/PinnedGoods.
Verified: client build, Godot headless build, headless smoke PASSED, chains scenario windowed PASSED, screenshots vs
H01/H04 at 1600x900 and 1280x720 good. Pre-existing: headless chains fails (viewport 80 px since WP-1 scale), windowed
smoke `--screenshot` fails "cargo window closed while docking" (both also on the base commit). F1..F3 already bound.

### WP-4b Build dock, build panel, placement [x]
Depends on: WP-4a
Files: Hud construction code (moved to `UI/Hud/BuildPanel.cs`), `Build/BuildTool.cs` / `PreviewRenderer.cs`
(only the banner, cursor tooltip and footprint colours)
Do: frames H02, H02b, H03, DD-086. Dock 368x64, build panel 1000x212 with tabs + search + tier-grouped
cards + sideways scroll + pin P, card states, building tooltip, mode banner, cursor tooltip with
status pill, costs, suppliers, road state, expected output / min. Keep ScenarioTest construction hooks.
Result: New `UI/Hud/BuildPanel.cs` (7 tabs, locked in text3 + tooltip, search via icon or typing over the panel,
pin P kept per session, cards by unlocking tier, wheel/chevron/drag scroll with fades, Enter = hovered card, 1000 wide,
narrower between selection 420 and map cluster 260 zones), `BuildPanelCard` (88x128 states), `BuildPanelCatalog`
(entries incl. tree/field/paved/plaza cards, locks, purpose/needs/hint texts, content text sanitised), `BuildPanelTooltip`
(full H02 380 / compact H02b 300, above the panel), `BuildPanelPlacement` (`PlacementOverlay`: banner, cursor tooltip, badges).
`BuildTool`: structured `PlacementTip` (status pill, reason first, cost with missing flags, producers in reach n of m,
road state, expected output / min), `Badges`, `Placed` event (unpinned panel closes), no middle dots. `PreviewRenderer`:
token footprint colours, amber for rule tiles. Hud.cs: only cursor tooltip code removed + `RegisterBuildEscape()`.
ScenarioTest: checks panel width at 1600, card size, 212 height, planting order; shots 6-8 = H02/H02b/H03.
Verified: client build, Godot headless build, smoke PASSED, chains headless + windowed PASSED (8 shots). Leftovers: carrier
reach is CoverageOverlay amber fill (not dashed blue), MatchControls goal label at y 50 may overlap the banner (WP-9).

### WP-5 Selection panels [x]
Depends on: WP-4a
Files: `UI/Panels/BuildingPanel.cs`, `ShipPanel.cs`, `UnitPanel.cs`, `MarketCartPanel.cs`
Do: frames S01..S05 and notes (status words, blocker primary, checklist, Trading Post tabs, ship holds,
unit groups). 420 wide bottom left.
Result:
- New base `UI/Panels/SelectionPanel.cs` (420 frame, header with rename, group tag, Show on map, Esc via Hud.Escape) and retained widgets `SelectionWidgets.cs`. BuildingPanel split into partials (Production, Residence, Storage, Military): status pill, flow card, suppliers in reach (hover highlights in world), blocker primary, upgrade checklist (open first, capped), Trading Post tabs, no demolish icon on houses. ShipPanel (stats, holds, route card, orders, CargoButton kept), UnitPanel (type groups, formation, orders, Attack move), MarketCartPanel (holds, load/trade lists) rebuilt.
- Also touched: Hud.cs (slot width, Tool/History/Jump/Esc wiring, ShipPanel.OpenRoutes), GameRoot.cs (2 lines: Attack move hook, `--selection-shots`), SelectionTool (BeginAttackMove, Ctrl+click same houses), Sim/Selection (multi-house selection, hover id), SelectionRenderer (hover and group outlines), ScenarioTest ("Carrier:" check), new dev tool Game/SelectionShots.cs.
- Verified: client build ok, Godot headless build ok, smoke PASSED, chains (windowed), military and pirate scenario tests PASSED, dotnet test 1530 passed. Screenshots in scratchpad wp5/ (chains) and wp5/mil/ (units) match S01 to S05 closely.
- Kit issues worked around outside Kit: KitLabel with Ellipsis loses externally set text when a resize arrives before its _Process (fix Refit to take Text as full text); KitButton centres icon only without KeyHint and Kind/KeyHint setters reset padding overrides.
- Leftovers: hover tooltips not captured in screenshots; MarketCartPanel has no Penpot frame (S04 language used).

### WP-6 Economy window [x]
Depends on: WP-4a
Files: `UI/Panels/FinanceWindow.cs`, `StatisticsWindow.cs`, `CityListWindow.cs`, `LineGraph.cs`,
`EconomyHistory.cs`, new `EconomyWindow.cs`
Do: frames E01, E02, E03. Tabs Goods, Population, Finance, Statistics, scope selector, facades for
Hud.Finance / Cities / Statistics.
Result: Old Finance/Cities/Statistics windows deleted (+ .uid). New `UI/Panels/EconomyWindow.cs` (kit WindowFrame centred
1440x800, shrinks to fit, scope Dropdown hidden on Finance per decision 6, Enter = tab primary, `EconomyTabHandle` facades,
`HouseMarkers` map bubbles, Esc layer) + `.Goods.cs` (E01 table, filters, sortable headers, sparkline, detail with chain cards,
cover checklist incl. upstream bottleneck, sellers, primary Go to/Build via BuildTool), `.Population.cs` (E02 cards, needs %,
next unlocks, Show houses missing X), `.Finance.cs` (E03 chart, six lines, construction line, TaxSlider preview, Apply sends
SetTaxRateCommand, Reset; tooltip numbers from balance.json), `.Statistics.cs`, `.Shots.cs` (dev `--economy-shots=<dir>`).
LineGraph restyled (grid, legend, hover). EconomyHistory: ship-cargo imports/exports (decision 4), per-line finance flows.
Hud.cs: Economy + facade properties, IsEconomy mapping (G last tab, C Population, treasury Finance, H04 Goods). Verified: tests
1530 ok, client + Godot headless build ok, smoke PASSED, windowed chains PASSED, shots vs E01..E03 good. Leftover: matrix row.

### WP-7 Fleet, route editor, cargo, trade [x]
Depends on: WP-4a
Files: `UI/Panels/ShipListWindow.cs`, `TradeRouteEditor.cs`, `CargoWindow.cs`, `TraderWindow.cs`,
`ForeignTradeWindow.cs`, `TradeOfferWindow.cs`, `UI/RouteDraft.cs`, new `FleetWindow.cs`
Do: frames F01, F02, F03 and notes. Keep SmokeTest hooks.
Result:
- F01 is a new `FleetWindow` (Ships tab = ShipListWindow.cs as partial, Trade routes tab with a DataTable) that has status pills with reason tooltips, cargo, health, upkeep, goto, rename and "Assign route to X". F02 `TradeRouteEditor` was rebuilt as a left panel: stop cards, goods picker, Load/Unload segments, Keep/limit hints, pirate warnings, ships on the route, a dirty guard modal. New `UI/RouteOverlay.cs` draws dashed legs and numbered markers. While the editor is open, clicking a Trading Post adds a stop (`SelectionTool.StopPicker`, wired in GameRoot).
- F03 shared `TransferView` (CargoWindow.cs) is used by Cargo, Trader and ForeignTrade: click 10 t, Shift all, Ctrl 1 t, drag and drop between the sides, and "Load all" fills free holds with the next stop's goods. TradeOfferWindow was rebuilt (table, editor card, empty state). `ShellWindow` base in FleetWindowParts.cs. Hud: `ShipList` is now a FleetWindow, and Fleet L opens the editor if it is visible.
- The windowed smoke "cargo window closed while docking" was a test bug: 03bd057 had replaced `Hud.Cargo.OpenFor` in step 23 with a Visible check after step 16 closed the window. Fixed in SmokeTest.cs.
- Verified: client build ok, Godot headless build ok, headless smoke PASSED, windowed smoke PASSED, chains scenario test (windowed) PASSED, dotnet test 1530 passed. Screenshots via the dev option `-- --scenario chains --fleet-shots=<dir>` (FleetWindowShots.cs) at 1920, 1280x720 and 2560x1080 match F01/F02/F03.
- Kit notes for WP-10: KitLabel ellipsis race (text set from outside is lost when Refit runs before _Process, workaround `FleetWindow.SetText` re-arms Ellipsis). UiWindow should host WindowFrame natively (or move ShellWindow into the kit). WindowFrame needs a subtitle slot and a title size option. GoodsStock.cs:124 sets a 3-char EllipsisChar (warning spam). Decision 5 "List for sale" belongs to WP-5 and was not touched.

### WP-8 Diplomacy, natives, pirates [x]
Depends on: WP-4a
Files: `UI/Panels/DiplomacyWindow.cs`, `NativeVillageWindow.cs`, `PirateNestWindow.cs`
Do: frame D01 and notes, natives and pirate windows in the same window style.
Result: D01 rebuilt in English: offer banners (expiry, Review dialog Accept/Decline/Later), player cards, factor lines (sim labels translated, base 50 shown, shared enemy named), agreements with End + confirmation, favor Deliver, their trade offers, other parties (natives, pirates) with their own detail. Primary follows the state, Pay tribute has a dialog with presets 250..10000 and a cooldown on the button, Declare war is a danger button with an effects confirmation and hidden in peaceful mode. Native village and pirate nest windows rebuilt the same way: one primary (next barter step / Pay tribute), disabled reasons, mechanic tooltips. Hooks unchanged (OpenFor, Visible, Title, Close).
New: `UI/Panels/WindowChrome.cs` (puts a legacy UiWindow into a WindowFrame without touching UiWindow, window zone placement, Enter = primary, SelectCard, TipRow), `DiplomacyText.cs`, `WindowShots.cs` (dev `--window-shots=<dir> [--window-shots-wait=s]`, started from DiplomacyWindow, no Hud/GameRoot edits).
Verified: client build, Godot headless build, smoke PASSED, pirate scenario test PASSED, dotnet test 1530 green. Windowed shots (chains, pirates, `--camera` + `--map proc_isles_g5_rand_ns_2_5_a_tl` for natives) compared with D01, they match.
Leftovers: sim still emits German texts (EvaluateAiProposal rejection "Diplomatie-Angebot ... abgelehnt", factor and tier labels, now mapped in the client). Better to move those to English ids in the sim. AI accept thresholds are copied in DiplomacyText.AiThresholds. Kit idea: WindowFrame could get a `NoPadding` option and UiWindow could adopt WindowChrome for all windows.

### WP-9 Overlays and system [x]
Depends on: WP-4a
Files: `UI/Panels/EventLogWindow.cs`, `Game/MatchControls.cs`, `Game/ReconnectOverlay.cs`,
`UI/ChatPanel.cs`, victory / game over code
Do: frames O01..O05 and notes.
Result:
- O01 events log (EventLogWindow, HudEvents: unresolved first, priority chips, tabs, show resolved, mute per kind, fix list, primary = fix, live facts, clean texts; route names "A to B"), O02 match menu (MatchControls, SP local pause, MP variants, settings full screen), O03 result with standings, defeat-only screen, O04 reconnect, O05 banner, chat (tabs, channel chip, counter, new-messages button, hides selection panel; player list removed).
- Sim: `ContinueMatchCommand` (host-only meta "Keep playing"), `VictoryState.Continued`, `SimEventType.MatchContinued`. 4 tests in VictoryTests. Protocol 24 -> 25, save format stays 18 (optional field). Multiplayer.md and feature matrix rows updated.
- Also touched: MenuScreen (BreadcrumbOverride), SettingsScreen (OnControls), MainMenu/GameRoot/LaunchOptions (`--overlay-shots=<dir>` dev option, new OverlayShots.cs), MediumAi/ScenarioCatalog (route names), Hud.cs (2 lines).
- Verify: dotnet test 1534/1534, client build 0 errors, Godot headless build ok, smoke test PASSED, network smoke PASSED. Windowed overlay shots O01..O05 match the frames.
- Kit notes for WP-10: `GoodsStock.Cut` sets EllipsisChar "..." which Godot rejects (warning spam, use the default char). KitLabel with ellipsis and initially empty text does not render. KitButton with icon plus key hint left-aligns the label. ModalDialog should auto-focus its primary.
- Leftovers: "Show statistics" opens Hud.Statistics until the WP-6 facade exists. A headless run at 14:08 added default keys to the user's settings.cfg (restored from backup, check AppSettings.Save in smoke/MP paths).

### WP-10 Integration, verification, polish [x]
Depends on: all (WP-0..9 merged into main 2026-12-22, worktrees removed)

#### WP-10a Kit fixes, window consolidation, text sweep [x]
Agent: task-worker (main tree, sequential)
Do:
1. Kit bugs reported by WP-3/5/7/9: `GoodsStock.Cut` (UI/Hud/GoodsStock.cs ~124) and any other place set a
   3-char TextOverrunBehavior ellipsis, Godot warns "Ellipsis must be exactly one character long" on every run.
   Use the kit TextFit "..." path instead. KitLabel with Ellipsis loses text set from outside when a resize
   arrives before _Process (Refit must treat Text as the full text), and an empty start text never renders.
   KitButton: icon + KeyHint left-aligns the label, Kind/KeyHint setters wipe padding overrides.
   ModalDialog: no auto focus ring on open for mouse users, Enter still triggers primary (same rule as menus).
   Remove the per-WP workarounds (FleetWindow.SetText, SelectionPanel helpers) once the kit is fixed.
2. Window helpers: WP-8 UI/Panels/WindowChrome.cs, WP-7 ShellWindow (FleetWindow*), WP-6 EconomyWindow on the
   kit WindowFrame. Consolidate into one way (UiWindow hosts the kit WindowFrame with subtitle slot and title
   size option), all windows use it, same placement rules (README window zone), Enter = primary, Esc stack.
3. Text sweep over every player-visible string in client/scripts and the simulation (event texts, GameText,
   tooltips, content descriptions in Content/Data, AI/diplomacy messages): no em/en dash, middle dot,
   semicolon, ellipsis char, curly quotes, arrows, no " - " separators. German strings emitted by the
   simulation become English at the source (diplomacy rejection "Diplomatie-Angebot ... abgelehnt", opinion
   factor labels, native friendship tier names), then remove the client-side translation in WP-8's
   DiplomacyText.cs where it becomes redundant. Content text changes alter content hashes: update tests.
4. Small deviations found in review: Events log rows miss their jump button on some rows (Go to, Show on map,
   Go to Weaver as in frame O01) and the detail pane misses the secondary "Go to <island> F". Carrier reach area
   in placement should be the dashed outline of H03 (World/CoverageOverlay.cs) instead of the amber fill.
   Goal label in MatchControls (y 50) may overlap the placement mode banner when a victory target exists:
   the goal belongs to the map cluster goal card (H01), remove the old label. Host lobby at 1080p cuts the
   spectators row a little (frame 08 shows it fully).
Check: client build, dotnet test, Godot headless build, smoke, chains scenario, no "Ellipsis must be" warning,
grep for forbidden characters in strings returns nothing.
Result:
- Kit: KitButton `ContentAlignment` (icon + hint centred by default, Left for order lists), re-centres on text change, keeps outside stylebox overrides on Kind/KeyHint; KitLabel/KitButton `FullText` right after outside text; ModalDialog no focus grab; `TextFit.FitLines`; WindowFrame `Subtitle`, `FlushBody`, title style. No TrimEllipsis/EllipsisChar left (GoodsStock.Cut, build card, placement tip). Workarounds removed (FleetWindow/Sel.SetText re-arm, Sel.CenterWithHint, blank " " hint, ActionButton re-centre). InlineName deleted.
- Windows: `UiWindow` now hosts the kit WindowFrame for all 11 windows (Economy converted, ShellWindow and WindowChrome removed, helpers on UiWindow, SelectCard/TipRow in WindowWidgets.cs). One zone rule `UiWindow.Zone`, `DesignSize`/`DesignTop`/`Layout`, Enter via `PrimaryButton`/`EnterButton` (brass only, front window, no text focus, chat closed), Esc via Hud.Escape. Hooks unchanged. Kit README has an "In-game windows" section.
- Text: sim emits English (opinion labels as `DiplomacyRules.OpinionLabels`, AI rejection "X declined your offer of an alliance.", tier names, pirate crew and nest stage names, map names "tiny to large", route stop range, AI log lines); content descriptions without semicolons/arrows/"Kontor"; client GameText survey, MatchLauncher, Steam status, debug panel, perf overlay. DiplomacyText translation tables removed. Tests updated plus a new rejection test.
- Review items: events rows get "Review" for diplomacy news without a place, detail "Go to <island> F" (F = cam_focus), overlay shot uses the map centre so rows show jumps; carrier reach blue dashed (CoverageOverlay); goal label was already gone (WP-9); lobby spectators row fits at 1080.
- Verified: dotnet test 1535/1535, client build 0 errors, Godot headless build ok, headless smoke PASSED, windowed chains PASSED, no "Ellipsis must be" in any log, string scan clean (only test logs, code chars, shader). Window shots economy/fleet/cargo/route editor/diplomacy/events and lobby 08 match their frames (scratchpad wp10a/). settings.cfg backed up and restored around every run (smoke rewrites it with the same content).
- Leftovers: German design docs still name the old German tier/crew names (docs only). Carrier dash not visible in the chains shot (reach covers the view), check in WP-10b.

#### WP-10b Final review, feature matrix, network check [x]
Do: run every dev shot option (`--menu-shots`, `--overlay-shots`, `--window-shots`, `--economy-shots`,
`--fleet-shots`, `--selection-shots`, chains `--screenshot`) at 1920x1080 plus key views at 1280x720 and
2560x1080, compare with the frames, fix remaining deviations. Spectator network smoke (`SPECTATOR=1`) fails
since WP-3: compare with commit 58ee05a (before menu rebuild) and fix if it is a regression. Feature matrix
rows for all rebuilt UI (WP-4..8 rows, Economy, Fleet, build panel, notifications, layers). Handoff done.
Result:
- Spectator smoke was a regression (passed at 58ee05a): `ConnectDialog.EnterMatch` kept the client, ChangeSceneToFile ran MultiplayerScreen.OnClosed synchronously and `Dismiss()` disposed the running match's client. Ownership now moves before StartClient (also fixes Rejoin via the dialog).
- Review fixes: popups close when their anchor leaves or hides (stray colour list across menu screens), host lobby no longer shows a dead "Watch as spectator" on a spectator row, guests get Take on open slots (frame 10), `UiWindow.Zone` keeps 240 px right reserve (1280x720 windows moved left, map cluster visible), notification cards hide while a window overlaps them (were cut), carrier reach dash full colour and 0.26 wide (visible now, checked zoomed out), H03 chains shot zooms out (34). Semicolons fixed in HostSession and SteamLobbyService texts.
- Dev option `--shot-size=WxH` for windowed scenario tests (settings file overrode `--resolution`).
- Shots compared (scratchpad wp10b/cmp): all menu frames, lobby at 1280x720 and 2560x1080, HUD with build panel and placement at 1600, 1280x720, 2560x1080, S01..S04, E01, F01..F03 at 1280/2560, O01..O05, D01. Remaining deviations are data-only (demo maps, no goal card in chains).
- Docs: feature matrix (Stand, overview, §6, §7, §12, §14 rows, 7 new "Neu im Rework" rows: Meldungen nach Priorität, Ereignisliste mit Lösungen, Wirtschaftsfenster, angeheftete Waren, Kartenebenen, Weiterspielen nach dem Sieg, Alles laden), GDD §26.1/26.2/26.3/26.5/26.6/26.7/26.8/26.10 "Umgesetzt" notes, kit README zone note.
- Verified: dotnet test 1535/1535, client build 0 errors, Godot headless build and launch ok, headless smoke PASSED (CheckMiningRig no longer fails), windowed chains PASSED (also at 1280x720 and 2560x1080), network smoke 2 players PASSED, SPECTATOR=1 PASSED, no "Ellipsis must be" warning. settings.cfg restored byte for byte, temp worktree removed.
- Leftovers: selection panels with tabs/holds measure 426 instead of 420 wide (6 px), lobby browser map marks are white instead of player colours, host still cannot seat a spectator (protocol).

## Decisions

- 2026-12-22: Final verify: dotnet test 1535/1535, client + Godot headless build ok, smoke, chains scenario and
  network smoke (2 players + spectator) pass.

- 2026-12-22: DD-087 recorded: the whole Penpot design incl. "New" proposals is binding (user brief).
- 2026-12-22: Penpot exports live in `docs/ui-design/` (JPEG frames 5 MB, spec dumps 1.2 MB) so
  subagents and later sessions can use them without Penpot.

## Open questions

- Host cannot move a spectator into a slot (needs a protocol change), Steam guests see "<host>'s match" as lobby
  title (lobby name not sent to guests). Not in scope, candidates for a follow-up.
- Sell ship stays a market listing (gap decision 5).
