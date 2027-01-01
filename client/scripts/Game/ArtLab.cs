using System.Text;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Art sandbox (<c>--art-lab</c>): builds a throwaway match on a hand-made map and fills its state directly, so
/// assets are judged with the real renderers, camera and light, without GUI. "island" is the style reference scene,
/// "coast" has every waterfront building on all four sides of an island with the shore of generated maps (one tile deep), a river mouth,
/// a water mill and the free trader, "mountain" has mountains of all sizes with mines and quarries on all sides, "sheet" shows every building model in rows (optionally only some ids, "id#3" with the look 3, "id@2" turned by two quarters, "id!40" 40 % built,
/// "id!fire", "id!plague", "id!closed" for a gate), "residences" all looks of all residence tiers (one row per tier, "residences@2" turned), "figures" every unit, wagon and market cart, "herds" sheep and cattle farms with much and
/// little pasture, "doorstep" carriers and carts at every stage of coming out of a building, "ships" all ships (<c>ArtLab.Ships.cs</c>), "workers" every trade at four moments of its work (DD-124),
/// "residents" everybody of the streets with all activities (DD-165), "wildlife" deer and wild boar in all poses, in their woods and in front of hunters (DD-163),
/// "legends" Bigfoot and the monster in the sea at several moments (<c>ArtLab.Legends.cs</c>, DD-171),
/// "fire" fire carts at work on burning houses (DD-129), "impacts" cannonballs that hit (DD-157), "paving" every road finish as street and square, with marketplaces,
/// "rivers" lakes, springs, forks and mouths on all sides (<c>ArtLab.Rivers.cs</c>, DD-166).
/// "reefs" the rocks in the open sea, every kind on every outline (DD-174).
/// "regions" the same island in all nine parts of the world (<c>ArtLab.Regions.cs</c>, DD-167).
/// Dev only: the map lives in a private copy of
/// the content and never reaches normal matches.</summary>
public static partial class ArtLab
{
    // ~ ocean, : shallow water, . beach, g grass, f forest, r rock, w river, l lake
    private static readonly string[] Island =
    [
        "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
        "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
        "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
        "~~~~~~~~~~~~~~~~~::::::::::::~~~~~~~~~~~~~~~~~~~~~~~",
        "~~~~~~~~~~~~~::::::.......::::::::~~~~~~~~~~~~~~~~~~",
        "~~~~~~~~~~~:::.....fffffg.....::::::~~~~~~~~~~~~~~~~",
        "~~~~~~~~~:::...ffffffffffffggg...:::::~~~~~~~~~~~~~~",
        "~~~~~~~~:::..fffffrrrrrffffffggg...::::~~~~~~~~~~~~~",
        "~~~~~~~:::..ffffrrrrrrrrffffgggggg..::::~~~~~~~~~~~~",
        "~~~~~~~::..fffffrrrrrrrrrffgggggggg...:::~~~~~~~~~~~",
        "~~~~~~:::.ffffffrrrrrrrrrgggggggggggg..:::~~~~~~~~~~",
        "~~~~~~::..fffffffrrrrrrrggggggggggggg...:::~~~~~~~~~",
        "~~~~~~::.ggffffffffrrrrggggggggggggggg..:::~~~~~~~~~",
        "~~~~~:::.gggfffffffgggwggggggggggggggg...:::~~~~~~~~",
        "~~~~~::..gggggffffggggwwgggggggggggggggg..::~~~~~~~~",
        "~~~~~::..ggggggggggllllwggggggggggggggg...::~~~~~~~~",
        "~~~~~::.gggggggggglllllwggggggggggggggggg.:::~~~~~~~",
        "~~~~~::.ggggggggggllllwwwggggggggggggggg..:::~~~~~~~",
        "~~~~~::.ggggggggggggggggwggggggggggggggg...::~~~~~~~",
        "~~~~~::..gggggggggggggggwwgggggggggggggg...::~~~~~~~",
        "~~~~~:::.ggggggggggggggggwwggggggggggggg...::~~~~~~~",
        "~~~~~~::.gggggggggggggggggwwgggggggggggg..:::~~~~~~~",
        "~~~~~~::..gggggggggggggggggwwgggggggggg...:::~~~~~~~",
        "~~~~~~:::.ggggggggggggggggggwgggggggggg..:::~~~~~~~~",
        "~~~~~~~::..gggggggggggggggggwwggggggggg..:::~~~~~~~~",
        "~~~~~~~:::.ggggggggggggggggggwgggggggg..:::~~~~~~~~~",
        "~~~~~~~~::..gggffggggggggggggwwgggggg...:::~~~~~~~~~",
        "~~~~~~~~:::..ggffffgggggggggggwggggg...:::~~~~~~~~~~",
        "~~~~~~~~~:::..gfffffggggggggggwwggg...::::~~~~~~~~~~",
        "~~~~~~~~~~:::...fffffggggggggggw....:::::~~~~~~~~~~~",
        "~~~~~~~~~~~:::::...........gg..ww.::::::~~~~~~~~~~~~",
        "~~~~~~~~~~~~~:::::::::::::....::w::::~~~~~~~~~~~~~~~",
        "~~~~~~~~~~~~~~~~~~::::::::::::::::::~~~~~~~~~~~~~~~~",
        "~~~~~~~~~~~~~~~~~~~~~~~~~~:::::~~~~~~~~~~~~:::~~~~~~",
        "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~::r::~~~~~",
        "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~:rr::~~~~~",
        "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~::::~~~~~~",
        "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
        "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
        "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~",
    ];

    /// <summary>Test island town: building id, x, y, rotation. Roads are drawn with <see cref="Roads"/>.</summary>
    private static readonly (string Id, int X, int Y, int R)[] Town =
    [
        ("trading_post", 39, 16, 3), ("fishermans_hut", 40, 13, 3), ("small_shipyard", 38, 22, 3),
        ("church", 28, 10, 0), ("marketplace", 28, 15, 0), ("tavern", 33, 11, 0),
        ("pioneer_residence", 25, 11, 0), ("pioneer_residence", 25, 14, 1), ("settler_residence", 33, 14, 0),
        ("settler_residence", 33, 17, 1), ("citizen_residence", 28, 19, 0), ("citizen_residence", 30, 19, 0),
        ("merchant_residence", 33, 20, 0), ("aristocrat_residence", 30, 23, 0), ("settler_residence", 33, 23, 2),
        ("windmill", 14, 17, 0), ("grain_farm", 11, 20, 0), ("sheep_farm", 10, 14, 0), ("weaver", 20, 20, 0),
        ("forester", 14, 25, 0), ("bakery", 16, 20, 0), ("tool_smith", 22, 23, 0), ("watchtower", 32, 27, 0),
        ("distillery", 19, 24, 0),
    ];

    private static readonly (int X0, int Y0, int X1, int Y1, RoadKind Kind)[] Roads =
    [
        (27, 10, 27, 25, RoadKind.Road), (28, 14, 37, 14, RoadKind.Road), (28, 18, 32, 18, RoadKind.Paved), (32, 15, 32, 25, RoadKind.Paved),
        (28, 22, 36, 22, RoadKind.Road), (33, 19, 37, 19, RoadKind.Road), (37, 15, 37, 19, RoadKind.Road),
        (12, 19, 26, 19, RoadKind.Road), (24, 19, 24, 19, RoadKind.Bridge), (25, 19, 25, 19, RoadKind.Bridge), (18, 20, 18, 26, RoadKind.Road),
        (19, 22, 22, 22, RoadKind.Road), (28, 25, 32, 26, RoadKind.Road), (39, 15, 41, 15, RoadKind.Quay),
    ];

    public static (GameSimulation Sim, int Player) Create(string mode)
    {
        if (mode.StartsWith("residences", StringComparison.Ordinal)) mode = ResidenceSheet(mode);
        var figures = mode == "figures";
        var herds = mode == "herds";
        var doorstep = mode == "doorstep";
        var workers = mode == "workers";
        var wildlife = mode == "wildlife" || mode.StartsWith("wildlife:", StringComparison.Ordinal);
        var cats = mode == "cats" || mode.StartsWith("cats:", StringComparison.Ordinal);
        var residents = mode == "residents" || mode.StartsWith("residents:", StringComparison.Ordinal);
        var legends = mode == "legends" || mode.StartsWith("legends:", StringComparison.Ordinal);
        var fire = mode == "fire";
        var paving = mode == "paving";
        var sheet = cats || residents || wildlife || fire || paving || figures || herds || doorstep || workers || mode.StartsWith("sheet", StringComparison.Ordinal);
        var ids = mode.Contains(':') ? mode[(mode.IndexOf(':') + 1)..].Split(',') : [];
        var ships = IsShips(mode) || mode == "impacts";
        var fishing = mode == "fishing" || mode.StartsWith("fishing:", StringComparison.Ordinal);
        var walls = mode == "walls";
        var harbour = mode == "harbour";
        var quays = mode == "quays";
        var coast = fishing || walls || harbour || quays || mode == "coast" || (ships && ids.Contains("harbour"));
        var mountain = mode == "mountain";
        var rivers = mode == "rivers";
        var peaks = mode == "peaks";
        var range = mode == "range";
        var regions = mode == "regions";
        var reefs = mode == "reefs";
        var rows = reefs ? ReefsMap() : legends ? LegendsMap() : ships && !coast ? SeaMap() : peaks ? PeaksMap() : range ? RangeMap() : wildlife ? WildMap() : sheet ? SheetMap() : coast ? CoastMap() : mountain ? MountainMap() : rivers ? RiversMap() : regions ? RegionsMap() : Island;
        var files = ContentLoader.ReadEmbeddedFiles();
        var map = files.Keys.First(k => k.Contains("archipelago_01", StringComparison.Ordinal));
        files[map.Replace("archipelago_01", "art_lab", StringComparison.Ordinal)] = regions ? RegionsJson(rows) : MapJson(rows, legends || sheet || peaks || range || mountain || ships, coast, mountain);
        var content = ContentLoader.LoadFromFiles(files);
        var config = MatchConfigs.QuickPlay();
        config.MapId = "art_lab";
        foreach (var slot in config.Slots.Skip(1)) slot.Kind = SlotKind.Closed;
        var sim = GameSimulation.CreateNew(content, config);
        var player = sim.State.Players.Keys.First();
        if (reefs) foreach (var ship in sim.State.Ships.Values) (ship.X, ship.Y) = (1.5, 9.5);
        else if (figures) FillFigures(sim, player);
        else if (herds) FillHerds(sim, player);
        else if (doorstep) FillDoorstep(sim, player);
        else if (workers) FillWorkers(sim, player);
        else if (wildlife) FillWildlife(sim, player);
        else if (residents) FillResidents(sim, player);
        else if (cats) FillCats(sim, player, ids.Length > 0 ? float.Parse(ids[0], System.Globalization.CultureInfo.InvariantCulture) : 3f);
        else if (fire) FillFire(sim, player);
        else if (paving) FillPaving(sim, player);
        else if (sheet) FillSheet(sim, player, ids);
        else if (fishing) FillFishing(sim, player);
        else if (walls) FillWalls(sim, player);
        else if (harbour) FillHarbour(sim, player);
        else if (quays) FillQuays(sim, player);
        else if (coast) FillCoast(sim, player);
        else if (mountain) FillMountain(sim, player);
        else if (range) FillRange(sim, player);
        else if (rivers) FillRivers(sim, player);
        else if (regions) FillRegions(sim, player);
        else if (!peaks && !ships && !legends) FillIsland(sim, player);
        if (ships) FillShips(sim, player, ids);
        sim.State.Speed = 0; // a still life: nothing produces, burns or moves
        sim.Grid.Rebuild();
        if (workers || wildlife) SetHunters(sim, wildlife && ids.Length > 0 ? float.Parse(ids[0], System.Globalization.CultureInfo.InvariantCulture) : null);
        if (coast)
        {
            var k = 0;
            // Fishers ashore, on the way, at sea and coming home (DD-151).
            // "fishing:<seconds>" shows all huts at the same moment of the same cycle, for a series of pictures.
            float[] moments = fishing && ids.Length > 0 ? [float.Parse(ids[0], System.Globalization.CultureInfo.InvariantCulture)] : fishing ? [4f, 22f, 35f, 48f, 60f, 70f, 76f] : [35f, 79.4f, 22f, 60f, 48f, 9f];
            foreach (var b in sim.State.Buildings.Values)
                if (Simulation.Systems.FishingTrips.IsFisher(sim.Content.GetBuilding(b.DefId))) b.ProductionTicks = SimTime.SecondsToTicks(moments[k++ % moments.Length]);
            if (moments.Length == 1) sim.State.Tick = 1000 + SimTime.SecondsToTicks(moments[0]);
        }
        if (herds)
            foreach (var b in sim.State.Buildings.Values)
            {
                b.Efficiency = Simulation.Systems.ProductionRules.ComputeEfficiency(sim, sim.Content.GetBuilding(b.DefId), b);
                GD.Print($"ART LAB: {b.DefId} at {b.Origin.X},{b.Origin.Y} turned {b.Rotation}: {b.Efficiency:0.00}");
            }
        return (sim, player);
    }

    private static BuildingState Put(GameSimulation sim, int player, string id, int x, int y, int rotation)
    {
        var b = new BuildingState { Id = sim.State.AllocateEntityId(), DefId = id, OwnerId = player, Origin = new TilePos(x, y), Rotation = rotation, Status = ProductionStatus.Producing };
        var def = sim.Content.GetBuilding(id);
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
        for (var ty = y; ty < y + h; ty++)
        for (var tx = x; tx < x + w; tx++)
            if (sim.Map.GetTerrain(tx, ty) == TerrainType.Forest) sim.State.ClearedForestTiles.Add(sim.Map.Index(tx, ty));
        sim.State.Buildings[b.Id] = b;
        return b;
    }

    private static void FillIsland(GameSimulation sim, int player)
    {
        foreach (var (id, x, y, r) in Town) Put(sim, player, id, x, y, r);
        foreach (var (x0, y0, x1, y1, kind) in Roads)
        for (var y = y0; y <= y1; y++)
        for (var x = x0; x <= x1; x++)
        {
            var i = sim.Map.Index(x, y);
            var river = sim.Map.GetTerrain(i) == TerrainType.River;
            if (sim.State.Buildings.Values.Any(b => Covers(sim, b, x, y)) || (river && kind != RoadKind.Bridge)) continue;
            sim.State.Roads[i] = new RoadState { Tile = new TilePos(x, y), OwnerId = player, Kind = river ? RoadKind.Bridge : kind == RoadKind.Bridge ? RoadKind.Road : kind };
        }
        // Grain in several growth stages around the farm.
        for (var y = 18; y <= 24; y++)
        for (var x = 9; x <= 13; x++)
        {
            var i = sim.Map.Index(x, y);
            if (sim.State.Roads.ContainsKey(i) || sim.State.Buildings.Values.Any(b => Covers(sim, b, x, y))) continue;
            sim.State.Vegetation[i] = new VegetationState { Tile = new TilePos(x, y), Kind = VegetationKind.Field, Crop = "grain", ReadyTick = y >= 22 ? 0 : (22 - y) * 700 };
        }
        var ship = sim.State.Ships.Values.First();
        (ship.X, ship.Y, ship.Rotation) = (44.5, 20.5, 2.2);
        sim.SpawnLabShip(player, "large_warship", 41.5, 29.5, 5.6);
    }

    private static bool Covers(GameSimulation sim, BuildingState b, int x, int y)
    {
        var def = sim.Content.GetBuilding(b.DefId);
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        return x >= b.Origin.X && y >= b.Origin.Y && x < b.Origin.X + w && y < b.Origin.Y + h;
    }

    private static ShipState SpawnLabShip(this GameSimulation sim, int player, string defId, double x, double y, double rotation)
    {
        var template = sim.State.Ships.Values.First();
        var ship = new ShipState { Id = sim.State.AllocateEntityId(), DefId = sim.Content.FindShip(defId) is null ? template.DefId : defId, OwnerId = player, Name = "Lab", X = x, Y = y, Rotation = rotation, Health = 100 };
        foreach (var _ in template.Cargo) ship.Cargo.Add(new CargoSlot());
        sim.State.Ships[ship.Id] = ship;
        return ship;
    }

    // ---------------------------------------------------------------- coast

    private const int CoastSize = 48;

    /// <summary>Square island with cut corners. Land beside the sea is coast, exactly one tile deep like on generated maps.</summary>
    private static string[] CoastMap()
    {
        static bool Land(int x, int y)
        {
            var (dx, dy) = (Math.Abs(x - 19.5), Math.Abs(y - 19.5));
            return (dx <= 13.5 && dy <= 13.5 && dx + dy <= 21) || (x is >= 41 and <= 45 && y is >= 36 and <= 40);
        }
        static bool Near(int x, int y, int reach, bool land)
        {
            for (var dy = -reach; dy <= reach; dy++)
            for (var dx = -reach; dx <= reach; dx++)
                if (Land(x + dx, y + dy) == land) return true;
            return false;
        }
        var rows = new string[CoastSize];
        for (var y = 0; y < CoastSize; y++)
        {
            var row = new StringBuilder();
            for (var x = 0; x < CoastSize; x++)
                row.Append(!Land(x, y) ? Near(x, y, 2, true) ? ':' : '~'
                    : x is >= 28 and <= 30 && y is >= 20 and <= 24 ? 'l'
                    : x is >= 14 and <= 17 && y is >= 21 and <= 25 ? 'r'
                    : (x == 27 && y > 23) || (y == 23 && x is >= 18 and <= 27) ? 'w'
                    : Near(x, y, 1, false) ? '.' : 'g');
            rows[y] = row.ToString();
        }
        return rows;
    }

    private static readonly (string Id, int X, int Y, int R)[] Waterfront =
    [
        ("trading_post", 13, 31, 0), ("fishermans_hut", 17, 33, 0), ("pirate_trading_post", 19, 31, 0), ("native_fisher", 23, 33, 0),
        ("trading_post", 6, 13, 1), ("fishermans_hut", 6, 17, 1), ("small_shipyard", 6, 19, 1), ("harbour_office", 6, 24, 1),
        ("trading_post", 13, 6, 2), ("fishermans_hut", 17, 6, 2), ("large_shipyard", 19, 6, 2), ("pirate_fisher", 24, 6, 2),
        ("trading_post", 31, 13, 3), ("fishermans_hut", 33, 17, 3), ("small_shipyard", 31, 19, 3), ("harbour_office", 32, 24, 3),
        ("water_mill", 20, 22, 0), ("settler_residence", 29, 29, 0), ("watchtower", 25, 31, 0), ("settler_residence", 10, 29, 0),
    ];

    private static void FillCoast(GameSimulation sim, int player)
    {
        foreach (var (id, x, y, r) in Waterfront) Put(sim, player, id, x, y, r);
        // Roads behind the harbours, each side with quays down the bank.
        for (var i = 11; i <= 28; i++)
            foreach (var (x, y) in new[] { (i, 30), (9, i), (i, 10), (30, i) })
                if (sim.Map.GetTerrain(x, y) == TerrainType.Grass) Road(x, y, RoadKind.Road);
        foreach (var (x, y) in new[] { (18, 31), (18, 32), (7, 18), (8, 18), (18, 7), (18, 8), (18, 9), (31, 18), (32, 18) }) Road(x, y, RoadKind.Road);
        foreach (var (x, y) in new[] { (18, 33), (6, 18), (18, 6), (33, 18) }) Road(x, y, RoadKind.Quay);
        // Mixed approaches and a double-width road through all three plaza finishes.
        Road(18, 32, RoadKind.Paved);
        Road(32, 18, RoadKind.Plaza2);
        Road(18, 7, RoadKind.Plaza3);
        RoadKind[] finishes = [RoadKind.Road, RoadKind.Paved, RoadKind.Plaza1, RoadKind.Plaza2, RoadKind.Plaza3];
        for (var i = 0; i < finishes.Length; i++)
        {
            Road(12 + i, 10, finishes[i]);
            Road(12 + i, 11, finishes[finishes.Length - 1 - i]);
        }
        Road(27, 30, RoadKind.Bridge);
        for (var x = 26; x <= 28; x++) Road(x, 29, RoadTypes.KindOn(sim.Map.GetTerrain(x, 29), RoadKind.Paved));
        // One bridge of every kind, across both river directions (DD-093).
        foreach (var (x, y, kind) in new[] { (27, 26, RoadKind.Paved), (27, 28, RoadKind.Plaza2), (24, 23, RoadKind.Road), (22, 23, RoadKind.Paved), (19, 23, RoadKind.Plaza1) })
            for (var d = -1; d <= 1; d++)
            {
                var (tx, ty) = x == 27 ? (x + d, y) : (x, y + d);
                Road(tx, ty, RoadTypes.KindOn(sim.Map.GetTerrain(tx, ty), kind));
            }
        var ship = sim.State.Ships.Values.First();
        (ship.X, ship.Y, ship.Rotation) = (15.5, 36.5, 0.2);
        sim.SpawnLabShip(player, "large_trading_ship", 36.5, 15.5, 1.7);

        void Road(int x, int y, RoadKind kind)
        {
            if (sim.State.Buildings.Values.Any(b => Covers(sim, b, x, y))) return;
            sim.State.Roads[sim.Map.Index(x, y)] = new RoadState { Tile = new TilePos(x, y), OwnerId = player, Kind = kind };
        }
    }

    /// <summary>DD-158: a town wall that runs along the edge of the island on all four sides, with towers and gates in it, on the shore,
    /// inland, across the river and beside houses for the proportions.</summary>
    private static void FillWalls(GameSimulation sim, int player)
    {
        foreach (var (id, x, y, r) in new[]
        {
            ("trading_post", 13, 31, 0), ("fishermans_hut", 24, 33, 0),
            // On the shore: tower in the middle of the run, at its ends, gates between them.
            ("watchtower", 18, 32, 0), ("city_gate", 20, 32, 0), ("watchtower", 32, 15, 0), ("gate", 33, 19, 0), ("watchtower", 32, 22, 0),
            ("watchtower", 6, 15, 0), ("wooden_gate", 6, 22, 0), ("watchtower", 15, 6, 0), ("city_gate", 20, 6, 0),
            // Inland: tower at a corner, in a run and at a junction.
            ("watchtower", 11, 13, 0), ("watchtower", 17, 12, 0), ("gate", 21, 13, 0), ("watchtower", 24, 13, 0),
            ("settler_residence", 13, 9, 0), ("citizen_residence", 16, 9, 0), ("merchant_residence", 19, 9, 0), ("pioneer_residence", 22, 9, 0),
            ("settler_residence", 13, 15, 0), ("citizen_residence", 16, 15, 0), ("aristocrat_residence", 19, 15, 0), ("castle", 26, 15, 0),
            // DD-161: across a road that runs along the other axis.
            ("city_gate", 9, 21, 1), ("wall", 9, 20, 0), ("wall", 10, 24, 0), ("gate", 25, 19, 0),
            ("settler_residence", 19, 29, 0), ("citizen_residence", 22, 29, 0), ("settler_residence", 29, 15, 1), ("merchant_residence", 29, 11, 1),
        }) Put(sim, player, id, x, y, r);
        for (var i = 6; i <= 33; i++)
        {
            Piece("wall", i, 33);
            Piece("wall", 33, i);
            Piece(i > 18 ? "palisade" : "wall", 6, i);
            Piece("wall", i, 6);
            if (i is >= 12 and <= 25) Piece("wall", i, 13);
            if (i is >= 14 and <= 19) Piece("wall", 11, i);
            if (i is >= 24 and <= 28) Piece("wall", 26, i); // bank of the river
        }
        // DD-161: roads of every kind through the gates, from shore to shore.
        for (var i = 6; i <= 33; i++)
        {
            Road(21, i, i < 14 ? RoadKind.Paved : i < 24 ? RoadKind.Road : RoadKind.Plaza1);
            Road(i, 22, i < 12 ? RoadKind.Road : RoadKind.Paved);
            if (i > 21) Road(i, 19, i < 29 ? RoadKind.Plaza2 : RoadKind.Road);
        }
        foreach (var b in sim.State.Buildings.Values)
            if (b.DefId == "gate" && b.Origin.X == 25) b.GateClosed = true;
        var ship = sim.State.Ships.Values.First();
        (ship.X, ship.Y, ship.Rotation) = (14.5, 36.5, 0.2);

        void Road(int x, int y, RoadKind kind)
        {
            var over = sim.State.Buildings.Values.FirstOrDefault(b => Covers(sim, b, x, y));
            if (over is not null && !(sim.Content.GetBuilding(over.DefId) is { Gate: true } def
                && Footprint.IsPassage(over.Origin, def.Footprint.Width, def.Footprint.Height, over.Rotation, new TilePos(x, y)))) return;
            var terrain = sim.Map.GetTerrain(x, y);
            if (!TerrainInfo.IsBuildable(terrain) && !TerrainInfo.IsRiver(terrain)) return;
            sim.State.Roads[sim.Map.Index(x, y)] = new RoadState { Tile = new TilePos(x, y), OwnerId = player, Kind = terrain == TerrainType.Beach ? RoadKind.Quay : RoadTypes.KindOn(terrain, kind) };
        }

        void Piece(string id, int x, int y)
        {
            if (TerrainInfo.IsBuildable(sim.Map.GetTerrain(x, y)) && !sim.State.Buildings.Values.Any(b => Covers(sim, b, x, y))) Put(sim, player, id, x, y, 0);
        }
    }

    /// <summary>DD-159: every waterfront building between walls, gates, towers and palisades on the south and east coast, breaches inland
    /// and at the shore on the west coast.</summary>
    private static void FillHarbour(GameSimulation sim, int player)
    {
        foreach (var (id, x, y, r) in new[]
        {
            ("wall", 12, 33, 0), ("trading_post", 13, 31, 0), ("wall", 16, 33, 0), ("fishermans_hut", 17, 33, 0), ("wall", 18, 33, 0),
            ("gate", 19, 33, 0), ("fishermans_hut", 20, 33, 0), ("fishermans_hut", 21, 33, 0), ("watchtower", 22, 32, 0), ("small_shipyard", 24, 31, 0), ("wall", 27, 33, 0),
            ("large_shipyard", 30, 12, 3), ("wall", 33, 16, 0), ("harbour_office", 32, 17, 3), ("wall", 33, 19, 0), ("fishermans_hut", 33, 20, 3),
            ("palisade", 33, 21, 0), ("fishermans_hut", 33, 22, 3), ("wooden_gate", 33, 23, 0), ("palisade", 33, 24, 0), ("trading_post", 31, 25, 3),
            ("settler_residence", 14, 27, 0), ("citizen_residence", 17, 27, 0), ("settler_residence", 20, 27, 0),
        }) Put(sim, player, id, x, y, r);
        for (var y = 12; y <= 27; y++)
        {
            var id = y < 20 ? "wall" : "palisade";
            Put(sim, player, id, 6, y, 0).IsRuin = y is 14 or 16 or 17 or 23 or 25 or 26;
            Put(sim, player, y == 15 ? "gate" : y == 24 ? "wooden_gate" : id, 11, y, 0).IsRuin = y is 15 or 17 or 18 or 22 or 24;
        }
        Put(sim, player, "city_gate", 14, 14, 0).IsRuin = true;
        Put(sim, player, "city_gate", 14, 17, 0).GateClosed = true;
    }

    /// <summary>Quay roads between all buildings of the waterfront, walls, gates and towers, with roads that lead inland.</summary>
    private static void FillQuays(GameSimulation sim, int player)
    {
        foreach (var (id, x, y, r) in new[]
        {
            ("trading_post", 13, 31, 0), ("fishermans_hut", 17, 33, 0), ("wall", 19, 33, 0), ("gate", 21, 33, 0), ("watchtower", 23, 32, 0), ("palisade", 26, 33, 0),
            ("small_shipyard", 31, 13, 3), ("harbour_office", 32, 17, 3), ("large_shipyard", 30, 20, 3), ("fishermans_hut", 33, 25, 3), ("wooden_gate", 33, 26, 0),
            ("pirate_fisher", 6, 14, 1), ("native_fisher", 6, 16, 1), ("fishermans_hut", 6, 18, 1), ("fishermans_hut", 6, 19, 1), ("trading_post", 6, 22, 1),
        }) Put(sim, player, id, x, y, r);
        for (var i = 12; i <= 27; i++)
        {
            Road(i, 33, RoadKind.Quay);
            Road(33, i, RoadKind.Quay);
            Road(6, i, RoadKind.Quay);
        }
        foreach (var (x, y) in new[] { (16, 32), (18, 32), (20, 32), (22, 32), (25, 32), (32, 16), (32, 19), (32, 24), (7, 17), (7, 20) }) Road(x, y, x % 4 == 0 ? RoadKind.Paved : RoadKind.Road);

        void Road(int x, int y, RoadKind kind)
        {
            if (!sim.State.Buildings.Values.Any(b => Covers(sim, b, x, y)))
                sim.State.Roads[sim.Map.Index(x, y)] = new RoadState { Tile = new TilePos(x, y), OwnerId = player, Kind = kind };
        }
    }

    /// <summary>Huts of all factions on the four sides of the coast island, a few of them stopped: their boats wait at the landing.</summary>
    private static void FillFishing(GameSimulation sim, int player)
    {
        string[] huts = ["fishermans_hut", "pirate_fisher", "native_fisher"];
        for (var i = 0; i < 6; i++)
        {
            var along = 13 + 3 * i;
            Put(sim, player, huts[i % 3], along, 33, 0);
            Put(sim, player, huts[(i + 1) % 3], 6, along, 1);
            Put(sim, player, huts[(i + 2) % 3], along, 6, 2);
            Put(sim, player, huts[i % 3], 33, along, 3).Status = i == 3 ? ProductionStatus.OutputFull : ProductionStatus.Producing;
        }
    }

    // ---------------------------------------------------------------- mountain

    /// <summary>A large, a medium and a small mountain with the straight faces of generated maps (DD-090), and a reef.</summary>
    private static readonly (int X, int Y, string[] Rows)[] Massifs =
    [
        (8, 8, ["   rrrrr", "   rrrrr", " rrrrrrrrr", " rrrrrrrrr", "rrrrrrrrrrr", "rrrrrrrrrrr", "rrrrrrrrrrr", "rrrrrrrrrr", "  rrrrrrrr", "  rrrrrr", "  rrrrrr"]),
        (25, 9, ["  rrrr", "  rrrr", "rrrrrrr", "rrrrrrr", "rrrrrrr", " rrrrr", " rrrrr"]),
        (27, 22, [" rrrr", " rrrr", "rrrrr", "rrrrr", "rrr", "rrr"]),
        (44, 40, ["rr", "rrr"]),
    ];

    private static string[] MountainMap()
    {
        const int size = 50;
        var rows = new char[size][];
        for (var y = 0; y < size; y++)
        {
            rows[y] = new char[size];
            for (var x = 0; x < size; x++)
            {
                var edge = Math.Min(Math.Min(x, y), 38 - Math.Max(x, y));
                rows[y][x] = edge < 1 ? '~' : edge < 3 ? ':' : edge < 4 ? '.' : 'g';
            }
        }
        foreach (var (x0, y0, massif) in Massifs)
            for (var y = 0; y < massif.Length; y++)
            for (var x = 0; x < massif[y].Length; x++)
                if (massif[y][x] == 'r') rows[y0 + y][x0 + x] = 'r';
        return rows.Select(r => new string(r)).ToArray();
    }

    /// <summary>One patch per member of the mountain family, two rows on the screen (DD-097), with outlines like the ones of generated maps.</summary>
    private static readonly (World.MountainKind Kind, int Right, int Down, string[] Tiles)[] Family =
    [
        (World.MountainKind.Small, -13, -7, [" rrr", " rrrr", "rrrrr", "rrrrr", "rrr"]),
        (World.MountainKind.Double, 0, -7, ["  rrrr", "  rrrr", "rrrrrr", "rrrrrr", "rrrrrr", "rrrrr", "rrrrr", " rrrr", " rrrr"]),
        (World.MountainKind.Ridge, 13, -7, ["  rrr", "  rrr", "rrrrr", "rrrrr", "rrrrrr", "rrrrrr", "rrrrrr", " rrrrr", " rrrrr", " rrr", " rrr"]),
        (World.MountainKind.Tall, -13, 7, ["  rrrr", "  rrrr", "rrrrrrr", "rrrrrrr", "rrrrrrrr", "rrrrrrrr", "rrrrrrrr", " rrrrr", " rrrrr"]),
        (World.MountainKind.Forest, 0, 7, ["  rrrr", "  rrrr", "rrrrrr", "rrrrrr", "rrrrrrr", "rrrrrrr", " rrrrr", " rrrrr"]),
        (World.MountainKind.Snowy, 13, 7, ["   rrrrr", "   rrrrr", "rrrrrrrr", "rrrrrrrrrr", "rrrrrrrrrr", "rrrrrrrrrr", " rrrrrrrr", " rrrrrrrr", "  rrrr", "  rrrr"]),
    ];

    private static string[] PeaksMap()
    {
        var rows = SheetMap().Select(r => r.ToCharArray()).ToArray();
        var starts = new Dictionary<Vector2I, World.MountainKind>();
        foreach (var (kind, right, down, tiles) in Family)
        {
            var (w, h) = (tiles.Max(t => t.Length), tiles.Length);
            var (x0, y0) = (SheetSize / 2 + (int)((right + down) * 0.707f) - w / 2, SheetSize / 2 + (int)((down - right) * 0.707f) - h / 2);
            for (var y = 0; y < h; y++)
            for (var x = 0; x < tiles[y].Length; x++)
                if (tiles[y][x] == 'r') rows[y0 + y][x0 + x] = 'r';
            starts[new Vector2I(x0 + tiles[0].IndexOf('r'), y0)] = kind;
            if (kind != World.MountainKind.Forest) continue;
            for (var y = y0 - 2; y < y0 + h + 1; y++)
            for (var x = x0 - 2; x < x0 + w + 1; x++)
                if (rows[y][x] == 'g') rows[y][x] = 'f';
        }
        World.MountainField.LabKind = first => starts.TryGetValue(first, out var kind) ? kind : null;
        return rows.Select(r => new string(r)).ToArray();
    }

    /// <summary>Outlines of reefs on the maps: the one of generated maps in its four directions, and smaller ones of the fixed map.</summary>
    private static readonly string[][] ReefOutlines = [["rrr", " rr"], [" r", "rr", "rr"], ["rr", "rrr"], ["rr", "rr", "r"], ["rr", "rr"], ["rr"]];

    private static string[] ReefsMap()
    {
        var rows = SeaMap().Select(r => r.ToCharArray()).ToArray();
        for (var row = 0; row < 4; row++)
        for (var column = 0; column < 7; column++)
        {
            var tiles = ReefOutlines[(row * 7 + column) % ReefOutlines.Length];
            var (right, down) = (6.5f * (column - 3), 7.5f * (row - 1.5f));
            var (x0, y0) = (SheetSize / 2 + (int)((right + down) * 0.707f), SheetSize / 2 + (int)((down - right) * 0.707f));
            for (var y = -2; y < tiles.Length + 2; y++)
            for (var x = -2; x < 5; x++)
                if (rows[y0 + y][x0 + x] == '~') rows[y0 + y][x0 + x] = ':';
            for (var y = 0; y < tiles.Length; y++)
            for (var x = 0; x < tiles[y].Length; x++)
                if (tiles[y][x] == 'r') rows[y0 + y][x0 + x] = 'r';
        }
        rows[30][30] = '~';
        return rows.Select(r => new string(r)).ToArray();
    }

    private static readonly (string Id, int X, int Y, int R)[] Sites =
    [
        ("iron_mine", 10, 18, 0), ("gold_mine", 12, 18, 0), ("quarry", 14, 18, 0), ("quarry", 18, 12, 3), ("iron_mine", 8, 13, 1), ("gold_mine", 12, 8, 2),
        ("quarry", 27, 15, 0), ("iron_mine", 31, 11, 3), ("gold_mine", 25, 11, 1), ("iron_mine", 27, 27, 0), ("quarry", 31, 24, 3),
        ("settler_residence", 19, 20, 0), ("settler_residence", 22, 20, 0), ("stonemason", 14, 21, 0),
    ];

    private static void FillMountain(GameSimulation sim, int player)
    {
        var moment = 0;
        foreach (var (id, x, y, r) in Sites)
        {
            var b = Put(sim, player, id, x, y, r);
            // The miners are at work, each at another moment of the stroke.
            if (sim.Content.GetBuilding(id).Mining is { } mining) b.ProductionTicks = SimTime.SecondsToTicks(mining.WalkSeconds) + 5 + 8 * moment++;
        }
        for (var i = 7; i <= 24; i++)
            foreach (var (x, y) in new[] { (i, 19), (20, i) })
                if (sim.Map.GetTerrain(x, y) == TerrainType.Grass && !sim.State.Buildings.Values.Any(b => Covers(sim, b, x, y)))
                    sim.State.Roads[sim.Map.Index(x, y)] = new RoadState { Tile = new TilePos(x, y), OwnerId = player, Kind = RoadKind.Road };
    }

    // ---------------------------------------------------------------- range

    /// <summary>One island for compositions (DD-097): a lone small peak on the meadow, a group of small ones, a large range beside a town, a mountain
    /// in the forest and one with a spring at a lake.</summary>
    private static string[] RangeMap()
    {
        const int size = 62;
        var rows = new char[size][];
        for (var y = 0; y < size; y++)
        {
            rows[y] = new char[size];
            for (var x = 0; x < size; x++)
            {
                var out2 = Math.Sqrt((x - 30.5) * (x - 30.5) + (y - 30.5) * (y - 30.5)) + 1.6 * Math.Sin(x * 0.45) + 1.4 * Math.Cos(y * 0.38);
                rows[y][x] = out2 > 30.5 ? '~' : out2 > 27.5 ? ':' : out2 > 26.2 ? '.' : x < 27 && y < 30 && x + y < 44 ? 'f' : 'g';
            }
        }
        foreach (var (x0, y0, massif) in ((int, int, string[])[])
        [
            (12, 13, [" rrrrr", "rrrrrr", "rrrrrrr", "rrrrrrr", " rrrrrr", " rrrr"]),
            (30, 9, ["   rrrrrr", "  rrrrrrrr", "rrrrrrrrrr", "rrrrrrrrrr", "rrrrrrrrrrr", "  rrrrrrrrr", "  rrrrrrr", "   rrrrr", "   rrrrr"]),
            (45, 25, ["rrrr", "rrrrr", "rrrrr", " rrrr"]), (50, 32, ["rrr", "rrrr", "rrrr", " rrr"]), (43, 33, ["rrrr", "rrrr", "rrrr"]),
            (13, 38, ["  rrrr", "rrrrrr", "rrrrrr", "rrrrr", "rrrrr", "  rrr"]), (32, 46, ["rrrr", "rrrrr", "rrrrr", "rrrrr", " rrr"]),
        ])
            for (var y = 0; y < massif.Length; y++)
            for (var x = 0; x < massif[y].Length; x++)
                if (massif[y][x] == 'r') rows[y0 + y][x0 + x] = 'r';
        for (var y = 40; y < 46; y++)
        for (var x = 21; x < 27; x++) rows[y][x] = 'l';
        for (var y = 46; rows[y][24] is 'g' or '.'; y++) rows[y][24] = 'w';
        return rows.Select(r => new string(r)).ToArray();
    }

    private static void FillRange(GameSimulation sim, int player)
    {
        foreach (var (id, x, y, r) in ((string, int, int, int)[])[("quarry", 34, 17, 0), ("church", 29, 21, 0), ("settler_residence", 34, 20, 0), ("settler_residence", 37, 20, 0),
            ("citizen_residence", 34, 23, 0), ("merchant_residence", 37, 23, 0), ("stonemason", 40, 20, 0), ("tavern", 30, 26, 0), ("settler_residence", 34, 27, 1), ("windmill", 38, 28, 0)])
            Put(sim, player, id, x, y, r);
        for (var i = 27; i <= 42; i++)
            foreach (var (x, y) in new[] { (i, 19), (i, 25), (33, i) })
                if (sim.Map.GetTerrain(x, y) == TerrainType.Grass && y is >= 19 and <= 32 && !sim.State.Buildings.Values.Any(b => Covers(sim, b, x, y)))
                    sim.State.Roads[sim.Map.Index(x, y)] = new RoadState { Tile = new TilePos(x, y), OwnerId = player, Kind = RoadKind.Road };
    }

    // ---------------------------------------------------------------- sheet

    private const int SheetSize = 76;

    private static string[] SheetMap()
    {
        var rows = new string[SheetSize];
        for (var y = 0; y < SheetSize; y++)
        {
            var row = new StringBuilder();
            for (var x = 0; x < SheetSize; x++)
            {
                var edge = Math.Min(Math.Min(x, y), Math.Min(SheetSize - 1 - x, SheetSize - 1 - y));
                row.Append(edge < 3 ? '~' : edge < 5 ? ':' : edge < 7 ? '.' : 'g');
            }
            rows[y] = row.ToString();
        }
        return rows;
    }

    /// <summary>Units in four directions, then wagons with different goods and market carts around the middle of the sheet.</summary>
    private static void FillFigures(GameSimulation sim, int player)
    {
        const double middle = SheetSize / 2d;
        (double X, double Y) At(double right, double down) => (middle + (right + down) * 0.707, middle + (down - right) * 0.707);
        var column = 0;
        foreach (var unit in sim.Content.Units.Append(sim.Content.FindUnit("native_warrior")).OfType<UnitDefinition>())
        {
            for (var turn = 0; turn < 4; turn++)
            {
                var (x, y) = At(-3.2 + column * 1.6, -2.6 + turn * 0.9);
                var id = sim.State.AllocateEntityId();
                sim.State.Units[id] = new UnitState { Id = id, DefId = unit.Id, OwnerId = player, X = x, Y = y, Rotation = turn * 90 + 45, Health = 100 };
            }
            column++;
        }
        var station = Put(sim, player, "fire_station", (int)middle + 3, (int)middle - 7, 0);
        station.FireCartPath = [new TilePos((int)middle + 3, (int)middle - 4), new TilePos((int)middle + 5, (int)middle - 4)];
        station.FireCartTicks = 10;
        string?[] goods = [null, "wood", "wool", "spices", "tools", "grain"];
        for (var i = 0; i < goods.Length; i++)
        {
            var (x, y) = At(-3.6 + i * 1.4, 1.6);
            var id = sim.State.AllocateEntityId();
            sim.State.Carts[id] = new CartState { Id = id, OwnerId = player, Activity = CartActivity.ToSource, X = x, Y = y, CargoResource = goods[i], CargoAmount = goods[i] is null ? 0 : 5 };
        }
        for (var i = 0; i < 4; i++)
        {
            var (x, y) = At(-2.6 + i * 1.7, 2.8);
            var id = sim.State.AllocateEntityId();
            sim.State.MarketCarts[id] = new MarketCartState { Id = id, OwnerId = player, X = x, Y = y, Rotation = i * 90 };
        }
    }

    /// <summary>DD-129: burning houses with a fire cart at work on each side, at different moments.</summary>
    private static void FillFire(GameSimulation sim, int player)
    {
        const int middle = SheetSize / 2;
        (string Id, int X, int Y, int RoadX, int RoadY)[] fires =
        [
            ("pioneer_residence", middle - 4, middle - 1, middle - 3, middle + 1), ("citizen_residence", middle, middle - 4, middle + 2, middle - 3),
            ("merchant_residence", middle + 3, middle + 1, middle + 2, middle + 2), ("weaver", middle - 1, middle + 4, middle, middle + 3),
        ];
        for (var i = 0; i < fires.Length; i++)
        {
            var (id, x, y, roadX, roadY) = fires[i];
            var house = Put(sim, player, id, x, y, 0);
            house.FireTicks = 400;
            var station = Put(sim, player, "fire_station", middle - 10 + i * 3, middle - 9, 0);
            station.FireCartTargetId = house.Id;
            station.FireCartPath = [new TilePos(roadX, roadY)];
            station.FireCartTicks = 1;
            station.FireCartWorkTicks = 30 + i * 9;
        }
    }

    /// <summary>DD-124: one row per trade in two columns, from left to right further in its work. Each worker stands on a tile in front
    /// of its building.</summary>
    private static void FillWorkers(GameSimulation sim, int player)
    {
        const int middle = SheetSize / 2;
        (string Id, bool Planting)[] trades =
        [
            ("forester", false), ("forester", true), ("grain_farm", false), ("sugarcane_plantation", false), ("tobacco_plantation", false), ("cotton_plantation", false),
            ("spice_plantation", false), ("vineyard", false), ("cocoa_plantation", false), ("stonemason", false),
        ];
        float[] moments = [0.18f, 0.27f, 0.60f, 0.93f];
        foreach (var tile in Falls)
            sim.State.Vegetation[sim.Map.Index(tile)] = new VegetationState { Tile = tile, Kind = VegetationKind.Tree, ReadyTick = SimTime.SecondsToTicks(sim.Content.Balance.TreeGrowthSeconds) };
        // Hunters below, two with a musket and one with a bow: aiming, shooting, on the way home.
        for (var i = 0; i < 6; i++)
        {
            var b = Put(sim, player, i < 3 ? "hunting_lodge" : "native_hunting_hut", middle + i * 5 + 8, middle + 24 - i * 5, 0);
            foreach (var (dx, dy) in new[] { (2, 0), (2, 1), (1, 2), (2, 2), (0, 2) })
            {
                var tile = b.Origin.Offset(dx, dy + 1);
                sim.State.Vegetation[sim.Map.Index(tile)] = new VegetationState { Tile = tile, Kind = VegetationKind.Tree, ReadyTick = 0 };
            }
        }
        for (var i = 0; i < trades.Length; i++)
        {
            var (id, planting) = trades[i];
            var def = sim.Content.GetBuilding(id);
            var (right, down) = (i % 2 * 16 - 8, i / 2 * 5 - 10);
            GD.Print($"ART LAB: {id}{(planting ? " planting" : "")} at {middle + right + down},{middle + down - right}");
            for (var k = 0; k < moments.Length; k++)
            {
                var across = right + k * 3 - 4;
                var tile = new TilePos(middle + across + down, middle + down - across);
                var b = Put(sim, player, id, tile.X - 2, tile.Y - 2, 0);
                if (def.Harvest is { } harvest)
                {
                    b.HarvestPath = [tile];
                    b.HarvestPlanting = planting;
                    b.ProductionTicks = Simulation.Systems.HarvestRules.WalkTicks(b.HarvestPath) + (int)(moments[k] * Simulation.Systems.HarvestRules.WorkTicks(harvest));
                    if (planting) continue;
                    var tree = harvest.Target == HarvestTarget.Tree;
                    sim.State.Vegetation[sim.Map.Index(tile)] = new VegetationState { Tile = tile, Kind = tree ? VegetationKind.Tree : VegetationKind.Field, Crop = harvest.Crop, ReadyTick = 0 };
                }
                else
                {
                    b.QuarryId = b.Id;
                    b.QuarryPath = [tile];
                    b.QuarryTarget = tile.Offset(0, 1);
                    b.ProductionTicks = Simulation.Systems.QuarryRules.WalkTicks(b.QuarryPath) + 40 + k * 3;
                }
            }
        }
    }

    /// <summary>Woods around a meadow (DD-163).</summary>
    private static string[] WildMap()
    {
        var rows = SheetMap();
        for (var y = 0; y < SheetSize; y++)
        {
            var row = rows[y].ToCharArray();
            for (var x = 0; x < SheetSize; x++)
            {
                var (dx, dy) = (x - SheetSize / 2, y - SheetSize / 2);
                var wood = Math.Sin(x * 0.31 + 1.3) + Math.Sin(y * 0.27 + 0.4) + 0.6 * Math.Sin((x - y) * 0.45);
                if (row[x] == 'g' && dx * dx + dy * dy > 110 && wood > -0.3) row[x] = 'f';
            }
            rows[y] = new string(row);
        }
        return rows;
    }

    private static void FillWildlife(GameSimulation sim, int player)
    {
        Put(sim, player, "hunting_lodge", 28, 21, 0);
        Put(sim, player, "hunting_lodge", 41, 54, 0);
        Put(sim, player, "native_hunting_hut", 40, 27, 0);
    }

    /// <summary>All poses on the meadow, every row one coat. The hunters of the lab have an animal in front of them where a group is near,
    /// one group is about to run and one runs.</summary>
    public static void ShowWildlife(GameSimulation sim, World.WildlifeRenderer renderer)
    {
        (World.Species Species, int Coat)[] rows =
            [(World.Species.Deer, World.AnimalModels.Buck), (World.Species.Deer, World.AnimalModels.Hind), (World.Species.Deer, World.AnimalModels.Fawn), (World.Species.Boar, World.AnimalModels.Sow), (World.Species.Boar, World.AnimalModels.Piglet)];
        World.Pose[] poses = [World.Pose.Look, World.Pose.Graze, World.Pose.Lie, World.Pose.Walk, World.Pose.Walk, World.Pose.Walk, World.Pose.Look];
        for (var r = 0; r < rows.Length; r++)
        for (var i = 0; i < poses.Length; i++)
        {
            var (right, down) = ((i - 3) * 0.75f, (r - 2) * 0.85f);
            var young = rows[r].Coat == (rows[r].Species == World.Species.Deer ? World.AnimalModels.Fawn : World.AnimalModels.Piglet);
            var a = new World.Animal { Number = i, Coat = rows[r].Coat, Tint = Colors.White, Size = young ? 0.69f : 1.15f, Young = young, Pose = poses[i], Yaw = 2.0f, Gait = 1.2f + i * 1.9f };
            a.At = new Vector2(SheetSize / 2 + (right + down) * 0.8f, SheetSize / 2 + (down - right) * 0.8f);
            a.Ease(10f);
            if (i is 4 or 5) a.Gallop = 1f;
            if (i == 6) a.Fallen = 1f;
            renderer.Shown.Add((rows[r].Species, a));
        }
        renderer.Everywhere = true;
        void Run(float seconds) { for (var t = 0f; t < seconds; t += 0.05f) renderer.Advance(0.05f, sim.Grid.LayoutVersion); }
        Run(20f);
        var hunters = new List<(int Lodge, Vector2 Stand, float Worked)>();
        foreach (var b in sim.State.Buildings.Values)
            if (Simulation.Systems.HuntingTrips.Find(sim, b, b.Id + (int)(sim.State.Tick / 97)) is { } trip)
                hunters.Add((b.Id, new Vector2(trip.Path[^1].X + 0.5f, trip.Path[^1].Y + 0.5f), (float)(b.ProductionTicks - Simulation.Systems.HarvestRules.WalkTicks(trip.Path)) / Simulation.Core.SimConstants.TicksPerSecond));
        foreach (var (lodge, stand, _) in hunters) renderer.Stalk(lodge, stand);
        Run(12f);
        foreach (var (lodge, stand, worked) in hunters)
        {
            GD.Print($"ART LAB: hunter at {stand} after {worked:0.0} s aims at {renderer.Aim(lodge, stand)}");
            if (worked > 3.9f) renderer.Shoot(lodge, stand);
        }
        Run(0.35f);
        var calm = renderer.Groups.Where(g => g.State == World.WildGroup.Mood.Here && g.Quarry is null).ToList();
        if (calm.Count > 1) calm[1].Flee(calm[1].Home + new Vector2(2f, 2f));
        Run(0.7f);
        if (calm.Count > 0) calm[0].Alarm(calm[0].Home + new Vector2(3f, 0f));
        Run(0.25f);
        renderer.Everywhere = false;
        foreach (var g in renderer.Groups) GD.Print($"ART LAB: {g.Animals.Count} of {g.Size} {g.Species} {g.State} at {g.Home}");
    }

    /// <summary>Middle of a field of the lab: to the right on the screen and down.</summary>
    private static TilePos Plot(int right, int down) => new(SheetSize / 2 + right + down, SheetSize / 2 + down - right);

    private static string[] Crops(GameSimulation sim) => [.. sim.Content.Buildings.Where(d => d.Harvest?.Crop is not null).Select(d => d.Harvest!.Crop!).Distinct()];

    /// <summary>Every crop young and ripe for <see cref="ShowCats"/>, and a grain farm whose farmer walks up to a sleeping cat (DD-178).
    /// "cats:&lt;seconds&gt;" says how long he has been on his way.</summary>
    private static void FillCats(GameSimulation sim, int player, float seconds)
    {
        while (!World.FieldCats.HasCat(sim.State.AllocateEntityId() + 1)) { }
        var at = Plot(0, 8);
        var farm = Put(sim, player, "grain_farm", at.X, at.Y, 0);
        var def = sim.Content.GetBuilding(farm.DefId);
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, 0);
        void Field(TilePos p, string crop, long ready) => sim.State.Vegetation[sim.Map.Index(p)] = new VegetationState { Tile = p, Kind = VegetationKind.Field, Crop = crop, ReadyTick = ready };
        for (var y = -1; y <= h; y++)
        for (var x = -1; x <= w; x++)
            if (x < 0 || y < 0 || x == w || y == h) Field(farm.Origin.Offset(x, y), "grain", 0);
        sim.Grid.Rebuild();
        for (var slot = 1L; ; slot++)
        {
            if (World.FieldCats.MoodOf(sim.State.Match.Seed, farm.Id, slot) is not { Wet: false, Hour: > 9 and < 16 } mood || World.FieldCats.Find(sim, farm, slot, mood) is not { } trip) continue;
            var bed = sim.State.Vegetation.Values.Where(v => v.Kind == VegetationKind.Field).Select(v => v.Tile)
                .OrderBy(p => Math.Pow(p.X + 0.5 - trip.Bed.X, 2) + Math.Pow(p.Y + 0.5 - trip.Bed.Y, 2)).ToList();
            farm.HarvestPath = Simulation.Systems.HarvestRules.FindPath(sim, farm, bed.Skip(1).Select(sim.Map.Index).ToHashSet())!;
            farm.ProductionTicks = SimTime.SecondsToTicks(seconds);
            var asleep = (long)World.FieldCats.StartOf(farm.Id, slot);
            while (World.FieldCats.At(trip, asleep) is not { Sleep: >= 1 }) asleep++;
            sim.State.Tick = asleep + farm.ProductionTicks;
            GD.Print($"ART LAB: farm at {farm.Origin}, cat {World.FieldCats.LookOf(farm.Id) % 4} sleeps at {trip.Bed}");
            break;
        }
        var crops = Crops(sim);
        for (var i = 0; i < crops.Length; i++)
            for (var ripe = 0; ripe < 2; ripe++)
                Field(Plot(i * 2 - crops.Length + 1, 3 + ripe * 2), crops[i], ripe == 1 ? 0 : sim.State.Tick + SimTime.SecondsToTicks(0.6 * Simulation.Systems.SoilRules.GrowthSeconds(sim, sim.Map.Index(Plot(0, 3)), crops[i])));
    }

    /// <summary>All coats and poses, and on every crop one cat asleep at the edge and one walking between the rows.</summary>
    public static void ShowCats(World.FieldCatRenderer renderer)
    {
        void Show(Vector2 at, int coat, World.CatMoment now)
        {
            var a = new World.Animal { Number = coat, Coat = coat, Tint = Colors.White, Size = 1.23f };
            World.FieldCatRenderer.Pose(a, now with { X = at.X, Y = at.Y, Presence = 1 });
            renderer.Shown.Add(a);
        }
        for (var coat = 0; coat < World.AnimalModels.Coats(World.Species.Cat); coat++)
        for (var i = 0; i < 9; i++)
        {
            var (right, down) = ((i - 4) * 0.5f, (coat - 4) * 0.55f);
            var moment = new World.CatMoment(0, 0, i % 3 - 0.6, 1, i * 0.055, i is > 1 and < 5 ? 0.35 : 0, 2 + i, i switch { 6 => 0.5, 7 => 0.8, 8 => 1, _ => 0 }, i switch { 1 => 1, 5 => 0.5, _ => 0 });
            Show(new Vector2(SheetSize / 2 + 0.5f + right + down, SheetSize / 2 + 0.5f + down - right), coat, moment);
        }
        for (var i = 0; i < 2 * 7; i++)
        {
            var p = Plot(i / 2 * 2 - 7 + 1, 3 + i % 2 * 2);
            Show(new Vector2(p.X + 0.99f, p.Y + 0.5f), i / 2 % 4, new World.CatMoment(0, 0, 1.2, 1, 0, 0, i, 1, 0));
            Show(new Vector2(p.X + 0.3f, p.Y + 0.5f), (i / 2 + 1) % 4, new World.CatMoment(0, 0, Math.PI / 2, 1, 0.05, 0.35, i, 0, 0));
        }
    }

    private static void SetHunters(GameSimulation sim, float? moment)
    {
        // "wildlife:<seconds>" shows all hunters at the same moment of their work.
        float[] moments = moment is { } m ? [m, m, m] : [2.5f, 3.98f, 8f];
        var i = 0;
        foreach (var b in sim.State.Buildings.Values)
        {
            if (!Simulation.Systems.HuntingTrips.IsHunter(sim.Content.GetBuilding(b.DefId))) continue;
            var trip = Simulation.Systems.HuntingTrips.Find(sim, b, b.Id + (int)(sim.State.Tick / 97));
            GD.Print($"ART LAB: {b.DefId} at {b.Origin.X},{b.Origin.Y}, hunter at {trip?.Path[^1]}");
            if (trip is not null) b.ProductionTicks = Simulation.Systems.HarvestRules.WalkTicks(trip.Path) + SimTime.SecondsToTicks(moments[i++ % 3]);
        }
    }

    /// <summary>Tiles of the falling trees of <see cref="FillWorkers"/>, below its rows.</summary>
    private static IEnumerable<TilePos> Falls => Enumerable.Range(0, 5).Select(i => new TilePos(SheetSize / 2 + 15 - 14 + i * 3, SheetSize / 2 + 15 + 14 - i * 3));

    /// <summary>Trees after the last blow, further down from left to right.</summary>
    public static void ShowFalls(GameSimulation sim, World.FellingRenderer felling)
    {
        var i = 0;
        foreach (var tile in Falls)
        {
            var trunk = World.NatureRenderer.Trunk(tile.X, tile.Y, 0);
            felling.Topple(tile, trunk + new Godot.Vector2(-0.24f, 0.24f), 0.40f + 0.22f * i++);
        }
    }

    /// <summary>Every finish as a street of one tile, as a square and next to earth, then marketplaces in both directions, one of them in a town
    /// square. Look at 38,38 with zoom 12 to 30.</summary>
    private static void FillPaving(GameSimulation sim, int player)
    {
        const int m = (int)(SheetSize / 2);
        RoadKind[] finishes = [RoadKind.Paved, RoadKind.Plaza1, RoadKind.Plaza2, RoadKind.Plaza3];
        for (var k = 0; k < finishes.Length; k++)
        {
            var x = m - 14 + k * 7;
            for (var i = 0; i < 5; i++) Road(x + 2, m - 11 + i, i == 0 ? RoadKind.Road : finishes[k]);
            for (var i = 0; i < 6; i++) Road(x + i, m - 6, i == 5 ? RoadKind.Road : finishes[k]);
            for (var i = 0; i < 20; i++) Road(x + i % 5, m - 5 + i / 5, finishes[k]);
            Road(x + 5, m - 5, finishes[k]);
        }
        Put(sim, player, "marketplace", m - 12, m + 4, 0);
        for (var i = -13; i < -7; i++) Road(m + i, m + 7, RoadKind.Road);
        Put(sim, player, "marketplace", m - 5, m + 3, 1);
        for (var i = 3; i < 8; i++) Road(m - 6, m + i, RoadKind.Paved);
        Put(sim, player, "marketplace", m + 4, m + 4, 0);
        for (var y = 3; y < 9; y++)
        for (var x = 2; x < 10; x++)
            Road(m + x, m + y, y > 7 ? RoadKind.Plaza2 : x > 7 ? RoadKind.Plaza3 : RoadKind.Plaza1);
        Put(sim, player, "citizen_residence", m + 1, m + 9, 0);
        Put(sim, player, "settler_residence", m + 4, m + 9, 0);

        void Road(int x, int y, RoadKind kind)
        {
            if (!sim.State.Buildings.Values.Any(b => Covers(sim, b, x, y))) sim.State.Roads[sim.Map.Index(x, y)] = new RoadState { Tile = new TilePos(x, y), OwnerId = player, Kind = kind };
        }
    }

    private const int DoorstepStages = 8;

    /// <summary>DD-122: a row of weavers whose carriers are a little further out from left to right, below them carts that leave a
    /// marketplace.</summary>
    private static void FillDoorstep(GameSimulation sim, int player)
    {
        const int middle = (int)(SheetSize / 2);
        for (var i = 0; i < DoorstepStages; i++)
        {
            var b = Put(sim, player, "weaver", middle - 12 + i * 3, middle - 4, 0);
            var front = b.Origin.Y + sim.Content.GetBuilding(b.DefId).Footprint.Height;
            b.CarrierPath = [new TilePos(b.Origin.X, front), new TilePos(b.Origin.X, front + 1), new TilePos(b.Origin.X, front + 2)];
            b.CarrierResource = "wool";
            b.CarrierTicks = 11 + i;
        }
        for (var i = 0; i < 4; i++)
        {
            var market = Put(sim, player, "marketplace", middle - 12 + i * 6, middle + 2, 0);
            var id = sim.State.AllocateEntityId();
            sim.State.Carts[id] = new CartState
            {
                Id = id, OwnerId = player, Activity = CartActivity.ToSource, X = market.Origin.X + 4 + 0.16 + i * 0.11, Y = market.Origin.Y + 1.5, CargoResource = "wood", CargoAmount = 5,
            };
        }
    }

    /// <summary>The dust of <see cref="FillDoorstep"/>, older from left to right.</summary>
    public static void ShowPuffs(GameSimulation sim, World.PuffRenderer puffs, World.TerrainHeights heights)
    {
        var i = 0;
        foreach (var b in sim.State.Buildings.Values.Where(b => b.DefId == "weaver"))
        {
            var at = b.CarrierPath![0];
            puffs.Add(new Godot.Vector3(at.X + 0.5f, heights.TileTop(at.X, at.Y), at.Y + 0.15f), 1f, i++ / (float)DoorstepStages);
        }
    }

    /// <summary>Both farms with full pasture in the middle, around them farms between grain fields with less and less of it, and all
    /// four directions.</summary>
    private static void FillHerds(GameSimulation sim, int player)
    {
        Put(sim, player, "sheep_farm", 32, 38, 0);
        Put(sim, player, "cattle_farm", 42, 34, 0);
        (string Id, int X, int Y, int R, int Fields)[] poor = [("sheep_farm", 16, 40, 1, 3), ("cattle_farm", 40, 18, 1, 2), ("sheep_farm", 26, 54, 2, 2), ("cattle_farm", 54, 28, 3, 1)];
        foreach (var (id, x0, y0, r, fields) in poor)
        {
            Put(sim, player, id, x0, y0, r);
            for (var y = y0 - 5; y < y0 + 7; y++)
            for (var x = x0 - 5; x < x0 + 7; x++)
            {
                // Fields on all sides but one, closer to the farm the poorer it is.
                if (x >= x0 - 4 + fields && x < x0 + 6 - fields && y >= y0 - 4 + fields) continue;
                sim.State.Vegetation[sim.Map.Index(x, y)] = new VegetationState { Tile = new TilePos(x, y), Kind = VegetationKind.Field, Crop = "grain", ReadyTick = 0 };
            }
        }
    }

    /// <summary>The first sheep farms at different moments: the shepherd shears, carries the wool home, the wool grows back.</summary>
    public static void ShowShearing(World.HerdRenderer renderer)
    {
        Func<World.Herd, bool>[] moments = [h => h.Shorn > 3.2f, h => h.Shepherd == World.Herd.ShepherdState.Back && h.Shorn > 0f, h => h.Animals.Any(a => a.Wool is > 0.3f and < 0.6f) && h.Shepherd == World.Herd.ShepherdState.Home];
        var farms = renderer.Herds.Values.Where(h => h.HasShepherd).ToList();
        for (var i = 0; i < Math.Min(farms.Count, moments.Length); i++)
        {
            var (herd, steps) = (farms[i], 0);
            while (!moments[i](herd) && steps++ < 6000) herd.Advance(0.05f);
            // Some steps further, away from the sheep.
            for (var k = 0; i == 1 && k < 16; k++) herd.Advance(0.05f);
            GD.Print($"ART LAB: shepherd of the farm at {herd.Centre} {herd.Shepherd} at {herd.ShepherdAt} after {steps / 20f:0} s");
        }
    }

    /// <summary>Houses with a group in front, and which one: by the number in <see cref="World.StreetLife.Group"/>.</summary>
    private static readonly (string House, World.People People, int Group)[] Groups =
    [
        ("pioneer_residence", World.People.Pioneers, 1), ("settler_residence", World.People.Settlers, 0), ("citizen_residence", World.People.Citizens, 9),
        ("merchant_residence", World.People.Merchants, 1), ("aristocrat_residence", World.People.Aristocrats, 0), ("pirate_hut", World.People.Pirates, 0),
        ("pirate_hut", World.People.Pirates, 1), ("native_hut", World.People.Natives, 0), ("native_hut", World.People.Natives, 1),
    ];

    private static void FillResidents(GameSimulation sim, int player)
    {
        for (var i = 0; i < Groups.Length; i++) Put(sim, player, Groups[i].House, SheetSize / 2 + 5 + (i - 4) * 3, SheetSize / 2 + 5 - (i - 4) * 3, 0);
    }

    /// <summary>Every people of the streets in a row, one column per activity (DD-165), dogs last, and the groups in front of their houses.
    /// "residents:&lt;seconds&gt;" shows another moment.</summary>
    public static void ShowResidents(GameSimulation sim, World.ResidentRenderer renderer)
    {
        var options = (LaunchOptions.ArtLab ?? "").Split(':');
        var seconds = options.Length > 1 ? double.Parse(options[1], System.Globalization.CultureInfo.InvariantCulture) : 14.0;
        renderer.Everywhere = true;
        var row = 0;
        foreach (var people in Enum.GetValues<World.People>())
        {
            var column = 0;
            foreach (var scene in World.StreetLife.Samples(people))
            {
                // Columns run along the screen, rows down.
                var (x, y) = (SheetSize / 2.0 + (column - 6) * 0.62 + (row - 3.5) * 0.62, SheetSize / 2.0 - (column - 6) * 0.62 + (row - 3.5) * 0.62);
                var moment = seconds + column * 0.37;
                renderer.Shown.Add((World.StreetLife.Moved(scene, x, y, moment), moment));
                column++;
            }
            row++;
        }
        foreach (var (house, group) in sim.State.Buildings.Values.Zip(Groups))
            if (World.StreetLife.Group(sim, house, group.People, group.Group) is { } scene) renderer.Shown.Add((scene, seconds));
        GD.Print($"ART LAB: {renderer.Shown.Count} scenes of residents around {SheetSize / 2},{SheetSize / 2}");
    }

    private static bool _residences;

    /// <summary>The ids of a sheet with one row per residence tier and one column per look (DD-120).</summary>
    private static string ResidenceSheet(string mode)
    {
        _residences = true;
        var turn = mode.Contains('@') ? mode[mode.IndexOf('@')..] : "";
        string[] tiers = ["pioneer", "settler", "citizen", "merchant", "aristocrat"];
        return "sheet:" + string.Join(",", tiers.SelectMany(t => Enumerable.Range(0, World.BuildingModels.Variants($"building_{t}_residence")).Select(v => $"{t}_residence{turn}#{v}")));
    }

    /// <summary>Rows along the screen horizontal (a map diagonal), so models stand side by side like on a shelf.
    /// Without ids every building is shown. An id may repeat: neighbours get different variants.</summary>
    private static void FillSheet(GameSimulation sim, int player, string[] ids)
    {
        var defs = ids.Length > 0
            ? ids.Select(i => i.Split('!')[0].Split('#')[0].Split('@')).Select(p => Turned(p[0], p.Length > 1 ? int.Parse(p[1]) & 3 : 0)).ToList()
            : sim.Content.Buildings.OrderBy(d => d.Footprint.Height).Select(d => Turned(d.Id, 0)).ToList();
        CheckFootprints(sim);
        var row = _residences ? 5 : Math.Max(1, (int)Math.Ceiling(Math.Sqrt(defs.Count * 1.6)));
        var x = 0d;
        var index = 0;
        var (cx, cy) = (SheetSize / 2d, SheetSize / 2d);
        var rows = defs.Chunk(row).ToList();
        var gap = _residences ? 1.4 : 0.7; // tall houses must not hide the row behind
        var depth = -rows.Sum(r => r.Max(d => d.H) + gap) / 2;
        foreach (var line in rows)
        {
            var tall = line.Max(d => d.H);
            depth += tall / 2d;
            x = -line.Sum(d => (d.W + d.H) / 2d * 0.75 + 0.5) / 2;
            foreach (var (id, w, h, rotation) in line)
            {
                var step = (w + h) / 2d * 0.75 + 0.5;
                x += step / 2;
                var (px, py) = ((int)Math.Round(cx + x + depth - w / 2d), (int)Math.Round(cy - x + depth - h / 2d));
                x += step / 2;
                if (px < 7 || py < 7 || px + w > SheetSize - 7 || py + h > SheetSize - 7)
                {
                    index++;
                    continue;
                }
                var state = ids.Length > 0 && ids[index].Contains('!') ? ids[index].Split('!')[1] : "";
                var look = ids.Length > 0 && ids[index].Contains('#') ? int.Parse(ids[index].Split('!')[0].Split('#')[1]) : -1;
                index++;
                var b = Put(sim, player, id, px, py, rotation);
                if (look >= 0) World.BuildingMeshFactory.LabVariants[b.Id] = look;
                if (state == "fire") b.FireTicks = 1000;
                else if (state == "closed") b.GateClosed = true;
                else if (state == "plague") b.Residence = new ResidenceState { PlagueTicks = 1000 };
                else if (int.TryParse(state, out var percent))
                {
                    b.Construction = ConstructionState.UnderConstruction;
                    b.ConstructionTicksRemaining = SimTime.SecondsToTicks(sim.Content.GetBuilding(id).BuildTimeSeconds) * (100 - percent) / 100;
                }
                var visual = World.BuildingMeshFactory.VisualIdFor(sim.Content.GetBuilding(id));
                var size = sim.Content.GetBuilding(id).Footprint;
                look = World.BuildingMeshFactory.VariantOf(visual, b);
                var mesh = World.BuildingMeshFactory.Get(visual, size.Width, size.Height, look);
                GD.Print($"ART LAB: {id}#{look} at {px},{py}, {mesh.GetFaces().Length / 3} triangles, {mesh.GetAabb().End.Y:0.00} high");
            }
            depth += tall / 2d + gap;
        }
        return;

        (string Id, int W, int H, int Rotation) Turned(string id, int rotation)
        {
            var footprint = sim.Content.GetBuilding(id).Footprint;
            var (w, h) = Footprint.RotatedSize(footprint.Width, footprint.Height, rotation);
            return (id, w, h, rotation);
        }
    }

    /// <summary>Prints every model (all variants) that leaves its footprint; the smoke test fails on these.</summary>
    private static void CheckFootprints(GameSimulation sim)
    {
        foreach (var def in sim.Content.Buildings)
        {
            var (visual, w, h) = (World.BuildingMeshFactory.VisualIdFor(def), def.Footprint.Width, def.Footprint.Height);
            if (!World.BuildingModels.Has(visual)) GD.Print($"ART LAB: {def.Id} ({visual}) has no model");
            for (var v = 0; v < World.BuildingModels.Variants(visual); v++)
            {
                var box = World.BuildingMeshFactory.Get(visual, w, h, v).GetAabb();
                if (box.Position.X < -w / 2f || box.End.X > w / 2f || box.Position.Z < -h / 2f || box.End.Z > World.ShoreDocks.FrontLimit(def))
                    GD.Print($"ART LAB: OUTSIDE {def.Id} variant {v}: x {box.Position.X:0.00}..{box.End.X:0.00} of {w / 2f:0.0}, z {box.Position.Z:0.00}..{box.End.Z:0.00} of {h / 2f:0.0}");
            }
        }
    }

    private static string MapJson(string[] rows, bool sheet, bool trader, bool mountain)
    {
        // Without ore the mines would stand still. One deposit makes a whole mountain bear iron, its gold mines stay idle.
        var ore = mountain ? """{ "x": 10, "y": 18 }, { "x": 31, "y": 11 }, { "x": 27, "y": 27 }""" : "";
        var tiles = string.Join(",", rows.Select(r => $"\"{r}\""));
        var (ax, ay) = rows[30][30] == '~' ? (4, 4) : sheet ? (30, 30) : (20, 20);
        var islet = trader ? """, { "id": "islet", "name": "Islet", "anchor": { "x": 43, "y": 38 }, "role": "neutral", "settleable": false, "fertilities": [], "ironDeposits": [], "resources": [] }""" : "";
        var dock = trader ? """{ "traderId": "neutral_trader", "dock": { "x": 43, "y": 43 }, "islandId": "islet" }""" : "";
        return $$"""
            {
              "id": "art_lab", "name": "Art Lab", "width": {{rows[0].Length}}, "height": {{rows.Length}},
              "legend": { "~": "ocean", ":": "shallowWater", ".": "beach", "g": "grass", "f": "forest", "r": "rock", "w": "river", "l": "lake" },
              "islands": [ { "id": "lab", "name": "Lab", "anchor": { "x": {{ax}}, "y": {{ay}} }, "role": "start", "settleable": true, "fertilities": ["grain"], "ironDeposits": [{{ore}}], "resources": [] }{{islet}} ],
              "startPositions": [ { "index": 0, "homeIslandId": "lab", "shipSpawn": { "x": 1, "y": 1 }, "shipRotationDegrees": 0 } ],
              "traders": [{{dock}}],
              "rows": [{{tiles}}]
            }
            """;
    }
}
