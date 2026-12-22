# Menu flow mockup in Penpot

Status: done

### WP-3 Follow-up 2026-12-22 [x]
User asks: no "·", "—", curly quotes or other AI tells in texts; the 5 new features are decided
(DD-085, recorded + pushed) and shown in design; define how dynamic UI parts behave (scroll, overflow).
Done: text mapping applied to all text `characters`; DD-085; board "Dynamic content and overflow" on
page 00; "1280 x 720" lobby on page 02 (renamed "02 Other resolutions"); "08b Lobby, scroll regions"
on page 01; scrollbars in MP browser + lobby chats; guest colour dropdown (open).
Penpot gotcha: changing `characters` of an existing text does NOT update its rendered layout
(export still shows old text). Fix = recreate the text shape (helper recreate: new text, copy font
props/fills/size/pos, insert at same index, remove old). Guest frame (10) is recreated; the rest of
page 01 (~900 texts), page 00 and page 02 still need it, in batches of <= 30 per call (60 timed out).
Notes boards + page titles on page 01 were deleted; rewrite them (no "·", "—", curly quotes, arrows;
"New (DD-085)" instead of "Proposal"; add a "Scroll:" line per screen).
Finished after reconnect: all old texts recreated on pages 00/01/02 (z-order fixed for screen-level
texts), notes rewritten with a Scroll line per screen, catalog moved to x 14140, colour dropdown moved
to screen level, layer names cleaned, notation-style texts (=, +) rewritten. Audit: no "·", "—", "–",
"…", curly quotes or arrows in any text or layer name.
Was todo: move "Tooltip catalog" (page 01, x 4040 overlaps frame 03) to x 12120 y 0; guest colour
dropdown is clipped by the Players panel, move it to the screen board; frame names contain "—"/"·";
remove "verify" mentions (open question list below instead).
Created: 2026-12-22 · Updated: 2026-12-22
Next step: User review of the Penpot mockup. Implementation would be a new handoff (client theme +
menu rebuild); proposals marked in the frame notes (ready state, guest colour pick, Natives control,
lobby browser details, Display settings) need user confirmation first.

WP-1 [x] Design system, layout rules, tooltip catalog on page "00 Design System".
WP-2 [x] 12 frames on "01 Menu Flow 16:9" (with notes), 2 frames on "02 Widescreen 21:9". DD-084 recorded.

## Goal

Analyse every GUI element used from game start through the main menu up to a lobby where the host
presses "Start match", and design a professional, desktop-grade mockup of that whole flow in Penpot
(file "Island Economy Rts"). Mockup only: no client code changes in this handoff.

## Acceptance criteria

- [ ] Inventory of all menu screens, their elements, options and states (WP-0 result below)
- [ ] Penpot page "Design System": font, type scale, colors, spacing, buttons, inputs, tooltip, slot row
- [ ] Penpot frames (1920x1080) for every screen of the flow, each with exactly one clear primary action
- [ ] Tooltips planned for game-mechanic options instead of inline explanations
- [ ] No "AI look": no colored left borders on cards, no gradient blobs, no emoji icons, no glassmorphism,
      no decorative elements without a purpose for the player

## Constraints

- User brief (2026-12-22): professional, serious desktop game, UI/UX principles, every element has a use,
  readable but fitting font, tooltips for game mechanics, clear primary action per view.
- Mockup only. Feature set must match what the client actually offers (WP-0), plus obvious UX
  necessities (e.g. back navigation, validation states). New features are marked as proposals.

## Context pointers

- `client/scripts/Menu/*.cs` – all menu screens (MainScreen, MultiplayerScreen, ConnectScreen,
  DirectConnect, LoadGameScreen, MatchSetupScreen(+.Lobby), SettingsScreen, ScenariosScreen,
  SteamBrowserScreen, SteamLobbyScreen, LeaderboardScreen, MenuScreen base, MainMenu host)
- `client/scripts/UI/UiTheme.cs` – current theme values

## Work packages

### WP-0 Explore menu flow [ ]
Agent: Explore
Do: Inventory of every screen, element, option, value range, state and navigation edge.
Result: done. Screens: Main, Multiplayer hub, Connect, SteamBrowser, SteamLobby, LoadGame, SavedMatch,
Leaderboard, Scenarios (dev), Settings, MatchSetup (SP / host / guest). Key UX problems: no primary
hierarchy, dev entries in player menu, 3-click host start with status-line confirm, no ready state,
guests can't pick own colour, duplicate member list vs slot table, Steam browser shows only name+count,
"Join Saved Match" actually hosts, Natives has no control, errors far from fields, no delete confirms,
Settings Back silently discards. Theme: Godot default font, all buttons same style.

### WP-1 Design system in Penpot [ ]
Agent: inline (needs Penpot MCP)

### WP-2 Screens in Penpot [ ]
Agent: inline
Depends on: WP-0, WP-1

## Decisions

- 2026-12-22: Must work on normal 16:9 (1920x1080, min 1280x720) and widescreen 21:9 (2560x1080, 3440x1440)
  — user requirement. Rule: content column max 1600 px centered, backdrop fills full width; key screens
  get an explicit 21:9 frame.
- 2026-12-22: Fonts Spectral (headings) + Source Sans 3 (UI, tabular numbers) — readable at small sizes,
  historic-maritime tone without fantasy clichés.
- 2026-12-22: Palette: dark ink-teal surfaces, parchment text, brass as the single primary-action color.

## Open questions

- Tooltip texts for Climate and Disasters (plague) are best guesses; check against climate/plague rules
  before shipping.
