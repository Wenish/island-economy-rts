using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Client.World;

/// <summary>What a cannonball does where it lands (DD-157): splinters, fire and smoke at a ship, a column of water at sea, stones and dust
/// at a building, clods on the ground. Also the smoke of damaged ships and the spray of sinking ones. Everything is made of small
/// <see cref="Bit"/>s that fly on a path fixed at their start, so they stand still while paused and follow the game speed. Three
/// MultiMeshes draw them all: soft lumps, planks and stones.</summary>
public sealed partial class ImpactRenderer : Node3D
{
    private enum Shape { Cloud, Plank, Stone }

    /// <param name="Age">Seconds of game time, below 0 = not there yet.</param>
    /// <param name="From">Radii at the start and at the end.</param>
    /// <param name="Look">Clouds: shade of the underside, fire, seed, softness (<c>impact_cloud.gdshader</c>).</param>
    /// <param name="Lands">Age at which it reaches the water or the ground and stays there.</param>
    private record struct Bit(Shape Shape, Vector3 At, Vector3 Speed, Vector3 Pull, float Drag, float Age, float Life, Vector3 From, Vector3 To, Color Paint)
    {
        public Color Look;
        public Basis Turn = Basis.Identity;
        public Vector3 Axis = Vector3.Up;
        public float Spin, Lands = float.MaxValue;
        /// <summary>A jet of water: reaches from its start to the place where it is now, so it rises from the water and falls back.</summary>
        public bool Jet;
        /// <summary>Share of its life after which a cloud fades.</summary>
        public float Fades = 0.35f;

        public readonly Vector3 Place(float age) =>
            At + (Drag > 0.01f ? Speed * ((1f - Mathf.Exp(-Drag * age)) / Drag) : Speed * age) + Pull * (0.5f * age * age);
    }

    private sealed class Batch
    {
        public required MultiMesh Mesh;
        public required int Most;
        public bool Colours;
        public int Stride => Colours ? 20 : 16;
        public float[] Data = [];
        public int Count, Alive;
    }

    private const float Gravity = 5.5f;

    private SimDriver _driver = null!;
    private readonly Batch[] _batches = new Batch[3];
    private readonly List<Bit> _bits = new(1024);
    private int _dice;

    /// <summary>Impacts since the start, in view or not (tests).</summary>
    internal int ShipHits { get; private set; }
    internal int Splashes { get; private set; }
    internal int LandHits { get; private set; }
    /// <summary>Bits in the air (tests).</summary>
    internal int Bits => _bits.Count;
    /// <summary>Art lab, where time stands still: seconds that everything added now has already flown.</summary>
    internal float StartAge { get; set; }

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        var k = new MeshKit();
        k.Lump(Vector3.Zero, Vector3.One, Colors.White, 1, 0.09f, 4);
        Add(Shape.Cloud, k, Materials.ImpactCloud, 1600);
        k.Clear();
        // A broken board: one end torn to a point.
        var plain = new Paint(Colors.White, Surface.InstancePlain);
        k.TaperedBox(new Vector3(0, -1f, 0), new Vector2(2f, 2f), new Vector2(1.7f, 1.6f), 1.2f, plain);
        k.TaperedBox(new Vector3(0.25f, 0.2f, 0), new Vector2(1.2f, 1.6f), new Vector2(0.2f, 0.6f), 0.8f, plain);
        Add(Shape.Plank, k, Materials.Creature, 700);
        k.Clear();
        k.Stone(Vector3.Zero, Vector3.One, plain, 5, 0.20f);
        Add(Shape.Stone, k, Materials.Creature, 500);

        void Add(Shape shape, MeshKit kit, Material material, int most)
        {
            var node = NatureRenderer.NewMultiMesh($"Impact{shape}", kit.ToMesh(material));
            node.Multimesh.UseColors = shape == Shape.Cloud;
            if (shape == Shape.Cloud) node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            node.CustomAabb = new Aabb(new Vector3(0, -3, 0), new Vector3(heights.Width, 16, heights.Height));
            AddChild(node);
            _batches[(int)shape] = new Batch { Mesh = node.Multimesh, Most = most, Colours = shape == Shape.Cloud };
        }
    }

    // ---------------------------------------------------------------- impacts

    /// <summary>Hit on a ship's side at <paramref name="at"/>: a flash, boards that fly off, dark smoke and a bit of water below.</summary>
    /// <param name="away">Direction out of the hull.</param>
    public void Ship(Vector3 at, Vector3 away, Color owner)
    {
        ShipHits++;
        if (!Sees(at)) return;
        Flash(at + away * 0.05f, away, 1.5f);
        Smoke(at, away, 8, ArtStyle.PowderSmoke, 0.70f, 1.5f, 1.35f);
        Smoke(at, away, 5, ArtStyle.WoodDust, 0.55f, 0.9f, 1.1f);
        ReadOnlySpan<Color> boards = [ArtStyle.WoodDust, ArtStyle.WoodLight.Color, ArtStyle.Wood.Color, ArtStyle.WoodDust, ArtStyle.WoodLight.Color, ArtStyle.WoodDark.Color, owner];
        for (var i = 0; i < Share(16); i++) Plank(at, away, boards[i % boards.Length], TerrainHeights.WaterLevel, 1f, water: true);
        Embers(at, away, 6);
        var foot = new Vector3(at.X, TerrainHeights.WaterLevel, at.Z) + away * 0.10f;
        for (var i = 0; i < Share(5); i++) Jet(foot, away * 0.35f + Flat() * 0.35f + Vector3.Up * Range(1.1f, 1.9f), 0.05f);
    }

    /// <summary>A ball that falls into the water: a column that rises and falls back, a crown of drops and foam that spreads.</summary>
    public void Water(Vector3 at, float size = 1f)
    {
        Splashes++;
        if (!Sees(at)) return;
        Fountain(at, size * 1.2f);
    }

    /// <summary>Hit on a building: stones, or boards at a wooden one, and a pale cloud.</summary>
    public void Building(Vector3 at, Vector3 away, float ground, bool wooden)
    {
        LandHits++;
        if (!Sees(at)) return;
        Flash(at + away * 0.05f, away, 1.1f);
        Smoke(at, away, 10, wooden ? ArtStyle.WoodDust : ArtStyle.StoneDust, 0.60f, 1.6f, 1.4f);
        ReadOnlySpan<Color> stones = [ArtStyle.StoneLight.Color, ArtStyle.Stone.Color, ArtStyle.StoneDark.Color, ArtStyle.Brick.Color];
        ReadOnlySpan<Color> boards = [ArtStyle.WoodDust, ArtStyle.WoodLight.Color, ArtStyle.Wood.Color];
        for (var i = 0; i < Share(12); i++)
            if (wooden && i % 4 != 3) Plank(at, away, boards[i % 3], ground, 0.95f);
            else Stone(at, away, stones[i % 4], ground, 0.95f);
    }

    /// <summary>Ball in the ground: earth thrown up in a cone.</summary>
    public void Ground(Vector3 at, Vector3 away)
    {
        LandHits++;
        if (!Sees(at)) return;
        Smoke(at, Vector3.Up, 9, ArtStyle.Dirt, 0.60f, 1.25f, 1.2f);
        ReadOnlySpan<Color> clods = [ArtStyle.DirtDark, ArtStyle.TilledSoil, ArtStyle.Dirt];
        for (var i = 0; i < Share(14); i++) Stone(at, away * 0.35f + Vector3.Up * 0.9f, clods[i % 3], at.Y, 0.8f);
    }

    // ---------------------------------------------------------------- damaged and sinking ships

    /// <summary>One ball of smoke of a damaged ship. It stays behind in the air, so a sailing ship draws a trail.</summary>
    /// <param name="dark">0 = thin and grey, 1 = the thick smoke of a fire.</param>
    public void ShipSmoke(Vector3 at, float dark)
    {
        // Impacts come first when there is a lot to draw.
        if (!Sees(at) || _batches[0].Alive > _batches[0].Most * 0.7f) return;
        var life = Range(2.2f, 3.0f);
        var size = Mathf.Lerp(0.13f, 0.21f, dark) * Range(0.8f, 1.2f);
        var wind = new Vector3(0.62f, 0f, -0.30f) * Range(0.18f, 0.30f);
        Add(new Bit(Shape.Cloud, at + Flat() * 0.05f, new Vector3(0, Range(0.42f, 0.58f), 0) + Flat() * 0.05f, wind, 0f, 0f, life,
            Vector3.One * size * 0.45f, Vector3.One * size * 1.7f, ArtStyle.SmokeHearth.Lerp(ArtStyle.PowderSmoke, 0.45f + 0.55f * dark) with { A = Mathf.Lerp(0.42f, 0.80f, dark) })
        {
            Look = new Color(0.35f + 0.40f * dark, 0f, Next(), 1f), Fades = 0.30f, Turn = Any(),
        });
    }

    /// <summary>Spray along a hull that goes under, with a board now and then.</summary>
    public void Sinking(Vector3 at, bool board)
    {
        if (!Sees(at)) return;
        Fountain(at, 0.62f);
        if (board) Plank(at, Flat() * 0.6f + Vector3.Up * 0.2f, ArtStyle.Wood.Color, TerrainHeights.WaterLevel, 0.7f, water: true, stays: 2.4f);
    }

    // ---------------------------------------------------------------- parts

    private void Flash(Vector3 at, Vector3 away, float size)
    {
        var fire = new Color(0f, 1f, 0f, 0.15f);
        for (var i = 0; i < 8; i++)
        {
            var d = (away * 1.1f + Any().X).Normalized();
            var length = size * Range(0.20f, 0.36f);
            var wide = size * Range(0.034f, 0.050f);
            Add(new Bit(Shape.Cloud, at + d * length * 0.35f, d * 1.6f * size, Vector3.Zero, 0f, 0f, Range(0.10f, 0.16f), new Vector3(wide * 1.4f, length * 0.6f, wide * 1.4f),
                new Vector3(wide * 0.3f, length, wide * 0.3f), (i % 2 == 0 ? ArtStyle.FlameBody : ArtStyle.FlameTip) with { A = 1f }) { Look = fire, Turn = Along(d), Fades = 0.8f });
        }
        Add(new Bit(Shape.Cloud, at, away * 0.4f, Vector3.Zero, 0f, 0f, 0.15f, Vector3.One * 0.13f * size, Vector3.One * 0.20f * size, ArtStyle.FlameBody with { A = 1f }) { Look = fire, Fades = 0.5f });
        Add(new Bit(Shape.Cloud, at + away * 0.03f, away * 0.4f, Vector3.Zero, 0f, 0f, 0.11f, Vector3.One * 0.10f * size, Vector3.One * 0.13f * size, ArtStyle.FlameCore with { A = 1f }) { Look = fire, Fades = 0.6f });
    }

    private void Smoke(Vector3 at, Vector3 away, int count, Color paint, float shade, float life, float size)
    {
        for (var i = 0; i < Share(count); i++)
        {
            var d = (away * 0.9f + Any().X * 0.85f).Normalized();
            var r = size * Range(0.12f, 0.23f);
            var tone = Range(0.86f, 1.08f);
            Add(new Bit(Shape.Cloud, at + d * 0.04f, d * Range(0.7f, 1.5f) * size, new Vector3(0.10f, 0.34f, -0.05f), 4.5f, 0f, life * Range(0.75f, 1.1f),
                Vector3.One * r * 0.35f, new Vector3(r, r * 0.9f, r), new Color(paint.R * tone, paint.G * tone, paint.B * tone, 0.94f)) { Look = new Color(shade, 0f, Next(), 0.55f), Turn = Any() });
        }
    }

    private void Embers(Vector3 at, Vector3 away, int count)
    {
        for (var i = 0; i < Share(count); i++)
        {
            var speed = away * Range(0.6f, 1.6f) + Any().X * 0.7f + Vector3.Up * Range(0.8f, 2.0f);
            var r = Range(0.014f, 0.022f);
            Add(new Bit(Shape.Cloud, at, speed, Vector3.Down * 3f, 0.8f, 0f, Range(0.35f, 0.75f), Vector3.One * r, Vector3.One * r * 0.4f,
                (i % 2 == 0 ? ArtStyle.FlameCore : ArtStyle.FlameBody) with { A = 1f }) { Look = new Color(0f, 1f, 0f, 0f), Fades = 0.8f });
        }
    }

    private void Plank(Vector3 at, Vector3 away, Color paint, float floor, float force, bool water = false, float stays = 1.1f)
    {
        var speed = (away * Range(0.5f, 1.7f) + Flat() * 0.65f + Vector3.Up * Range(1.1f, 2.6f)) * force;
        var tone = Range(0.86f, 1.10f);
        var size = new Vector3(Range(0.026f, 0.046f), Range(0.070f, 0.150f), 0.014f);
        Fly(new Bit(Shape.Plank, at, speed, Vector3.Down * Gravity, 0f, 0f, 0f, size, size, new Color(paint.R * tone, paint.G * tone, paint.B * tone)), floor, water, stays);
    }

    private void Stone(Vector3 at, Vector3 away, Color paint, float floor, float force)
    {
        var speed = (away * Range(0.4f, 1.5f) + Flat() * 0.75f + Vector3.Up * Range(1.0f, 2.5f)) * force;
        var r = Range(0.028f, 0.062f);
        Fly(new Bit(Shape.Stone, at, speed, Vector3.Down * Gravity, 0f, 0f, 0f, Vector3.One * r, Vector3.One * r, paint), floor, false, 0.9f);
    }

    /// <summary>Gives a solid bit its tumbling and the moment at which it comes down; into water with a small splash.</summary>
    private void Fly(Bit bit, float floor, bool water, float stays)
    {
        var (up, high) = (bit.Speed.Y, Mathf.Max(bit.At.Y - floor, 0f));
        bit.Lands = (up + Mathf.Sqrt(up * up + 2f * Gravity * high)) / Gravity;
        bit.Life = bit.Lands + stays * Range(0.7f, 1.2f);
        (bit.Turn, bit.Axis, bit.Spin) = (Any(), Any().X, Range(5f, 13f));
        Add(bit);
        if (water && _dice % 2 == 0) Drop(bit.Place(bit.Lands) with { Y = floor }, 0.10f, 0.75f, 0.040f, 0.02f, bit.Lands);
    }

    private void Drop(Vector3 at, float wide, float up, float radius, float foam, float after = 0f)
    {
        var speed = Flat() * wide + Vector3.Up * up * Range(0.7f, 1.1f);
        var life = 2f * speed.Y / Gravity;
        Add(new Bit(Shape.Cloud, at, speed, Vector3.Down * Gravity, 0f, -after, life, new Vector3(radius, radius * 1.5f, radius), Vector3.One * radius * 0.5f, ArtStyle.Foam with { A = 0.95f })
            { Look = new Color(0.30f, 0f, Next(), 0.2f), Fades = 0.7f });
        if (foam > 0f) Foam(at, foam * 2f, 0.7f, after);
    }

    private void Jet(Vector3 at, Vector3 speed, float radius) =>
        Add(new Bit(Shape.Cloud, at, speed, Vector3.Down * Gravity, 0f, 0f, 2f * speed.Y / Gravity, new Vector3(radius * 0.7f, 0f, radius * 0.7f), new Vector3(radius * 1.3f, 0f, radius * 1.3f), ArtStyle.Foam with { A = 0.95f })
            { Look = new Color(0.55f, 0f, Next(), 0.25f), Fades = 0.6f, Jet = true });

    private void Foam(Vector3 at, float radius, float life, float after) =>
        Add(new Bit(Shape.Cloud, at + Vector3.Up * 0.012f, Vector3.Zero, Vector3.Zero, 0f, -after, life, new Vector3(radius * 0.5f, 0.006f, radius * 0.5f), new Vector3(radius * 1.6f, 0.006f, radius * 1.6f), ArtStyle.Foam with { A = 0.6f })
            { Look = new Color(0f, 0f, Next(), 0.9f), Fades = 0.2f });

    private void Fountain(Vector3 at, float size)
    {
        // Column: tall jets in the middle, lower ones that lean out around it.
        for (var i = 0; i < 11; i++)
        {
            var inner = i < 3;
            var up = inner ? Range(3.0f, 3.7f) : Range(1.7f, 2.6f);
            var speed = (inner ? Flat() * 0.10f : new Vector3(Mathf.Cos(i * Mathf.Tau / 8f), 0f, Mathf.Sin(i * Mathf.Tau / 8f)) * Range(0.35f, 0.60f)) + Vector3.Up * up;
            var r = (inner ? Range(0.075f, 0.100f) : Range(0.045f, 0.070f)) * size;
            Add(new Bit(Shape.Cloud, at, speed * size, Vector3.Down * Gravity * size, 0f, inner ? -0.02f * i : 0f, 2f * up / Gravity, new Vector3(r * 0.7f, 0f, r * 0.7f), new Vector3(r * 1.5f, 0f, r * 1.5f),
                (i % 4 == 3 ? ArtStyle.WaterStroke : ArtStyle.Foam) with { A = 0.95f }) { Look = new Color(0.55f, 0f, Next(), 0.25f), Fades = 0.6f, Jet = true });
        }
        for (var i = 0; i < Share(18); i++) Drop(at, Range(0.35f, 1.0f) * size, 3.0f * size, Range(0.022f, 0.045f) * size, i % 3 == 0 ? 0.025f : 0f);
        // Ring of foam that runs outwards, and the patch that remains.
        const int ring = 14;
        for (var i = 0; i < ring; i++)
        {
            var d = new Vector3(Mathf.Cos(i * Mathf.Tau / ring), 0f, Mathf.Sin(i * Mathf.Tau / ring));
            var r = Range(0.06f, 0.10f) * size;
            Add(new Bit(Shape.Cloud, at + d * 0.10f * size + Vector3.Up * 0.012f, d * Range(1.5f, 1.9f) * size, Vector3.Zero, 2.8f, 0f, Range(0.75f, 1.05f), new Vector3(r, 0.012f, r), new Vector3(r * 0.6f, 0.006f, 0.21f * size), ArtStyle.Foam with { A = 0.85f })
                { Look = new Color(0f, 0f, Next(), 0.6f), Fades = 0.25f, Turn = new Basis(Vector3.Up, -i * Mathf.Tau / ring) });
        }
        for (var i = 0; i < 3; i++) Foam(at + Flat() * 0.08f * size, 0.20f * size, 1.7f, 0.1f * i);
    }

    // ---------------------------------------------------------------- helpers

    private static bool Sees(Vector3 at) => !ViewDetail.Smoke.Gone && ViewDetail.Sees(at.X, at.Z, 2f);

    private static int Share(int count) => GraphicsSettings.Options.Effects <= GraphicsLevel.Low ? (count + 1) / 2 : count;

    private float Next() => TerrainHeights.Hash01(++_dice & 0xfffff, 71, 13);
    private float Range(float from, float to) => Mathf.Lerp(from, to, Next());
    private Vector3 Flat() => Vector3.Right.Rotated(Vector3.Up, Next() * Mathf.Tau);

    /// <summary>Any direction; its X axis is evenly spread over the sphere.</summary>
    private Basis Any()
    {
        var y = Next() * 2f - 1f;
        var out_ = Flat() * Mathf.Sqrt(1f - y * y);
        return Along(new Vector3(out_.X, y, out_.Z)) * new Basis(Vector3.Back, -Mathf.Pi / 2f);
    }

    /// <summary>Basis whose Y axis points along <paramref name="d"/>.</summary>
    private static Basis Along(Vector3 d)
    {
        var x = (Mathf.Abs(d.Y) > 0.9f ? Vector3.Right : Vector3.Up).Cross(d).Normalized();
        return new Basis(x, d, x.Cross(d));
    }

    private void Add(Bit bit)
    {
        var batch = _batches[(int)bit.Shape];
        if (batch.Alive >= batch.Most) return;
        bit.Age += StartAge;
        if (bit.Age >= bit.Life) return;
        batch.Alive++;
        _bits.Add(bit);
    }

    // ---------------------------------------------------------------- drawing

    public override void _Process(double delta)
    {
        if (_bits.Count == 0 && _batches[0]?.Count == 0 && _batches[1].Count == 0 && _batches[2].Count == 0 || _driver?.Sim is not { } sim) return;
        var t = FrameProfile.Now();
        var step = sim.IsPaused ? 0f : (float)(Math.Min(delta, 0.1) * sim.TicksPerRealSecond / SimConstants.TicksPerSecond);
        var left = 0;
        foreach (var batch in _batches) (batch.Count, batch.Alive) = (0, 0);
        for (var i = 0; i < _bits.Count; i++)
        {
            var bit = _bits[i];
            bit.Age += step;
            if (bit.Age >= bit.Life) continue;
            _bits[left++] = bit;
            _batches[(int)bit.Shape].Alive++;
            if (bit.Look.G < 0.5f) Draw(bit);
        }
        _bits.RemoveRange(left, _bits.Count - left);
        // Fire lies over the smoke.
        foreach (var bit in _bits)
            if (bit.Look.G >= 0.5f) Draw(bit);
        foreach (var batch in _batches) Write(batch);
        FrameProfile.Add("Impacts", t);
    }

    private void Draw(in Bit bit)
    {
        if (bit.Age < 0f) return;
        var batch = _batches[(int)bit.Shape];
        var share = bit.Age / bit.Life;
        var down = Mathf.Min(bit.Age, bit.Lands);
        var at = bit.Place(down);
        var turn = bit.Spin == 0f ? bit.Turn : new Basis(bit.Axis, bit.Spin * down) * bit.Turn;
        Vector3 size;
        if (bit.Jet)
        {
            var way = at - bit.At;
            var length = way.Length();
            if (length < 0.02f || way.Y < 0f) return;
            turn = Along(way / length);
            size = bit.From.Lerp(bit.To, share) with { Y = length * 0.54f };
            at = bit.At + way * 0.46f;
        }
        else if (bit.Shape == Shape.Cloud) size = bit.From.Lerp(bit.To, 1f - (1f - share) * (1f - share));
        else
        {
            // Solid things come to rest flat and shrink away at the end.
            size = bit.From * (1f - Mathf.SmoothStep(0.72f, 1f, share));
            if (bit.Age > bit.Lands && bit.Shape == Shape.Plank) turn = new Basis(Vector3.Up, bit.Spin * 7f) * new Basis(Vector3.Right, Mathf.Pi / 2f);
        }
        size *= ViewDetail.Smoke.Size(bit.Look.B);
        if (size.X <= 0.0005f) return;
        if ((batch.Count + 1) * batch.Stride > batch.Data.Length) Array.Resize(ref batch.Data, Math.Clamp(batch.Count * 2, 64, batch.Most) * batch.Stride);
        var (x, y, z) = (turn.X * size.X, turn.Y * size.Y, turn.Z * size.Z);
        var data = batch.Data.AsSpan(batch.Count++ * batch.Stride);
        ReadOnlySpan<float> place = [x.X, y.X, z.X, at.X, x.Y, y.Y, z.Y, at.Y, x.Z, y.Z, z.Z, at.Z];
        place.CopyTo(data);
        if (!batch.Colours)
        {
            (data[12], data[13], data[14], data[15]) = (bit.Paint.R, bit.Paint.G, bit.Paint.B, 1f);
            return;
        }
        var paint = bit.Paint.SrgbToLinear();
        (data[12], data[13], data[14], data[15]) = (paint.R, paint.G, paint.B, bit.Paint.A * (1f - Mathf.SmoothStep(bit.Fades, 1f, share)));
        (data[16], data[17], data[18], data[19]) = (bit.Look.R, bit.Look.G, bit.Look.B, bit.Look.A);
    }

    private static void Write(Batch batch)
    {
        var (mesh, room) = (batch.Mesh, batch.Data.Length / batch.Stride);
        if (mesh.InstanceCount != room) mesh.InstanceCount = room;
        if (batch.Count > 0) RenderingServer.MultimeshSetBuffer(mesh.GetRid(), batch.Data);
        if (mesh.VisibleInstanceCount != batch.Count) mesh.VisibleInstanceCount = batch.Count;
    }
}
