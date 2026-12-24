# UI kit

Code-built widgets for the Penpot design (DD-084 to DD-087, `docs/ui-design/`). Build every view from these
pieces so menu, lobby and match read as one product. Run `-- --ui-gallery` to see each component and state,
add `--screenshot=<png>` for one PNG per page.

## Basics

- Root node of a view: `Theme = UiTheme.Get();`. Overlays on their own CanvasLayer set it too
  (ModalDialog, PopupLayer and WindowFrame do it themselves).
- Sizes are UI px at 1920 x 1080 and 100 %. The canvas stretch (base 1920 x 1080, `AppSettings.ApplyUiScale`)
  scales everything: auto = window height / 1080, never below 80 %, manual 80 to 150 %. 1280 x 720 runs at 80 %,
  which is a 1600 x 900 canvas. Never scale controls by hand.
- Colours, spacing, radius, sizes: `UiTokens`. Do not write hex values in views.
- Fonts and the type scale: `UiFonts`, `TextStyle`. Numbers that change use the tabular styles
  (`Number`, `NumberLarge`, `NumberSmall`) so digits do not jump.
- Texts follow README rule 4: no em or en dash, no middle dot, no semicolon, no ellipsis character, no curly
  quotes, no arrows. Cut text uses three dots (`TextFit`, `KitLabel.Ellipsis`, `KitButton.Ellipsis`). Never use
  Godot's `TextOverrunBehavior` trim with ellipsis: its default glyph is the ellipsis character and `EllipsisChar`
  only takes one character. Wrapped text with a line limit: `TextFit.FitLines(text, font, size, width, lines)`.

## Which token for what

| Need | Token |
|---|---|
| Screen background, input wells, keycaps, bar tracks | `Bg` |
| Windows, panels, top bar, dock | `Surface` |
| Rows, cards, cells | `Surface2` |
| Hover, selected row, secondary button | `Raised` (hover of secondary: `RaisedHover`) |
| Dividers, quiet borders | `Line` |
| Input and secondary outlines, scrollbar thumb | `LineStrong` |
| Main text / secondary / hints and overlines | `Text` / `Text2` / `Text3` |
| The one primary action | `Brass`, hover `BrassHover`, label `OnBrass`, key hint `OnBrassHint` |
| Focus ring, info, full storage, notification links | `Focus` |
| Positive, met, ready | `Success` |
| Risk, running low | `Warning` |
| Destructive fill or outline / danger as text / danger button label | `Danger` / `DangerText` / `DangerLabel` |
| Modal backdrop | `Scrim` at `ScrimAlpha` (`Ui.Scrim()`) |
| Pill and status colours | `ToneFill(tone)`, `ToneText(tone)` |
| Player colour of slot n (1 based), name | `PlayerColor(n)`, `PlayerColorNames` |
| Ping colour | `Ping(ms)` |
| Spacing | `S4` to `S32`, `WindowPadding` 28, `DialogPadding` 32, `PanelPadding` 16 |
| Radius | `RadiusInput` 4, `RadiusCard` 6, `RadiusPanel` 8, `RadiusWindow` 10, `RadiusPill` 11 |
| Heights | `ButtonHeight` 44, `ButtonHeightDialog` 48, `ButtonHeightMenu` 52, `ButtonHeightCompact` 36, `InputHeight` 40, `RowHeight` 60, `RowHeightCompact` 48, `TopBarHeight` 48 |

## Factories (`Ui`)

| Call | Result |
|---|---|
| `Ui.Text(text, TextStyle.Body, color, ellipsis)` | `KitLabel` in a type style |
| `Ui.Paragraph(text)` | wrapping text, never cut |
| `Ui.Overline("Host address", small)` | uppercase 12 / 11 px label, tracking 1.2 |
| `Ui.Primary("Start match", onPressed)` | brass button with `Enter` hint. One per view |
| `Ui.Secondary`, `Ui.Ghost`, `Ui.Danger` | other kinds. Danger always opens a confirmation |
| `Ui.Btn(text, kind, onPressed, key, icon, tip, disabledReason, size)` | full control |
| `Ui.IconBtn("economy", "Economy", onPressed, "G", bare)` | 40 x 36 icon button with label tooltip |
| `Ui.Chip("Deficit", pressed, group)` | filter chip |
| `Ui.Row(text, height)` | transparent list row button (toggle = selected) |
| `Ui.Icon("close", 20, tint)` / `Ui.Goods("wood", 32)` | UI icon (tinted) / goods icon (full colour) |
| `Ui.Key("Esc")`, `Ui.Status("Ready", Tone.Success)`, `Ui.Info(title, body, footer)` | keycap, pill, "i" trigger |
| `Ui.Toggle(label, on, onToggled)`, `Ui.ToggleRow(label, on, cb, info)` | switch with label on the right |
| `Ui.Input(text, placeholder)`, `Ui.SetError(input, true)` | text field, error outline |
| `Ui.Slider(min, max, value, step)` | brass slider |
| `Ui.HBox(gap, ...)`, `Ui.VBox(gap, ...)`, `Ui.Pad(child, l, t, r, b)`, `Ui.Spacer()`, `Ui.Gap(w, h)` | layout |
| `Ui.Panel(UiTheme.SurfacePanel)`, `Ui.TitledPanel("Chat", out content)` | panels |
| `Ui.Divider()`, `Ui.VDivider(24)`, `Ui.Scrim()` | lines and backdrop |
| `Ui.Reason("Two players must be ready.")` | the line next to a disabled primary |

Panel kinds (`ThemeTypeVariation` on a PanelContainer): `SurfacePanel` (menus, details, chat), `CardPanel`,
`WindowPanel`, `DialogPanel`, `InsetPanel`, `ClearPanel`, `PopupSurface`, `TopBarPanel`. Button kinds:
`PrimaryButton`, `SecondaryButton` (= plain Button), `GhostButton`, `DangerButton`, `IconButton`,
`BareIconButton`, `RowButton`, `ChipButton`, `SegmentButton`, `SelectButton`.

## Widgets

- `KitButton`: `Kind`, `SizeClass`, `KeyHint`, `ContentAlignment`, `Tip`, `DisabledReason` (disables and explains in
  the tooltip), `SetUiIcon(name)`, `Ellipsis`, `FullText`. Icon and label stay centred together and re-centre when the
  text changes. With a key hint and no icon the label starts left (menu entries, footer primaries). Set
  `ContentAlignment = Center` for a centred label next to the hint (O02 Resume, S05 Attack move) or `Left` for order
  lists. Kind and KeyHint keep stylebox overrides set from outside, the kit only changes their padding.
- `KitLabel`: `Ellipsis` (three dots, full text on hover), `Tip`, `FullText`. Set `Text` from outside at any time, also
  when the label starts empty: the cut takes it as the new full text, even if a resize comes first.
- `RichTooltip` + `TooltipSpec(title, body, footer, hotkey, kind)`: label, mechanic and building tooltips, max
  380 px, opens after 400 ms. Kit controls expose `Tip`. Plain Godot controls keep `TooltipText` (themed label).
  To give your own control a rich tooltip, override `_MakeCustomTooltip` and return `RichTooltip.Build(spec)`.
- `Keycap`, `Pill`, `InfoDot`, `StepIndicator` (pending, active spinner, done, failed), `ThinBar`.
- `ResourceChip` (top bar, `Set(amount, GoodsState)`, `framed` for the card look), `GoodsCell`
  (`Set(amount, capacity, state)`, null id = empty hold), `GoodsState` + `GoodsStates` (colour, icon, word).
- `ConditionRow(text, value, ConditionState.Met | Missing | Locked)`.
- `BuildCard(name, iconId, coins)`: `State` (Default, Placing, Locked), `SetCost(coins, missingGood, amount)`,
  `SetLocked("120 Settlers")`, `Tip`. Hover style comes with it.
- `ScrollRegion`: the only thing that scrolls. `Content`, `IsAtBottom`, `ScrollToBottom()`, `Clear()`.
  Chat: only call `ScrollToBottom` when `IsAtBottom` was true before adding the line, otherwise show a
  "3 new messages" button.
- `DataTable(columns, rowHeight)`: sticky header, `DataColumn(header, width 0 = flexible, align, sortable)`,
  `SetRows(DataRow(key, cells, sortKeys))` keeps selection and sort, events `RowSelected`, `RowActivated`
  (double click or Enter), `SortChanged`. Cells are strings (cut with dots) or controls.
- `SegmentedControl(labels, selected, segmentWidth)`: `AddSegment(label, icon, width, tip)`, `SelectionChanged`.
- `NumberEdit(min, max, value, step)`: every whole number the player sets (DD-113). `Value` (raises no event),
  `ValueChanged`, `Format`, `Tip`, `Enabled`. Typing counts on Enter, focus lost or a click elsewhere and is clamped,
  Esc discards it. Mouse wheel and up / down step only while focused, otherwise the list scrolls. Never use a plain `Ui.Input` for amounts,
  only for identifiers like the port.
- `Stepper(min, max, value, step)`: `NumberEdit` between a minus and a plus button. `ValueChanged`, `Format`, `Editable`.
- `TabStrip(tabs, selected, windowStyle)`: brass active line, `TabChanged`, `AddTab` returns the button (use
  `DisabledReason` for locked tabs).
- `RadioCard(title, description, group, selected)`: selectable option card.
- `ToggleSwitch`: what `Ui.Toggle` returns.
- `Dropdown(items, selected)`: `DropdownItem(text, note, disabled, swatch)`, `ItemSelected`, `SetItems`. Max 8
  visible items, flips above, 16 px from edges, arrow keys, Enter, Esc. Use it instead of OptionButton.
- `PopupLayer.Open(anchor, content)`: any custom popup (row menu, stock dropdown). Click outside or Esc closes, the mouse wheel never does.
  `PopupLayer.Place` gives the flip and edge logic for your own positioning.
- `ModalDialog(title, width, dividers)`: `Body`, `SetPrimary(text, action, disabledReason)`,
  `SetCancel(text, action)`, `AddSecondary`, `Open()`, `Close()`, `Closed`. Max height screen minus 128, body
  scrolls, Enter = primary, Esc = cancel. It does not grab focus on open (no focus ring for mouse players), Tab
  starts keyboard focus.
- `WindowFrame(title, hotkey, titleStyle)`: `Title`, `Subtitle` (quiet line next to the title, empty hides it),
  `FlushBody` (no 28 px body padding for split views), `AddTabs(...)`, `Tabs.TabChanged`, `HeaderExtras` (scope
  selector), `SetContent(control)`, `AddFooterLeft`, `AddFooterRight` (primary last), `CloseRequested`.

## In-game windows

Every in-game window derives from `UI/Panels/UiWindow`, which hosts a `WindowFrame` and does the rest the same way for
all of them:

- Override `Build()` (content into `Frame`) and `Refresh()` (called 4 times a second while visible). Optional:
  `WindowTitle` (default: the title given by the HUD), `Hotkey` (keycap next to the close X), `TitleStyle`.
- Placement: `DesignSize` (default 1440 x 800) and `DesignTop` (default 140) at 1920 x 1080 go through
  `UiWindow.Zone`, which shrinks and lifts the window on smaller canvases so the top bar (64) and the build dock (96)
  stay free with 64 px side margins. The right edge keeps `RightReserve` (240) to the screen edge as in the frames, so
  on narrow canvases the window moves left and narrows instead of covering the map cluster. While an open window
  overlaps the notification stack, the HUD hides the cards. Docked editors override `Layout(canvas)` (trade route editor: left 600).
- Dragging (DD-102): the player moves every window by its header (`WindowFrame.HeaderDragged`), nothing to do per window.
  Buttons, tabs and dropdowns in the header keep their clicks. The header always stays reachable, the place is kept
  until the match ends, a double click on the header resets it. A click on a window brings it to the front, Esc closes the front one.
  Selection panels, build dock, map cluster and modal dialogs stay docked.
- Enter: set `PrimaryButton` (or override `EnterButton` when the primary changes per view or tab). Enter presses it
  while it is the enabled brass primary, the window is in front, no text field has focus and the chat is closed.
- Esc: the HUD registers every window in its Esc stack (`Hud.Escape`), the close X calls `Close()`.
- Helpers for window content: `UiWindow.NoFocus`, `Clear`, `Cell` (fixed width column label), `IgnoreMouse`, `Field`
  (text field with rich tooltip). `SelectCard` and `TipRow` live in `WindowWidgets.cs`.
- `NotificationCard(priority, title, body, time, link)`: `Activated` (click jumps), `Dismissed`.

## Icons

`UiIcons.Goods(id, size)` and `UiIcons.Icon(name, size, tint)` rasterise the SVGs in `client/assets/icons/` at the
exact pixel size (crisp at every UI scale) and cache them. The SVGs are exported as is (importer "keep").
After a new Penpot export run `python tools/ui/clean_svg.py`: it removes the black frame background, hidden
groups and CSS styles, makes UI strokes white for tinting and writes the `.import` files. Extra glyphs not in
the Penpot set: `more`, `check`, `chevronUp`, `chevronLeft`.

## Legacy

`UiTheme.Label(text, size, color)` and `Palette.Ui*` still work and map to the tokens. Replace them with
`Ui.Text` and `UiTokens` when you rebuild a view.
