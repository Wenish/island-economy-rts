# Asset production guide

How to add or change a building, plant, ship, prop or figure so that it fits the rest. You need no modelling program.
Assets are C# methods that place simple parts. Read [art-direction.md](art-direction.md) first.

## Workflow

1. Look at a similar asset in the engine and in the code. Copy its proportions.
2. Write the model in the category file (table below) and register its visual id.
3. Render it: `tools/build/art-shots.sh <dir> "38,38,10" --art-lab=sheet:<id>,<neighbour ids>` and open the PNG.
4. Compare with `docs/art-direction/references/`. Fix the biggest difference, render again. Expect three to five rounds.
5. Render it at zoom 26 and from all sides: `--art-lab=sheet:<id>,<id>@1,<id>@2,<id>@3` turns it in steps of 90 degrees, as
   players do.
6. Go through [asset-checklist.md](asset-checklist.md), run the client build and the smoke test.

Never judge a model from code. The picture decides.

| Asset | File | Registered by |
|---|---|---|
| Building | `client/scripts/World/Art/Buildings/BuildingModels.<Category>.cs` | `Add("<visual id>", Method, variants)` |
| Shared building part | `BuildingKit.cs`, `BuildingKit.Props.cs` | |
| Tree, crop, stone, meadow detail | `client/scripts/World/Art/NatureMeshes.cs` | `NatureRenderer`, `FieldRenderer`, `ScatterRenderer` |
| Ship | `client/scripts/World/Art/Ships/ShipModels.<Group>.cs` | visual id in `ShipModels.Get`, see [ships](ships.md) |
| Stone quay, wooden and stone bridge | `client/scripts/World/Art/RoadMeshes.cs` | `RoadRenderer` |
| Paved road, plazas, marketplace floor | `client/assets/shaders/paving.gdshaderinc` | `TerrainMaps.Lay`, view with `--art-lab=paving` at `38,38,26` |
| Figure, cart, horse | `client/scripts/World/Art/FigureKit.cs` | the renderer that moves it |
| Sheep, cow | `client/scripts/World/Art/AnimalModels.cs` | `HerdRenderer`, yard in `BuildingModels.Yards.cs` |
| Colour | `client/scripts/World/Art/ArtStyle.cs` | |

The visual id is `visualId` in `buildings.json`. Pirate and native buildings use `pirate:<building id>` and
`native:<building id>` (`BuildingMeshFactory.VisualIdFor`).

## Measures

1 unit = 1 tile. Ground is y = 0. Origin = centre of the footprint before rotation, W along X, H along Z. **Front = +Z.**
The default camera sees the front and the right side (+X), but all four sides get openings.

| Part | Size in tiles |
|---|---|
| Figure | 0.62 high |
| Door | 0.20 x 0.36, gate 0.42 x 0.44 |
| Window | 0.17 x 0.21, lower edge 0.20 to 0.22 above ground, next storey + 0.45 |
| Stone base | 0.10 high |
| Wall, one storey | 0.45 to 0.60 |
| Wall, two storeys | 1.00 to 1.10 |
| Roof | 0.55 to 0.85 high on a house 0.9 to 1.3 deep |
| Eaves, verge | 0.09, 0.07 beyond the wall |
| Chimney | 0.13 wide, 0.10 to 0.16 above the ridge |
| House in a 2 x 2 footprint | about 1.4 x 1.05, set back 0.15 to 0.25 to leave a front yard |
| Total height | 1 x 1: up to 0.9, 2 x 2: 1.1 to 2.0, merchants and aristocrats up to 2.6, public: up to 3.5 |
| Barrel, crate, sack | 0.20 |
| Fence | 0.17 to 0.20 |

**Footprint rule:** every vertex, including eaves and flags, stays inside W x H. The lab prints `ART LAB: OUTSIDE ...` for each
violation and the smoke test fails on it. Leave 0.05 to spare. Only the front wall of a stone harbour quay may reach over the edge, by as much as a
quay road does (`ShoreDocks.FrontLimit`). Mines and quarries stand on level ground, and
`MountainModel` leads the rock around them: keep the portal at the front (+Z), because workers walk out there, and model only a thin
collar of rock around it. The real mountain rises right behind, from z = 0 at a mine and from z = -0.28 at a quarry, so blocks must reach back to z = -0.47. Judge them with `--art-lab=mountain`, and together with the water mill in the world:
`--scenario chains` at `42,36,12` and `120,37,12`, `--scenario economy2` at `27,50,12`.

**Ground rule:** no plate under the building, not even under the marketplace: a slab always looks laid on top. Paving is painted into the ground. The terrain shader draws a trodden yard under every building tile. Walls and
posts start `BuildingKit.Sink` below ground, because yards slope a little.

**Waterfront:** the front (+Z) of harbour buildings faces the sea. Put a `Pier`, slip or dock on
the front row and register the building in `ShoreDocks.Front`. Its front tiles are then open water down to the sea floor. This is
the whole tile of a one-tile hut, so its model needs a solid body down to `-S.HarbourDepth` under everything that stands at island
level. The building always turns its front to the sea. Harbour buildings and quays stand at island level (DD-095): y = 0
is the plateau, the sea lies `S.HarbourWater` (about 1.3) below, and walls reach down to `-S.HarbourDepth`. Stone first: fronts
are a stone quay (`StoneQuay`, sharing `RoadMeshes.Flagstones` and `RoadMeshes.QuayFace` with the quay road), dry yard rows beside
open bank get `SideWalls`. Wood only where it is needed: a landing down at the water with steps, a slip, or pirate and native work. Check waterfront models with `--art-lab=coast`, which shows them on all four
sides, and turn the camera (fourth value of the camera position).

**Bridges** (DD-096): the deck lies at island level (y = 0 is the plateau), like the road at both ends. The plateau tile at each end
stays level up to the bridge (`TerrainField.SetBridges`), the bank behind it drops steeply, and the bridge model hides that drop with
an abutment of masonry from just below the deck to under the river bed (`RoadMeshes.Abutment`). Check bridges with `--art-lab=coast`.

**Foundations at the edge** (DD-158): walls, gates and towers (`beachAllowed`) and coastal buildings without an own waterfront end at y = 0
like inland. The client puts the masonry below them: `ShoreDocks.Foundation` finds the open sides, `RoadRenderer` draws quay deck and
quay wall there, also at rivers and in the build preview. Do not model it into the building. Check with `--art-lab=walls`.
Wood stands on wood (DD-159): below palisades and wooden gates it draws `RoadMeshes.TimberTop` and `TimberWall`, whose piles continue
the stakes (`ShoreDocks.OnTimber`, pieces that cost no bricks).

**Waterfront next to walls** (DD-159): a waterfront model fills its tiles up to `QuayInset` from the edge on both sides and up to the edge at the front,
all the way down. No open water beside or before it inside the footprint, or a wall next to it leaves a hole. The foundation closes
the last joint. Check with `--art-lab=harbour`, which puts every harbour building between walls, gates, towers and palisades.

**Quay roads next to buildings** (DD-160): the front wall of a stone quay stands in one line with the quay road (`RoadMeshes.WallFace`) and runs to the edge
of the footprint, set by the `Row` argument of `StoneQuay`. The quay road closes its own side (`ShoreDocks.EdgeTowards`): towards buildings in
`ShoreDocks.StoneFront` without a coping, because they bring one, towards huts and camps with one. Check with `--art-lab=quays`.

**Breaches** (DD-159): ruins of wall pieces are walked through (`ruin_wall`, `ruin_palisade`): stumps only in the corners, rubble up to about
0.1 between them.

**Pieces that join** (walls, palisades, gates): the client does not know the neighbours, and a dragged line gives all pieces the same
rotation. A 1 x 1 piece therefore fills its tile and looks the same from all four sides. Test runs, corners, T-junctions and gates.
`BuildingModels.WallTop` is the one height of the stone wall, everything that joins it follows: `Rampart` builds foot, course, walk and
merlons for the wall, the bastion of the watchtower and the solid sides of the city gate.
A gate model is always the open gate; `BuildingModels.ClosedGate` holds the timber leaves and the red and white bar that
`BuildingRenderer` lowers when it is closed. A new gate needs an entry there, the smoke test checks it.
Gates stand over roads (DD-161): the passage is the middle column of tiles along the depth. Keep it free and do not model a floor in it,
the road or quay below shows through. Test gates over every road type and at the shore in the `walls` and `harbour` scenes of the art lab.

## A building, step by step

```csharp
Add("building_bakery", Bakery);                       // in RegisterProduction()

private static void Bakery(BuildingKit b)
{
    // 1. Volume: position, size, wall height, roof height, wall paint, roof paint, ridge along X?
    var h = b.AddHouse(new Vector3(-0.16f, 0, -0.24f), 1.24f, 1.0f, 0.54f, 0.64f, S.Plaster, S.RoofTile);
    // 2. Openings per side: x along the wall, y above ground, z = 0 is the wall.
    b.On(h, Side.Front, () =>
    {
        b.CornerPosts(h.Sx, 0.10f, 0.44f);
        b.Door(0.30f);
        b.Window(-0.28f, 0.22f, 0.24f, 0.20f, S.ShutterGreen, null, true);
        b.Sign(0.08f, 0.52f, S.Wheat.On(Surface.Plain));   // what is made here
    });
    foreach (var side in new[] { Side.Right, Side.Left }) b.On(h, side, () => b.Windows(2, 0.8f, 0.22f));
    b.On(h, Side.Back, () => b.Windows(2, 0.9f, 0.22f));
    // 3. Roof parts.
    b.Chimney(h, -0.3f, 0.2f, 0.16f, S.Brick);           // smoke while producing
    // 4. Signature: one large thing that tells the trade.
    //    (a domed brick oven beside the house)
    // 5. Yard: goods, owner's colour, something green.
    b.Sack(0.5f, 0.5f);
    b.Flag(new Vector3(-0.85f, 0, 0.75f), 0.95f, 0.28f);
    b.Bush(0.8f, 0.8f, 0.8f);
}
```

Composition rules:

- Put the house towards the back left. The front right corner is what the player sees best: the signature prop goes there.
- One dominant volume. Add a second, lower one (wing, shed, tower) for buildings of 3 x 2 and larger.
- Break symmetry: door off centre, one chimney, props in groups of two or three with different sizes.
- Two roofs of a building use the same paint, sheds may use `RoofShingle`.
- One wall material per storey. `Timbered` only above a base of plaster or stone.
- Use `S.X.Darkened(0.05f)` or `.Lightened(0.05f)` for variation, up to 0.15. Never a new `Color`.
- Goods under a roof are invisible from this camera. Put them in front of the posts or let the shed be open and lean away.
- Large copper or bronze parts read as wood. Use `S.Copper` or `S.Gold` for them and add one iron hoop.
- `M.Lump` turns flat goods (bread, hides, ore) into balls. Flatten it by its height or use a thin `M.Box`.
- A bell needs 0.3 to 0.4 of open height under its roof, otherwise nobody sees it.
- A roof that runs into a tower ends before it, or its eaves poke out on the far side.
- Residences have five looks per tier (`ResidenceLooks`), one method per house in `BuildingModels.<Tier>.cs`, listed in `Look(b, ...)`.
  They differ in shape, not in wall material or roof colour. Production buildings have one look, so they can be recognised.
- `BuildingMeshFactory.VariantOf` picks the look from building id, tile and visual id. The id comes from the simulation, so all
  players and loaded games see the same house. Never use another source of chance for it. The placement preview shows look 0.
- A rich house needs parts of different heights and one round or swung form. A plain block with rows of windows reads as a factory.
- A cross roof or eave must end inside the main roof. Check the back in the lab with `@2`.

### Kit reference

| Method | Purpose |
|---|---|
| `AddHouse`, `AddHipHouse` | Base, walls, roof. Returns the `House` for the calls below |
| `Walls`, `Jetty`, `GableRoof`, `HipRoof`, `LeanRoof`, `Spire` | The same in parts: upper storeys, sheds, towers |
| `On(house, side, ...)`, `At(origin, yaw, ...)` | Local coordinates on a wall or at a turned place |
| `Window`, `Windows`, `ArchWindow`, `Door`, `Gate` | Openings |
| `Beam`, `CornerPosts`, `FlowerBox`, `Awning`, `Sign`, `Lantern`, `Banner` | Wall details |
| `Chimney`, `Dormer` | Roof parts. `M.AddSmoke(point, kind)` adds smoke elsewhere. `SmokeKind` = what burns: `Hearth` (default, houses), `SmallHearth` (workshops without fire), `WoodFire`, `Steam`, `Boiler`, `Oven`, `Smokehouse`, `Tobacco`, `Forge`, `Vent`, `Furnace`, `Tar` |
| `Flag`, `LampPost`, `Fence`, `StoneWall`, `Hedge`, `Well`, `Bench`, `Table` | Yard |
| `Barrel`, `Crate`, `Sack`, `Logs`, `Planks`, `Hay`, `HandCart`, `Anvil`, `Stones` | Goods and tools |
| `OpenShed`, `Rack`, `Drape`, `Heap`, `Cask`, `Grindstone`, `Cannon` | Workshop yards: roof on posts, frame to hang goods on, cloth, pile, lying barrel |
| `Tray`, `Basket`, `Cow` (draught animal only), `PaddleWheel`, `OreCart` | Farms, mills and mines |
| `Column`, `Steps`, `Portico`, `ArchBay`, `Dome`, `Balustrade`, `Disc`, `Clock`, `RoseWindow`, `Bell` | Public buildings |
| `Fountain`, `BoxHedge`, `Topiary`, `FlowerBed` | Formal gardens |
| `AddLogHouse`, `AddTimberHouse`, `Course`, `Quoins`, `StepGable`, `CurvedGable`, `OutsideStairs`, `Oriel`, `StairTower` | Residences (`BuildingKit.Houses.cs`): log and timber walls, string course, corner stones, shaped gables |
| `MansardRoof`, `MansardDormer`, `GrandWindow`, `Onion`, `Turned`, `PalaceTower`, `CurvedColonnade`, `FanSteps` | Palaces. `Turned` builds any round body from rings of height and radius |
| `Battlement`, `Merlon`, `RoundTower`, `Loophole`, `Portcullis`, `CannonBalls` | Fortifications |
| `StrawDummy`, `ArcheryTarget`, `WeaponRack`, `Tent` | Training yard |
| `HullOnStocks`, `Sheerlegs`, `Anchor`, `RopeCoil`, `SignalFlags` | Shipyards, harbour |
| `Skull`, `SkullFlag`, `Stakes`, `Chest`, `Campfire`, `ClayPot`, `HideFrame`, `Lean` | Pirates and natives |
| `Bush`, `Tree`, `Cypress`, `Bed` | Green |
| `BuildingModels.Pier`, `BuildingModels.Crane`, `Strut` | Harbour, beams between two points |
| `M.Box`, `M.Cylinder`, `M.TaperedBox`, `M.Lump`, `M.Stone`, `M.LogX` | Primitives of `MeshKit` for everything else |
| `M.RotorBar`, `M.RotorQuad` | Turning parts around an axis along Z (mill sails, wheels). Not inside `At` or `On` |

If you need a prop twice, add it to `BuildingKit.Props.cs` instead of copying it.

### Surfaces

A `Paint` is a colour plus a `Surface`. The surface decides which brush pattern the shader draws:

| Surface | Pattern | Note |
|---|---|---|
| `RoofTile`, `Slate`, `Thatch` | Rows up the slope | v runs up the face, works on any slope |
| `Plaster`, `Timbered` | Soft brush, dark foot. Timbered adds posts, rails and braces | A timbered face should be 0.3 to 0.6 high |
| `Wood` | Boards along the longer side | Faces narrower than 0.17 read as one beam |
| `Masonry`, `Brick`, `Cobble` | Blocks | `Cobble` only on flat ground |
| `Foliage`, `Rock` | Leaf dabs, facets with light tops | For `Lump` and `Stone` |
| `InstanceFoliage`, `InstanceRock` | Like `Foliage` and `Rock`, tinted per instance | Plants and loose stones of the landscape, they take the colours of their region |
| `Cloth`, `StripedCloth` | Folds, cream stripes | Accent mesh |
| `Fleece` | Curly locks, soft light | Only living sheep, `S.Wool` is for bales |
| `Metal`, `Glow`, `Basin`, `Window`, `Lawn`, `Soil` | As named | |
| `Plain` | Quiet paint | Small parts below 0.1. `S.Stone.On(Surface.Plain)` removes a pattern |

Small parts look noisy with a pattern. Below about 0.1 tiles use `.On(Surface.Plain)`.

## Mountains

Nobody places mountains by hand: every connected group of rock tiles of a map becomes one mountain when the map loads. What you design are the peaks
and the rules that put them together.

| File | Holds |
|---|---|
| `client/scripts/World/Art/MountainShapes.cs` | Hand-written peaks: `Horn`, `Pyramid`, `Shoulder`, `Terraces`, `Crag`, `Tooth` |
| `client/scripts/World/Art/MountainModel.cs` | One mountain: chooses the variant (`Choose`), bank (`Bank`), peaks (`Compose`, `Add`), shape around mines and quarries (`SetSites`), rounding (`Soften`) |
| `client/assets/shaders/mountain.gdshader` | Paint: rock tones, light ridges, ore, grass on ledges, snow |

**A new peak**

1. Add a `Peak` to `MountainShapes`. Write 6 to 10 lines around the summit, ridges and gullies in turn, 25 to 55 degrees apart. Each line has three
   bends `(distance, height, degrees aside)`, as shares of the length of the line and the height of the peak.
2. Keep ridges high for long (about 0.8, 0.55, 0.3) and gullies low early (0.77, 0.4, 0.14). Bend ridges a few degrees left and right, straight ones
   look like a tent. Different lengths and angles for every line, no symmetry.
3. `Spread` at least 0.88. Below 0.8 it looks like a needle. `Grass` from 0.25 (bare) to 1 (forest mountain).
4. Add it to `Summits` or `SidePeaks`. It is turned, mirrored and stretched to fit the rock tiles by itself.

**A new variant of the family**

1. Add it to `MountainKind` and to `Choose`: from how many tiles, which proportions, how often.
2. Decide in `Compose` which peak is the main one and how high the others are (`shares`). A double peak has one second summit of about 0.75, a ridge a
   chain of falling heights, a forest mountain is lower with `Terraces` and grass everywhere, a snowy peak sets `SnowFrom`.
3. Add a row to `ArtLab.Family` with an outline of straight faces of 2 or more tiles, like `MountainOutline` draws them.

**Judge it** with `--art-lab=peaks` at `38,38,30` from all four sides (all variants next to each other), `--art-lab=range` at `34,17,18` (beside a town) and
`46,31,12` (small ones), `--art-lab=mountain` at `14,15,9` (mines and quarries, from all four sides). Then on real maps. The smoke test checks for Four Isles and two generated maps
that nothing reaches over the rock tiles, that there are no holes and that every summit can be clicked.

## Plants

Everything that grows or lies in the landscape leans towards the region of its island (DD-167): give the renderer `RegionLook.Crown`, `Fir`, `Herb` or `Stone`
as a factor on the tint. Buildings, their gardens, props, crops and ore never do, so their stones stay `S.Boulder`, not `S.LooseStone`.

Leaves of MultiMesh plants use `Surface.InstanceFoliage` in white. The renderer passes the tint, so one mesh gives many
trees. Give all lumps of a crown the same `core` point, otherwise every lump shades like a separate ball. Trees need a
`far` version below 60 triangles. Crops are one mesh per tile and have rows along X. Fruits only appear on the ripe
version.

Small things on the ground (tufts, flowers, pebbles, gravel, DD-177) must never look as if they float:

- Model the lowest part a little below y = 0, stones with about a third in the ground. Blossoms need a stalk.
- Put them on `TerrainBuilder.GroundAt`, the ground as it is drawn. `TerrainField.Height` is smoother and lies higher at the edge of a bank.
- Give the mesh a soft spot with `shade:` in `NatureMeshes.Get`, a little larger than the thing itself. Real shadows stay off.
- Compare with `references/45-grounded-details-before-after.jpg`, also at zoom 44: no dark dots may be left on the meadow.

## Ships

Everything about ships is in [ships.md](ships.md): the seven designs, the parts kit, yards that turn, deck loads, checks. In short: each
ship has its own hand-written hull and its own sails, never a scaled copy. Lengths: small trader 1.8, transport 2.2, small warship 2.3,
large trader 2.7, large warship 3.1.

Banks of rivers and lakes (DD-166), view with `--art-lab=rivers` at `38,37,8`:

- `ScatterRenderer.Bank` puts reeds (`NatureMeshes.Reeds`), gravel and flat river stones along the water. Only in spots: long stretches of
  every bank stay free, and nothing stands beside springs and rapids. They disappear below buildings, roads and bridges.
- Gravel is one stone per instance, three to seven in a spot, each where the bank meets the water and tilted with it. Never model a patch of stones as
  one mesh: it cannot follow the bank, its edge floats, and the same patch is recognised everywhere.
- Reeds are full clumps of leaves with one or two brown heads. Many heads in a row look like a fence.
- A stone in the river belongs to the foam behind it, see [technical-art-guide.md](technical-art-guide.md#water). Never put one elsewhere.

Foam and marks on the water:

- The sea is transparent and as large as the map. Everything transparent that lies on it needs a higher render priority
  (`Materials.SeaPriority`, `WakePriority`, `SeaMarkPriority`), otherwise the sea is painted over it.
- `WakeRenderer` draws the wakes of all ships along the sailed path, so a turn shows in the water. Never fix this foam to the hull.
- `HullWaterRenderer` draws the dark edge at every hull and the foam seam and rings of resting ships (DD-128, [ships.md](ships.md)).
- Rings and markers at sea use `Materials.SeaMark` at `TerrainHeights.WaterLevel`, not the height of the land.
- Check with `--ship-shots=<dir>`: it sails a ship through turns and saves pictures of ring, marker and wake.

Impacts and smoke of battles (DD-157), view with `--art-lab=impacts`:

- `ImpactRenderer` draws everything from small bits on a path that is fixed at the start. Position follows from the age alone, so it is
  right while paused and at every speed. A new effect is a new method that adds bits, never a node, light or particle system.
- Solid bits (boards, stones, clods) use the painted material and get sun, shadow and night by themselves. Clouds are unlit lumps with
  a light and a dark side, fire is the only thing that shines.
- Water is made of jets that reach from the surface to their tip. Loose balls of foam look like a snowman.
- Whatever flies comes down again and leaves a small trace: a splash, a floating board.

## Figures, carts, animals

`FigureKit` builds them all: `Body(coat, hat, skin, apron)`, `Leg`, `Arm`, `Tool`, `Pack` for walkers with moving limbs,
`Unit(kind, colour)` for the parts of a soldier (`FigureKit.Units.cs`), `Horse`, `Wagon`, `WagonLoad`, `WagonTilt`, `FireEngine`. View units and carts with `--art-lab=figures`,
walkers at their work with `--art-lab=workers`, fishers with `--art-lab=coast`.

- Every model faces +Z. Renderers of units and carts turn it by 90 degrees, because the simulation's zero heading is +X.
- Figures are 0.62 high with a head of 0.16. One saturated coat colour, everything else brown or cream.
- From above you see the hat first. A new profession gets its own `Hat` and tool, not only another coat colour.
- Limbs that move are separate meshes with the joint in the origin (`Hip`, `Shoulder`).
- Loads are white and tinted per good. The goods colour has to be readable at zoom 26.
- Draught ponies have separate legs, head and tail. `WagonBatch` uses
  distance travelled for the trot and wheel rotation. Attach loads and covers to the bed transform returned by `Draw`.
- Paint coat areas with `ArtStyle.PonyCoat`. Only those faces receive the colour chosen by `PonyCoatFor(cartId)`.
  Use the replicated cart ID even if the horse moves to a different MultiMesh slot.

Coming out of a building (DD-122), view with `--art-lab=doorstep`:

- Paths of the simulation start and end inside a building. Never draw a figure there: ask `Doorstep.Presence` how much of it is there
  and use `Doorstep.Pose` for size and hop. It is gone 0.10 in front of the wall and complete at 0.46, because figures that only
  pass by walk at 0.5.
- When it comes or goes, `PuffRenderer.Add` puts a cloud of dust on the ground. Size 1 fits a person, 1.6 a cart.
- The chains scenario test fails when a walker or cart is drawn on a building tile. Miners and fishers are the
  exception, their tunnel is open and their landing is outside.

Land units (DD-152), view with `--art-lab=figures` and in motion with `--scenario military --unit-shots=<dir>`:

- `UnitParts` are the meshes of a type with their joints in the origin, `UnitMotion` holds the poses, `UnitFigure` puts them together,
  `UnitRenderer` decides what a unit does. `UnitBatch` draws one MultiMesh per part and colour: add parts, never nodes.
- Place legs from the foot up. While a foot is on the ground it moves back exactly as fast as the body moves ahead (`UnitGait`), and the
  hips sink instead of hopping.
- A fight follows `AttackCooldownTicks`: the weapon is raised before the damage and passes the target in its tick (`UnitStrike`).
- The smoke test (`CheckUnits`) fails when a foot slides, a pose jumps, a blow lands late or two types fight alike.
- `BuildingKit.Sword` is the one sword of units, racks, the swordsmith and soldiers on deck.

Working figures (DD-124), view with `--art-lab=workers`:

- `WorkMotion` holds the poses of each `Trade` and says where a worker stands, `WorkerFigure` shows them. A new trade needs an entry in
  `TradeOf`, `Period`, `Pose`, in `WorkerFigure.Gear` and in `BodyOf`.
- A pose follows only from the seconds worked, never from a timer of its own. So it is right while paused, at every speed and after
  loading, and the last stroke lands at the end of the work. The smoke test checks that every trade moves, and differently.
- Tools have the grip in the origin, the handle along +Z and the edge down. `Level` turns a tool so that it points ahead of the
  figure whatever the arm does (musket, bow, rod).
- Arms are one piece. To reach forward or back turn the body (`Twist`), as for the bow.
- Put the worker where the camera sees tool and target: beside the trunk, at the front edge of a grain field, at the edge of the wood.
- A tree under the axe leaves the forest mesh (`NatureRenderer.Lift`) and is drawn by `FellingRenderer` until it lies on the ground.

Grazing animals (DD-091), view with `--art-lab=herds`:

- `AnimalModels` builds body, head and leg as separate meshes, `Joints` says where they turn. `Herd` decides where the animals go,
  `HerdRenderer` draws them. A sheep is about 0.37 long, a cow 0.55, both larger than real beside a house so that they read.
- Fluffy wool is a main lump and a dozen small ones with the same `core`, painted with `Surface.Fleece`. The outline does the work.
- Big head, short legs. Lambs and calves are the same meshes at 0.62 with a head 1.22 times as large.
- Coats are meshes of their own (`SheepCoats`, `CowCoats`), white sheep also vary by tint. Black is a warm charcoal (`BlackFleece`,
  `BlackCow`), pure black loses the curls. `Herd` picks the coat from the building id and the number of the animal in the herd, never
  from `_random`: all clients must see the same animals (DD-162).
- Everything that walks uses `Materials.Creature`. `Materials.Painted` takes its brush pattern from the place, which flickers on a
  moving body.
- A farm with animals gets a `Yard`: the way from the front edge to an open, dark barn gate and the places of the animals that stay in
  the yard. Never bake an animal into the model of a farm.
- A shorn sheep is a thin body of its own under the fleece. The fleece shrinks into it and grows out of it again (`Animal.Wool`). The
  shepherd (`HerdShepherd.cs`) is a `WorkerFigure`.

Game of the woods (DD-163), view with `--art-lab=wildlife`, all hunters at the same moment with `--art-lab=wildlife:<seconds>`:

- `WildlifeRenderer` places the groups and knows the people and hunters, `WildGroup` decides what a group does, `WildGround` says where
  it can walk, hide and is left alone. `AnimalBatch` draws game and pasture animals alike.
- Species, coat and size follow from the map tile of a group, so every client sees the same animals. Where they walk is random.
- Game belongs to the edge of a wood. Below the crowns nobody sees it, so it also comes and goes there.
- Deer are red-brown with a white rump, boar dark with a bristly back. Antlers are larger than real, they are what makes the buck.
- `Animal.Gallop`, `Alert` and `Fallen` are the poses only game has. At a gallop front and back legs swing in pairs.
- Every `WorkerFigure` that should scare game needs `Wild`. Hunters do not scare it, only their shot does.

Residents and dogs between the houses (DD-165), view with `--art-lab=residents`, another moment with `--art-lab=residents:<seconds>`:

- `StreetLife` decides who is out, where and when. It is a pure function of match seed, tick, houses and roads, so every client sees the
  same without a message. Never use `Random`, the camera or a setting of the player in it. It does not use Godot, the tests compile it too.
- `ResidentMotion` holds the pose of each `Pastime`, `FigureKit.Residents.cs` the figures and props, `ResidentRenderer` draws them with
  `UnitBatch`. A new activity needs a `Pastime`, a cast in `ByDay`, a pose and its prop in `Held`, `HeldLeft`, `Before` or `Furniture`.
- A pose follows only from `StreetMoment`. The smoke test (`CheckResidents`) fails when an activity stands still or jumps, or when two
  renderers show different people at the same tick.
- Each people has its own cut and colours: linen, wool, blue and wine, black with a ruff, bright silk with gold. Women wear a gown and
  let the arms hang beside it. Children are 0.68 as large with a head 1.24 times as large.
- Dogs are a `Species` of `AnimalBatch`. The coat belongs to the house.
- People stand 0.2 from the wall or at the edge of the road, the carts drive in the middle.

Cats on the fields (DD-178), view with `--art-lab=cats`, a farmer on his way to a sleeping cat for some seconds with `--art-lab=cats:<seconds>`:

- `FieldCats` decides which farm has a cat, when it is out and where it goes. It is a pure function of match seed, tick, farm and fields, so every
  client sees the same without a message. Never use `Random`, the camera or the growth of a field in it: the growth changes while the cat is out.
  It does not use Godot, the tests compile it too.
- Workers wake a sleeping cat. `CatTrip.Listen` takes the tick from the trip of the worker, so it does not matter who looks and how often. It is
  the only thing that is remembered, who joins later sees the cat sleep on until the slot is over.
- Ripe grain is higher than a cat, so it sleeps on the border between a field and open land. The raised tail shows where it walks.
- Cats are a `Species` of `AnimalBatch`. `Animal.Sit` tilts the body around the hind hips, `Animal.Curl` changes to the mesh of the curled up cat.
  The coat belongs to the farm. Screenshots (`--camera`) print where cats are on the map. The smoke test is `CheckCats`.

Bigfoot and the monster in the sea (DD-171), view with `--art-lab=legends`, another moment with `--art-lab=legends:<seconds>`:

- `LegendSightings` decides when and where. It is a pure function of match seed, tick and the fixed map, so every client sees the same without a
  message. Never use `Random`, the camera or a setting of the player in it. What is built on the way only cancels a sighting, it never moves
  it. It does not use Godot, the tests compile it too.
- `LegendModels` holds the meshes, `LegendRenderer` the poses. Bigfoot is as high as the crowns and lighter than the shade of the wood, otherwise
  nobody sees him between the trees. He takes the way where the fewest trees stand in front of him in the usual view.
- The monster needs no transparency, the open sea hides everything below the surface. Its foam goes through `FishingBoats.Foam`.
- In a match the F8 panel says when and where the next sighting is and moves the camera there. The smoke test is `CheckLegends`.

## Cost

Triangles per asset: 1 x 1 building 1,500, 2 x 2 house 4,000, large public building 12,000, tree 450 (far 60), ship 6,000, figure 250, resident with prop and seat 700, sheep 600, cow 850, deer and boar 600, cat 370, Bigfoot and sea monster 1,800.
The lab prints the triangles of each building.
Buildings are cached meshes and drawn once per building, so more triangles are cheaper than more nodes. Never add a node, light or
material per building.
Models get simpler by themselves while zooming out, below the size of a pixel. Never add a zoom limit, see
[Level of detail](technical-art-guide.md#level-of-detail). Run the [performance test](../technical/Platforms.md#performance-test-dd-094)
before and after a change to shaders, lights or renderers.
