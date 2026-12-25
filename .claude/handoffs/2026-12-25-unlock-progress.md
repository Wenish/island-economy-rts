# Unlock progress in the build menu

Status: done

## Goal

Locked cards of the build menu show how far the player is ("42 / 75" with the tier icon) without hovering. The tooltip
shows the same as a progress bar instead of a sentence. Presentation only (DD-127).

## Acceptance criteria

- Card: tier icon + have / need, lock in the corner of the art tile, no bar on the card. Fits up to 2499 / 2500.
- Tooltip (full and compact): title, have / need, bar, short note. Monument: residents, then minutes.
- Locks without progress (triumphal arch, limit reached) keep their text and sentence.
- An open tooltip follows the card when the numbers change.

## Work packages

- [x] WP-1 Client: `client/scripts/UI/Hud/BuildPanel{Catalog,Card,Tooltip}.cs`, `BuildPanel.cs`, extra shots in
  `Game/ScenarioTest.cs`. Check: client build, smoke test, pictures.
- [x] WP-2 Docs: DD-127, GDD 26.3, feature matrix "Freischaltung", `docs/ui-design/README.md` H02.

## Result

1656 tests, headless smoke test and the windowed chains scenario passed. Pictures checked: full and compact tooltip of the
Cathedral, Monument with its minutes. The scenario test now saves them (`build_locked*`).
