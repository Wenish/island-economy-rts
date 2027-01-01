# Ships

How the seven ships are designed and built, and how to change or add one. Decisions: DD-126, DD-128 (water at the hull), DD-157 (hits and damage). General rules:
[asset production guide](asset-production-guide.md). Pictures: [references](references/README.md), 24 to 30.

## What makes a ship readable

The camera looks down at 52 degrees, normal play is at zoom 26. A small trader is then about 60 pixels long. So a ship is recognised
in this order: outline of the sails, length and height, colour of sails and strake, and only then details on deck.

1. **Outline first.** Number, shape and place of the sails belong to one ship only. Check with `--art-lab=ships:silhouette`.
2. **Tall sails, low hulls.** Heights appear at 62 % of their size. Sails are as wide as two hulls.
3. **Few, large parts.** No rope below 0.018 tiles, no post below 0.022, no more than three ropes per side and mast.
4. **One loud colour.** The owner's colour or the pirates' red. Everything else is wood, canvas and a little gold.
5. **Gold is a rank.** The large warship is gilded all over, the small one on its rails. Merchants and pirates have `S.Trim`.

## The seven ships

Sizes in tiles (hull without bowsprit), measured by the smoke test. Triangles without load.

| Ship | Model after | Length x beam x height | Triangles | Recognised by |
|---|---|---|---|---|
| Small trader | small cog-like coaster, about 1600 | 1.78 x 0.82 x 1.76 | 1,374 | one square cream sail on a short, round hull |
| Large trader | fluyt | 2.74 x 1.14 x 2.46 | 2,980 | deep belly, broad strake in the owner's colour, three masts |
| Small warship | pinnace | 2.28 x 0.75 x 2.04 | 1,950 | narrow hull, very long bowsprit, red gun strake, diagonal bands |
| Large warship | galleon | 3.14 x 1.10 x 2.80 | 5,307 | three masts with diagonal bands, gilded tiers and a high stern |
| Troop transport | caravel | 2.20 x 0.90 x 1.96 | 1,486 | two lateen sails, open deck with soldiers around a banner |
| Pirate ship | xebec | 2.40 x 0.68 x 1.95 | 1,872 | one huge dark lateen sail with a skull, red jib, low narrow hull |
| Pirate settler ship | worn merchant ship | 2.12 x 0.94 x 2.02 | 2,279 | patched dark square sail, crow's nest, goods on deck, grey wood |

Length and beam are also the hull that cannonballs hit (DD-156): change `hullLength` and `hullBeam` in `ships.json` together with the
model, the smoke test compares them.

Pairs that must never look alike, and what separates them:

| Pair | Difference |
|---|---|
| Small trader, pirate settler | cream sail against patched dark sail; one mast against two, crow's nest, high square stern |
| Small warship, pirate | square sails with a band against one huge dark triangle; red foresail |
| Large trader, large warship | broad coloured strake, wide belly and small triangular aft sail against gilded tiers, red gun strake, three crow's nests and a sail below the bowsprit |
| Transport, small trader | two swept triangles with a gap for the soldiers against one square sail |

## Colours of the owner

| Ship | In the owner's colour |
|---|---|
| Merchants | broad strake, pennants, thin band along the top of the main sail |
| Transport | strake, pennants, banner between the soldiers |
| Warships | wide diagonal band on every square sail, castle walls, pennants |
| Pirates | only the small flag at the stern. Dark sails, skull and red pennants are the same for all crews |

Ship types that pirates own without being pirate ships get an extra black flag (`ShipFigure.SetOwner`).

## Fishing boats

Rowing boat (players), tarred boat (pirates) and canoe (natives) of the fishing huts, DD-151. They are 0.7 tiles long and open, without
mast or owner's colour. A person kneels in the middle, so keep the floor free there.

- Models: `Art/Ships/ShipModels.Boats.cs`. Display: `FishingBoats.cs`, their rings and wakes are drawn by `ShipRenderer`. Fisher: `WorkerFigure.GoFishing`.
- Route, stops and casts: `FishingTrips` in the simulation project. They follow from the building, its production clock and the map only.
  Never use local time or random numbers there, or players see different things.
- Night and storm: the boat stays at the landing for every cycle that touches one of them and he fishes from the shore (DD-153). Decided by
  `Atmosphere.KeepsBoatsIn` from the schedule of the match, not from the settings of the player. `--atmosphere` and the debug panel overrule it.
- Ships: a boat rows aside when a ship would pass too close (DD-173). `FishingGiveWay` in the simulation project adds an offset to the route,
  stepped once per tick from `SimDriver.BeforeTick` and at the start of each frame. Never step it with frame time or only for boats in view.
- View: `--art-lab=fishing:40,pass=2` shows the boats 2 s before three ships are in front of the middle huts.
- View: `--art-lab=fishing` at `36,20,12` shows all phases, `--art-lab=fishing:34` all huts 34 s into the same cycle.

## Files

| File in `client/scripts/World` | Content |
|---|---|
| `Art/Ships/ShipHull.cs` | Hull lofted through hand-written `Station`s, `Level` = edge and deck of the hull or a castle |
| `Art/Ships/ShipKit.cs`, `.Rig.cs`, `.Fittings.cs` | Parts: strakes, wales, caps, castles, windows, gun ports, masts, sails, marks on sails, lion, lanterns |
| `Art/Ships/ShipModels.cs` and one file per group | One method per ship, places for guns, goods and soldiers, weight |
| `Art/Ships/ShipLoad.cs` | Goods, mounted guns and soldiers as one shared mesh per state |
| `Art/Ships/ShipDamage.cs` | Holes, broken rails and flames as one shared mesh per state (DD-157) |
| `ImpactRenderer.cs`, `assets/shaders/impact_cloud.gdshader` | Impacts of all cannonballs, smoke of damaged ships, spray of sinking ones |
| `ShipFigure.cs` | One ship as a node: load, damage, colours, flags, lantern, motion, sinking, muzzles. Knows nothing of the match |
| `ShipRenderer.cs` | Ships of the match: interpolation, berths, picking, sinking |
| `HullWaterRenderer.cs`, `assets/shaders/hull_water.gdshader` | Water around the hulls: dark edge, foam seam, rings |
| `ShipPreview.cs`, `UI/ShipArtPanel.cs` | F8 section "Ships on show" |
| `assets/shaders/painted_ship.gdshader` | `painted` plus turning yards, soot and torn sails |

## Building a ship

Bow = +X, waterline y = 0, starboard = +Z. All parts on the sides are built for both sides.

1. **Stations.** Half width at rail, belly and waterline, and rail height, from stern to bow. Belly wider than rail = round merchant.
   Similar widths = lean fighter. Never scale the stations of another ship: that is how the old ships all looked alike.
2. **Strakes** from the waterline (0) to the rail (1): dark below, wood, one coloured strake, light top. Then `Wale` and `Cap`.
3. **Castles** with `Raise`. A stern in two or three steps, each with its front wall (`CabinFront`) and windows. Keep the hull itself
   nearly level there, otherwise the decks become one long ramp.
4. **Masts and sails.** `SquareSail` hangs on its mast (`mast` = x around which it turns). `LateenYard` and `TriangleSail` start at
   `ShipKit.Beside`. Marks (`SailBand`, `SkullMark`, `Patch`) follow the belly by themselves.
5. **Places.** `GunPort` in the order in which guns are mounted, middle first. At least `maxCannons / 2` ports, `unitCapacity` places in
   `TroopBlock` and some `CargoRow`s. The smoke test checks this.
6. Register the visual id in `ShipModels.Get`, look at the pictures below, and repeat.

## Yards that turn

A square sail seen from its edge is a line, and the ship loses its outline. Therefore the crew hauls the yards around: the instance
parameter `trim` turns them by up to 35 degrees to the side on which the sails show their face, and moves triangular sails to the
viewer's side of the mast. It is presentation only and takes a moment, as on a real ship.

- Alpha of the vertex colour = place of the mast (`MeshKit.Pivot`). Alpha 1 = does not turn, 0 = triangular sail (`MeshKit.Tacks`).
- Everything that hangs on a yard needs the pivot, ropes only at that end (`Line(..., yard: x)`).
- Marks have a `Lift` in the mesh. Never place them above the cloth by hand, they would be behind it on the other tack.

## Motion

| What | Rule |
|---|---|
| Bobbing, rolling, heeling | `Weight` 1 (small trader) to 2.4 (large warship): heavy ships move slower and less |
| Sails | breathe 0.014 tiles, no more, or they look like jelly |
| Water at the hull | dark edge always; foam seam and rings only at rest, one ring per bob. They stay in the water when the ship turns or leaves, and are gone after 1.8 s |
| Berth | a resting ship turns parallel to the nearest wall and moves off by half its beam. The match does not know about it |
| Shots | up to four balls from guns on the target's side, one after the other, each with smoke. Every ball does its own damage (DD-156) |
| Hit | the ship rolls away from the ball, heavy ships less |
| Sinking | 3.2 s from the last hit: lean, stern first, spray, boards that stay on the water. The fire goes out first |

## Damage

What a ship has lost of her health shows by itself (DD-157, `ShipFigure.SetDamage`). It is presentation only, follows the match within a
second, is right at once after loading and goes away after a repair.

| Health | To see | Made by |
|---|---|---|
| below 100 % | dabs of soot that grow and run together | shader, `damage` per instance |
| below 75 % | holes with torn boards, first round shots through the sails | `ShipDamage.HolesOf`, shader |
| below 50 % | up to eight holes, broken rails, rags at the foot of the sails, thin grey smoke | `ShipFigure.Smoke` |
| below 25 % | flames on deck, dark smoke, 4 degrees of list, lies deeper | `ShipDamage.FlamesOf`, `ShipFigure.Pose` |

- The id of the ship picks one of four patterns and shifts soot and holes, so every player sees the same and neighbours differ.
- Holes lie on the curve of the hull (`ShipHull.Side`) and keep clear of the gun ports. A new ship type gets everything by itself.
- The pattern in a sail comes from its UV and seed, never from the place in the world. Otherwise band and skull get other holes than the cloth.
- About two thirds of the canvas stay even on a ship close to sinking. Without sails she can no longer be recognised.
- Balls of smoke stay in the air where they were made, so a sailing ship draws a trail.

## Water at the hull

`ShipHull.Skirt` builds a flat band around the waterline of each type from its stations, so a new ship gets it by itself. `UV.x` is the
distance to the hull. The band stays level while the ship rolls and begins 0.05 tiles below the hull, so no gap opens. The noise that
breaks seam and rings lies still in the world. Rings must stay faint and broken: a closed line looks like the selection ring.

Only the dark edge belongs to the ship. Seam and rings belong to the water: `HullWaterRenderer.Track` keeps the pose at which they began,
and leaves them there as soon as the ship moves by more than 0.015 tiles or radians. Never move them with the hull.

| Weather | Water at the hull |
|---|---|
| Little wind, fog | rings wide, clear and less torn (`air_wind` below 1) |
| Clear | faint, broken rings |
| Rain | weaker rings, slightly more foam |
| Storm | no rings. Foam piles up on the side the swell runs against when a crest arrives, streaks drift off on the other side |

`swell_phase` in `painterly.gdshaderinc` is shared with the sea, so the foam comes with the crests that the player sees.
Check with `--art-lab=ships:turned --atmosphere=14.5,storm`, also with two quarter turns: from the default view the windward side is hidden.

## Checking

| Command | Shows |
|---|---|
| `tools/build/art-shots.sh <dir> "38,38,17;38,38,26" --art-lab=ships` | all types in formation |
| `... --art-lab=ships:silhouette` | outlines |
| `... --art-lab=ships:turned` | four headings |
| `... --art-lab=ships:loads`, `ships:full` | deck empty, half, full |
| `... --art-lab=ships:damaged` | all types with 100, 70, 40 and 15 % health, also with `--atmosphere=night` |
| `... "38,38,9;4.9,4.9,7" --art-lab=impacts` | every impact at five moments: ship and water, then ground, stone and wood |
| `... "16,32,13;32,16,13" --art-lab=ships:harbour` | at quays and shipyards |
| `... "38,38,7" --art-lab=ships:<ship id>,<ship id>` | some ships close up |
| `--ship-shots=<dir>` | turns, wake, ring, stopping, resting and leaving, F8 preview in a real match |
| `--ship-shots=<dir> --art-lab=ships:battle` | broadside, hits and sinking. Exit code 1 if no ship was hit or went down, also headless |
| `--bench --art-lab=ships:fleet100` | cost of many ships |

In a development build F8 has "Ships on show": type, load, colour, damage, a hit, heading, outline and hull without sails, only on this screen.

## Mistakes to avoid

- `Materials.Painted` on something that moves: its brush strokes stay in the world and flicker. Ships use `Materials.Ship`.
- White wood outside of the accent mesh: it stays white. Owner paint always goes into `A`.
- Foam in the ship model. `WakeRenderer` (under way) and `HullWaterRenderer` (at rest) do that.
- Changing length or beam without looking at the harbour scene.
- Taking sizes from a constant. Ring, health bar, picking, wake and shots read `ShipModels.Model`.
