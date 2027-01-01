# Water mill: water at the turning wheel

Status: done
Goal (user, 2027-01-01): the water mill gets a beautiful effect with the water when its wheel turns.
Decided by the user: the wheel turns only while the mill grinds (soft start and stop, no water effect at rest). Strength "lively": lifted water,
drops and threads, splashes, foam behind the wheel, a touch of mist, visible from normal height.

## Plan
1. Wheel with its own angle: `painted_mill.gdshader` (`WATER_WHEEL`, instance uniform `wheel`), `Materials.Mill`, wheels stand still under construction.
2. `MillWheel`: run 0..1 from `ProductionStatus.Producing`, angle, uniforms; owned by `BuildingRenderer.Entry`.
3. `mill_spray.gdshader` (air) and `mill_wake.gdshader` (on the river), one static mesh per direction.
4. Art lab `rivers`: one of the three mills stands still. Smoke test checks start and stop.
5. Pictures, build, tests, smoke test, DD-175, GDD §25.4, feature matrix, technical art guide.

Presentation only: no rules, content, saves or protocol.

## Result
- All five steps done, recorded as DD-175. Before and after: `docs/art-direction/references/43-water-mill-wheel.jpg`.
- The old wheel hung about 0.38 above the river. It is now larger (radius 0.70) and lower (hub -0.04) and dips 0.12. Jetty, posts and river wall moved with it.
- Checked in pictures: all mills of `--art-lab=rivers` (both directions, one at rest), three more sides, golden hour, night, storm, zoom 5 to 70.
- 1997 tests, client build and smoke test (new `CheckMillWheel`) passed on Windows.
- Done in the worktree `.claude/worktrees/water-mill` because other sessions were changing the main checkout.
- `lategame` benchmark (High) old against new: no regression. The town GPU time varied more between two runs of the same build than between old and new.
- Not run: chains scenario test, macOS and Linux.
