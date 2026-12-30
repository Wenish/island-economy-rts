# AI difficulties and attacks, victory conditions, audio

Status: done
Created: 2026-12-30 · Updated: 2026-12-30
Next step: none

## Goal

Implement the plan the user approved: real AI difficulty levels with offensive AI (DD-133), more victory conditions (DD-134) and a full audio system (DD-135). The game stays Anno 1602 at heart.

## Acceptance criteria

- [x] Easy, Medium, Hard and Unbeatable are selectable and behave differently; Medium economy is unchanged.
- [x] AI at war attacks and can conquer a Trading Post over land and by sea.
- [x] Population, Aristocrats, Wealth, Score and Military victories work in simulation, lobby, HUD and result screen.
- [x] Music, ambience, world effects and volume settings work in the client.
- [x] `dotnet test IslandEconomyRTS.slnx` green, client builds, Godot smoke test passes.

## Constraints

- Simulation stays pure C#, deterministic, stable iteration. AI only uses commands.
- Append new `SimEventType` values at the end. Optional state fields use `[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]`.
- Packages run strictly one after another (user request).
- The user asked to commit and push everything at the end. Workers never commit.
- Do not touch the pre-existing change in `client/icon.svg.import`.
- Windows, PowerShell. Godot: `tools/godot/Godot_v4.8-stable_mono_win64/Godot_v4.8-stable_mono_win64_console.exe`.
- The full test suite is slow. Workers run the relevant filtered tests; the orchestrator runs the full suite at milestones.
- Workers may touch additional files when a compile error or a failing test requires it; list them in the Result.

## Context pointers

- `src/IslandEconomyRTS.Simulation/Ai/AiSystem.cs` – schedules `MediumAi`.
- `src/IslandEconomyRTS.Simulation/Ai/MediumAi.cs` – `Decide` ~111, `MainShip` ~203, `OwnShipCount` ~216, `Develop` ~407, `ManageShipyard` ~2134, route ship assignment ~2191 and ~2219.
- `src/IslandEconomyRTS.Simulation/Ai/MediumAi.Citizens.cs` – `MaxPlannedTierOrder`, `PlanCap`, `GateUpgrades`, `ProductionNeedsExpansion`.
- `src/IslandEconomyRTS.Simulation/Ai/MediumAi.City.cs` – `CityDue`.
- `src/IslandEconomyRTS.Simulation/Ai/MediumAi.Military.cs`, `MediumAi.Diplomacy.cs`.
- `src/IslandEconomyRTS.Simulation/Content/Definitions.cs:497` – `AiDifficultyDefinition`, `:521` `VictoryType`.
- `src/IslandEconomyRTS.Simulation/Content/Data/ai_difficulties.json`, `victory_conditions.json`.
- `src/IslandEconomyRTS.Simulation/MatchFactory.cs` – `Validate`, `EffectiveAiDifficulty`.
- `src/IslandEconomyRTS.Simulation/Commands/TransportCommands.cs`, `UnitCommands.cs`, `ShipCommands.cs`, `MilitaryCommands.cs`, `DiplomacyCommands.cs`.
- `src/IslandEconomyRTS.Simulation/Systems/Land/ConquestSystem.cs` – capture and `DefeatRules`.
- `src/IslandEconomyRTS.Simulation/Systems/VictorySystem.cs`, `State/WorldStates.cs:84` `VictoryState`.
- `src/IslandEconomyRTS.Networking/Protocol/Messages.cs` – `ProtocolVersion` (38).
- `client/scripts/Menu/MatchSetupScreen.Settings.cs`, `.Players.cs`, `.Lobby.cs`, `MenuWidgets.cs:570`.
- `client/scripts/UI/Hud/MapCluster.cs:151`, `HudEvents.cs`, `client/scripts/Game/MatchControls.cs:373`, `client/scripts/Core/Leaderboard.cs`.
- `client/scripts/Core/SoundFx.cs`, `AppServices.cs`, `AppSettings.cs`, `client/scripts/Menu/SettingsScreen.cs`, `client/scripts/Game/GameRoot.cs`.
- `docs/GameDesignDocument.md` §20.2, §20.7, §20.8, §21, §27.

## Work packages

### WP-1 Design decisions [x]
Agent: inline
Files: docs/DesignDecisions.md, docs/GameDesignDocument.md
Do: Record DD-133, DD-134, DD-135 and update the GDD sections.
Check: docs consistent
Result: DD-133..135 recorded, DD-075 superseded, GDD 0.86.

### WP-2 AI difficulty data and economy [x]
Agent: task-worker
Files: ai_difficulties.json, Definitions.cs, ContentValidator.cs, AiSystem.cs, MatchFactory.cs, MediumAi*.cs, ContentTests.cs, MatchFactoryTests.cs, AiTests.cs, new tests/IslandEconomyRTS.Tests/Ai/AiDifficultyTests.cs, client/scripts/Menu/MatchSetupScreen.Players.cs
Do:
- Add fields to `AiDifficultyDefinition` with defaults equal to today's Medium: `maxTierOrder` (4), `maxProductionIslands` (0 = unlimited), `buildsSecondCity` (true), `extraTradeShips` (0), `ultimatumOpinion` (25; 0 = never), `declaresWarForLand` (false), `standingArmy` (false), `garrisonScale` (1.0), `attackDelaySeconds` (300), `attackForceSize` (6; 0 = no offense), `attackCooldownSeconds` (600), `warships` (0), `adaptiveUnitMix` (false), `adaptiveTaxes` (false), `description` (string).
- Easy: interval 20, 1 parallel, tax 90, reserve 1500, second settlement 200, reaction 20, maxTierOrder 2 (citizens; check tier Order values), maxProductionIslands 2, no second city, ultimatumOpinion 0, attackForceSize 0, garrisonScale 0.75.
- Medium: unchanged economy values, attackDelay 300, force 6, cooldown 600.
- Hard: interval 6, 3 parallel, tax 110, reserve 500, second settlement 80, reaction 4, extraTradeShips 1, ultimatumOpinion 35, declaresWarForLand, standingArmy, garrisonScale 1.25, attackDelay 180, force 9, cooldown 480, warships 1, adaptiveTaxes.
- Unbeatable: interval 4, 4 parallel, tax 120, reserve 300, second settlement 60, reaction 1, extraTradeShips 1, ultimatumOpinion 40, declaresWarForLand, standingArmy, garrisonScale 1.5, attackDelay 120, force 12, cooldown 360, warships 2, adaptiveUnitMix, adaptiveTaxes.
- All four `implemented: true`, clean names, a short English description each. Validate ranges in ContentValidator.
- `AiSystem` uses `DifficultyId` first so old saves get the chosen level.
- Economy: `PlanCap` and `GateUpgrades` respect `maxTierOrder`; when capped, lock building material with the existing building-material-lock command once houses could rise above the cap (and unlock when needed). `ProductionNeedsExpansion` respects `maxProductionIslands`. `CityDue` respects `buildsSecondCity`. `ManageShipyard` adds `extraTradeShips`. `adaptiveTaxes`: per tier lower tax below 70 happiness and raise above 85 up to the target rate.
- Add `IsTradeShip(ShipState)` (no unit capacity) and use it in `MainShip`, `OwnShipCount` and both route-ship assignments.
- Lobby: all four selectable, description as tooltip.
- Update `AiDifficulties_OnlyMediumImplemented`, `Ai_difficulty_choices_mark_unimplemented_ones`, `Not_implemented_difficulty_plays_as_medium_and_says_so`.
- Tests: content values, Easy stays at citizens and at most 2 production islands, Medium unchanged, a bounded comparison that Easy develops slower than Medium (keep runtime reasonable).
Check: filtered AiDifficultyTests, ContentTests, MatchFactoryTests, AiTests; client builds.
Result:
- All four difficulties in content with the new fields and validation; AiSystem prefers DifficultyId; lobby shows descriptions.
- Economy honours maxTierOrder (via `TierLimit`, the one place WP-6 needs to lift), maxProductionIslands (colonies after home), buildsSecondCity, extraTradeShips (after the first colony), adaptiveTaxes. IsTradeShip filters the trade fleet.
- Easy: home residence cap grows to fit secondSettlementMinResidents (200 > 30×6 settlers), otherwise it never expanded. Material lock is released while lower houses wait to upgrade.
- Adaptive taxes: a strict cap at the target starved Hard (Medium taxes up to 150 % when short of coins), so the ceiling is the target plus the existing shortage boost, measured against at least Medium's reserve.
- Probe on seed 3 at 70 min: Easy 116 citizens, Hard 135, Unbeatable 246 (Medium 135).
- Extra file: client/scripts/Menu/MatchSetupScreen.Settings.cs (removed the stale AiTip).
- Verified: 83 filtered tests passed, client builds. Lobby layout not checked visually.

### WP-3 AI offense [x]
Depends on: WP-2
Agent: task-worker
Files: new src/IslandEconomyRTS.Simulation/Ai/MediumAi.Offense.cs, MediumAi.Military.cs, MediumAi.cs, SimEvent.cs, new tests/IslandEconomyRTS.Tests/Ai/AiOffenseTests.cs, client/scripts/UI/Hud/HudEvents.cs, Notifications.cs
Do:
- Called from `ManageMilitary`. State in `AiState.Memory`: `offStage`, `offTarget`, `offShip`, `offSince`, `offCooldown`, `offStart`, `offUnit:<id>`.
- Stages: Idle, Gather, Embark, Land, Siege, Return.
- Only at war with a player, never in peaceful mode, only if `attackForceSize > 0`, after `attackDelaySeconds` of war.
- Target: enemy Trading Post scored by distance, defenders on the island and blocking towers/castles. Medium prefers unprotected secondary islands; enemy home islands only from Hard (e.g. when standingArmy).
- Gather: train `attackForceSize` extra units on top of the home garrison; `SwordsToBuy` covers the extra need. `adaptiveUnitMix`: cavalry against cannoneers, musketeers against cavalry, cannoneers against towers.
- Same island: march directly. Otherwise build a `troop_transport` (`BuildShipCommand`) and `EmbarkUnitsCommand`.
- Land with `DisembarkUnitsCommand` on free land near the Trading Post, outside tower range if possible.
- Siege: `AttackBuildingUnitsCommand` on blocking towers/castles, then `AttackMoveUnitsCommand` to the Trading Post until conquest.
- Return below 40 % of the starting force, after 6 min of siege, on peace or after conquest. Bring units home, then cooldown. Abort if the transport sinks or a phase hangs over 3 min.
- `Defend` and `ReturnToCastle` skip offense units. Wounded units on foreign islands are not sent to heal.
- `standingArmy` keeps castle and garrison without alert; `garrisonScale` scales `GarrisonTarget`. `reactionDelaySeconds` delays the reaction to a threat (keep Medium behaviour as close as possible; if this breaks Medium tests, apply the delay only to the offense start for Medium or leave Medium immediate).
- Warships: build up to `warships` `small_warship` when cannons are available, dock to arm, escort the transport with `MoveShipCommand`, `AttackShipCommand` on nearby enemy ships, otherwise `PatrolShipCommand` near home.
- After war, `DismissUnitsCommand` surplus units when the balance is negative.
- New `SimEventType.AiInvasionLaunched` for the attacked player when the force sets off; urgent notice in HudEvents with jump to the threatened Trading Post.
- Tests: land attack, sea attack, conquest of an undefended Trading Post, retreat on losses, no attack in peaceful mode or on Easy, save/load during transport.
Check: AiOffenseTests, AiMilitaryTests; client builds.
Result:
- Offense state machine in new MediumAi.Offense.cs (OffenseStage, off* keys in AiState.Memory, cleaned up on end). `OffenseRunning()` and `OffenseRunning(AiState)` for WP-4.
- Enemy home = its AI home or oldest settlement; only standingArmy levels target it. Reaction delay is added to the attack delay; defense stays immediate on the default level (Medium).
- Gather keeps going while training, ship building or a sword trip runs; travel phases get 3 min plus travel time. Trader trips also fetch transport materials and counter weapons; warship levels buy cannons on existing trips.
- AiInvasionLaunched (EntityId = Trading Post building, Value = attacker) shows as an urgent HUD notice with a jump to the Trading Post.
- Verified: 35 tests (AiOffenseTests, AiMilitaryTests, AiDifficultyTests) passed, client builds. HUD notice not checked visually.

### WP-4 AI diplomacy [x]
Depends on: WP-3
Agent: task-worker
Files: MediumAi.Diplomacy.cs, Messages.cs, tests/IslandEconomyRTS.Tests/Ai/*
Do:
- Ultimatum threshold from `ultimatumOpinion` (0 = never). Trade-agreement ultimatum scales with it (Medium stays 30).
- AI-internal strength that includes land units. Leave `DiplomacyRules.ComputeStrength` unchanged. Keep Medium's existing peace logic stable.
- War for land (`declaresWarForLand`): after 60 game minutes, home island full, no free suitable island in reach, own strength >= 1.3x. Humans get an ultimatum first, other AIs `DeclareWarCommand`. At most one self-started war at a time.
- No reparations peace while an attack is running.
- Bump `ProtocolVersion` to 39 (update tests that pin it).
- Tests for the above.
Check: diplomacy and AI tests.
Result:
- Ultimatums use ultimatumOpinion; trade-agreement threshold is 1.2x (Medium 30, Hard 42, Unbeatable 48); 0 disables both.
- `MediumAi.AiStrength` adds land units (2 per upkeep coin, scaled by health). Used for war for land and for peace decisions on standingArmy/declaresWarForLand levels; Medium and Easy keep ComputeStrength.
- War for land: full home (CityDue's land test), no free settleable island within ColonyReachTiles, castle and units present, 1.3x over the nearest reachable opponent plus its allies. Humans get an ultimatum (a trade agreement is cancelled first), AIs DeclareWarCommand. `landWar`/`landWarNext` in AiState.Memory; 10 min cooldown afterwards.
- No reparations peace while OffenseRunning(). ProtocolVersion 39 (no test pinned it).
- Files: MediumAi.Diplomacy.cs, Messages.cs, new AiDiplomacyTests.cs. Verified: 176 AI, diplomacy and codec tests passed.
- Leftover: a human who refuses the land ultimatum can still be offered reparations peace before the attack delay ends.

### WP-5 Victory simulation [x]
Depends on: WP-4
Agent: task-worker
Files: victory_conditions.json, Definitions.cs, ContentValidator.cs, MatchFactory.cs, VictorySystem.cs, WorldStates.cs, PlayerState.cs, ConquestSystem.cs, VictoryTests.cs, MatchFactoryTests.cs, Messages.cs
Do:
- Keep `continuous` and `economic_skirmish`.
- Add `population` (2000, 100–20000), `aristocrats` (settlerResidents, tier aristocrats, 500, 40–5000), `wealth` (100000, 20000–1000000), `score` (20000, 1000–200000), `military` (no target).
- `VictoryType` += Population, Wealth, Score, Military. Definition += MinTarget, MaxTarget, TargetStep, Unit, HasTarget.
- Validator: target only when HasTarget, default inside range.
- MatchFactory.Validate rejects: target outside range (only if a range is set; existing tests use tiny skirmish targets, so keep economic_skirmish permissive or adapt carefully), wealth target not above starting treasury, military in peaceful mode, military with fewer than two sides.
- Progress per type; population in one pass; score once per check via `ScoreRules.ComputeAll`; clamp to int. Continuous keeps the settler progress. Reason text per type.
- Military: a player who once owned a settlement and owns none is defeated. `PlayerState.HadSettlement` is set by the check. Remove remaining ships and units of such a defeated player cleanly. Other modes keep `DefeatRules`. Progress = `ConqueredSettlements`.
- Team victory: the winner's lobby team (Team != 0) wins too. `VictoryState.WinnerTeam`. `End` only defeats players outside that team. `LastStanding` ends when one side remains. Targets stay per player.
- Bump `ProtocolVersion` to 40.
- Tests: each condition, ties, military defeat, no military defeat before first founding, team victory, save/load, keep playing, rejections.
Check: VictoryTests, MatchFactoryTests, ContentTests.
Result:
- Five new conditions; HasTarget and HasTargetRange are derived properties. economic_skirmish has no range (step 10, unit "Settlers"), so tiny test targets still work.
- VictorySystem computes progress per type (residents in one pass, ScoreRules.ComputeAll once, clamped to int) with a reason per type.
- DefeatRules.Check(sim, military) sets HadSettlement and removes ships and units via DestroyShip/KillUnit, clearing route and target references. SettlementTransfer also marks the loser in military mode. After Keep playing normal defeat rules apply.
- Team victory: WinnerTeam and VictoryState.IsWinner(PlayerState). LastStanding needs two original sides and names the survivor with the most progress.
- ProtocolVersion 40. Files: the listed ones.
- Verified: 79 VictoryTests, MatchFactoryTests, ContentTests and 37 conquest/simulation tests passed; client builds.
- Leftover for WP-7: the setup stepper is still 10–5000 and treats military as having a target; economic_skirmish needs a fallback range.

### WP-6 AI victory behaviour [x]
Depends on: WP-5
Agent: task-worker
Files: new src/IslandEconomyRTS.Simulation/Ai/MediumAi.Victory.cs, MediumAi*.cs, SkirmishAiTests.cs
Do:
- Aristocrats goal lifts Easy's tier cap.
- Wealth: from 60 % of the target raise the reserve gradually and build only essentials while the balance is positive.
- Military: every level except Easy keeps a standing army. After 45 game minutes declare war on the weakest opponent if not at war. Easy only defends. No peace offers in military mode unless clearly losing.
- Optionally calibrate default targets with a short AI measurement; report findings.
- Test: an AI in military mode declares war and attacks.
Check: SkirmishAiTests.
Result:
- New MediumAi.Victory.cs. Aristocrats goal lifts TierLimit. Wealth: from 60 % with a positive recurring balance Reserve rises to the target; only supply essentials, no upgrades or expansion.
- Military: levels with an attack force keep a standing army (and may take enemy homes) and from 45 min declare war on the weakest settled opponent outside their team. Peace only below 50 % strength; a peace delays the next war by the attack cooldown. No land wars or new alliances.
- Continuous, economic_skirmish and Continued matches unchanged. Files: MediumAi.Victory.cs, MediumAi.cs, .Citizens, .City, .Military, .Offense, .Diplomacy, SkirmishAiTests.cs.
- Calibration (Medium, 3 maps, 60-90 min): population 186-400, aristocrats 0, treasury 0.3-6k, score 1.2-4.6k. Solo at 180-300 min: population 500-1000, aristocrats up to 560, treasury 24-235k, score 7-23k.
- Only population lowered to 1000 (victory_conditions.json, VictoryTests.cs); the rest are late-game goals. WP-11: update DD-134 and GDD §20.
- Verified: 110 SkirmishAi, Victory, MatchFactory and AI tests passed. Probes: military wars led to conquests; wealth mode won at ~210 min.

### WP-7 Victory client [x]
Depends on: WP-6
Agent: task-worker
Files: new client/scripts/Core/VictoryText.cs, MatchSetupScreen*.cs, MenuWidgets.cs, MapCluster.cs, HudEvents.cs, MatchControls.cs, Leaderboard.cs
Do:
- `VictoryText` helper for names, units, descriptions.
- Setup: replace the victory SegmentedControl with a Dropdown with descriptions. Target stepper takes range, step and unit; disabled for continuous and military. Military not selectable in peaceful mode. `VictoryTip` lists all.
- Use `HasTarget` in MatchSetupScreen and Lobby. `MenuText.Victory` e.g. "Wealth, 100,000 coins".
- MapCluster goal card for every non-continuous condition; military shows remaining opponents; hidden after Keep playing.
- Warning when an opponent reaches 75 % and 90 % of the target, derived client-side.
- Result screen labels by condition, replaces duplicate stats, team members of the winner see Victory.
- Leaderboard counts team victory.
Check: client builds, smoke test.
Result:
- New Core/VictoryText.cs (+ .uid) for names, units, descriptions, stepper range (fallback 10-5000) and warning levels. MenuText.Victory uses it.
- Setup: Dropdown with short notes per condition, full description below it and as tooltip. Stepper takes range, step and unit, off for continuous and military. Peaceful disables Military and leaves it for Continuous.
- Goal card for every non-continuous condition, hidden after Keep playing; Military shows opponents left. HudEvents warns once per opponent at 75 % and 90 %.
- Result screen labels by condition, replaces duplicate stats and the Score column, ranks the winning side first. Teammates see Victory; Leaderboard counts team wins.
- Verified: client builds, smoke test passes. Screenshots in %TEMP%\victory-client-shots (setup, goal cards with warning, result).

### WP-8 Audio assets [x]
Agent: task-worker
Files: client/assets/audio/**, tools/build/THIRD_PARTY_NOTICES.md
Do:
- Collect CC0-only audio (Kenney, OpenGameArt, Freesound CC0 or similar). No Anno 1602 files. Prefer Ogg Vorbis; WAV is acceptable if no encoder is available, but keep total size modest (< ~40 MB).
- About 40 effects, 8 ambience loops, 4 calm historical music tracks.
- Record every file with source URL and license in client/assets/audio/LICENSES.md and THIRD_PARTY_NOTICES.md.
- Use stable file names grouped in ui/, ambience/, world/, combat/, music/.
Check: files present, licenses recorded.
Result:
- 58 Ogg Vorbis files (19 MB) in client/assets/audio/{ui,ambience,world,combat,music}, all CC0 from Kenney, OpenGameArt and Freesound; no synthesized substitutes.
- Naming: `<group>/<id>.ogg`; click, chop, cannon, impact and sword have variants `<id>_1..3.ogg`. Music: music/menu and music/game_1..4.
- Loops (all ambience plus world/smithy, mill, saw, market, construction) are crossfaded and imported with loop=true. world/ship_sail, fire and plague are one-shots.
- Added world/plague (funeral bell) for the WP-10 plague cue. ui/victory and ui/defeat are 11-14 s closings of medieval themes.
- world/ and combat/ are mono except thunder and plague. Loudness: music -18, ambience -24, world loops -22, effects about -16 to -20 LUFS.
- LICENSES.md and a new Audio section in THIRD_PARTY_NOTICES.md list every file. Godot import created all 58 .import files.
- Chosen from source descriptions and spectrograms; not auditioned by ear.

### WP-9 Audio core and settings [x]
Depends on: WP-8
Agent: task-worker
Files: client/scripts/Audio/*, SoundFx.cs, AppServices.cs, AppSettings.cs, SettingsScreen.cs, KitButton.cs and other controls
Do:
- `AudioManager` under AppServices with buses Music, Ambience, Effects, Interface.
- `SoundBank` loads by id, variants, slight pitch variation. Missing files stay silent.
- `MusicPlayer` crossfades menu/game music, 1–3 min pauses between game tracks.
- `SoundFx` remains the entry point and forwards to AudioManager.
- Click sounds on KitButton and other controls.
- Settings: master, music, ambience, effects, interface sliders and mute in background. Old `audio/sfx = false` sets effects and interface to 0.
- No audio in headless or `LaunchOptions.Automated` runs.
Check: client builds, smoke test.
Result:
- New client/scripts/Audio/: SoundCatalog (Godot-free SoundId, AudioBus, SoundDefinition, AudioVolumes; linkable into tests), SoundBank, AudioManager, MusicPlayer, ControlSounds.
- WP-10 API: AudioManager.Instance (always exists, check Enabled), .Bank.Next/Get(SoundId), SoundBank.Pitch, AudioManager.BusName, SoundBank.MissingFiles() for the smoke check. SoundFx.Play(SoundId, volumeDb) plays non-spatial one-shots; loops and music are skipped there.
- Music: SoundFx in GameRoot switches to game tracks; 2.5 s crossfade, 1-3 min pause between tracks. Victory/defeat duck the music. Thunder is on the Ambience bus.
- ControlSounds hooks every BaseButton and slider; KitButton.ClickSound overrides. Generic clicks wait for the frame end and yield to an explicit interface sound. PlayCount counts explicit plays.
- Settings: AppSettings.Audio, five sliders with live preview and mute in background (default on); legacy audio/sfx=false zeroes effects and interface.
- Extra files for clicks and window sounds: DataTable, Frames, NumberEdit, UiWindow, WindowWidgets, SelectionWidgets, TopBar, StockDropdown, EventLogWindow, TradeRouteEditor, EconomyWindow.Goods/.Statistics, ShipListWindow, DiplomacyWindow.
- Verified: client builds, smoke test passes. A temporary probe confirmed 58 files, buses, single clicks, migration, crossfade and pause; audio settings screenshot in %TEMP%\audio-settings.png. Not auditioned by ear.

### WP-10 World audio [x]
Depends on: WP-9
Agent: task-worker
Files: client/scripts/Audio/*, GameRoot.cs, WorkerFigure.cs, FellingRenderer.cs, ProjectileRenderer.cs, UnitRenderer.cs, ShipRenderer.cs, SmokeTest
Do:
- `WorldAudio` under GameRoot, listener at `CameraRig.Focus`, pool of 16 spatial voices, per-kind limits.
- `AmbienceMixer` twice per second: sea, wind, birds, forest, harbour, city; crickets at night; rain, storm, thunder from Atmosphere.
- Production loops for smithy, mill, saw, market, construction while producing.
- Work strokes via `WorkMotion.SinceBlow`, falling trees, sheep and cows.
- Ships, harbour bell on docking, cargo.
- Cannons, impacts, swords, muskets, sinking ships.
- Event cues via `SimDriver.EventRaised`: urgent, warning, unlock, fire, plague, victory, defeat.
- Zoom fades details; pause silences work; game speed keeps pitch.
- Put mixing and voice limiting in pure C# and test them (place pure logic where tests can reach it, e.g. linked into the test project or an existing shared project).
- Smoke test checks every sound id has a file.
Check: client builds, tests, smoke test.
Result:
- New Audio/WorldMix.cs (Godot-free WorldMix, AmbienceMix, VoiceLimiter, EventCues), WorldAudio.cs and AmbienceMixer.cs.
- WorldAudio exists only with audio on; renderers call WorldAudio.Active?.Play. 16 spatial voices, per-kind limits, cooldowns and priority; up to 6 production loops.
- Ambience and building scan twice a second. Saw covers foresters and busy shipyards. Muted event kinds stay silent.
- Hooks in WorkerFigure, FellingRenderer, ProjectileRenderer, UnitRenderer, ShipRenderer; GameRoot and SmokeTest updated.
- Tests: SoundCatalog and WorldMix linked in the test csproj, new tests/IslandEconomyRTS.Tests/Core/AudioTests.cs (10 passed).
- Verified: client builds, smoke test passes. Windowed midgame probe showed loops, strokes, animals and ships; a night-storm military run had no errors. Probes removed.
- Not auditioned by ear. Client-side HUD warnings (goal progress, goods shortage) have no cue.

### WP-11 Docs and final verification [x]
Depends on: WP-10
Agent: inline
Files: docs/design/MilitarySystem.md, docs/research/Anno1602-FeatureMatrix.md, docs/DesignDecisions.md, docs/GameDesignDocument.md
Do: Update docs to the implemented state, run full verification, commit and push.
Check: full verify
Result: Docs updated. 1803 tests passed, client builds, smoke test and TCP network smoke pass. Lategame benchmark: medium 3.2 ms/tick, unbeatable 3.6 ms/tick (new --difficulty flag).

## Decisions

- 2026-12-30: Victory conditions replace the disaster package — user choice.
- 2026-12-30: Sequential packages, commit and push at the end — user request.

## Open questions

- None.
