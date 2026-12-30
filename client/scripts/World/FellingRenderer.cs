using Godot;
using IslandEconomyRTS.Client.Audio;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Client.World;

/// <summary>DD-124: the trees a woodcutter in view is working on. They shake with every blow and topple when the simulation has felled
/// them, away from the woodcutter. As long as they stand here, <see cref="NatureRenderer"/> leaves them out. A tree whose woodcutter
/// is called off goes back to the forest. Presentation only.</summary>
public sealed partial class FellingRenderer : Node3D
{
    /// <summary>Game seconds from the last blow to the ground, on the ground, and until nothing is left.</summary>
    private const float FallSeconds = 0.75f, LieSeconds = 0.45f, FadeSeconds = 0.30f;
    /// <summary>The second tree of a tile is hit by the first one.</summary>
    private const float SecondDelay = 0.22f;
    private const int MaxTrees = 128;

    private sealed class Felling
    {
        public required TilePos Tile;
        public Vector2 From;
        public WorkTime Work;
        /// <summary>Still under the axe in this frame.</summary>
        public bool Chopped;
        /// <summary>Seconds since the last blow, null while the trees stand.</summary>
        public float? Fall;
        public int Landed;
    }

    private SimDriver _driver = null!;
    private NatureRenderer _nature = null!;
    private readonly MultiMesh[] _trees = new MultiMesh[NatureMeshes.TreeKinds];
    private readonly int[] _count = new int[NatureMeshes.TreeKinds];
    private readonly Dictionary<int, Felling> _fellings = [];
    private readonly List<int> _done = [];

    public PuffRenderer? Puffs { get; init; }
    /// <summary>Tiles whose trees fell since the start (scenario test).</summary>
    internal int Toppled { get; private set; }

    public void Initialize(SimDriver driver, TerrainHeights heights, NatureRenderer nature)
    {
        (_driver, _nature) = (driver, nature);
        for (var kind = 0; kind < NatureMeshes.TreeKinds; kind++)
        {
            var node = NatureRenderer.NewMultiMesh($"Felling{(NatureMeshes.Tree)kind}", NatureMeshes.TreeMesh((NatureMeshes.Tree)kind));
            node.CustomAabb = new Aabb(new Vector3(0, -2, 0), new Vector3(heights.Width, 12, heights.Height));
            _trees[kind] = node.Multimesh;
            _trees[kind].InstanceCount = MaxTrees;
            _trees[kind].VisibleInstanceCount = 0;
            AddChild(node);
        }
    }

    /// <summary>A woodcutter at <paramref name="from"/> works on the trees of this tile. Call it in every frame.</summary>
    internal void Chop(TilePos tile, Vector2 from, in WorkTime work)
    {
        var index = _driver.Sim.Map.Index(tile);
        if (!_fellings.TryGetValue(index, out var felling) || felling.Fall is not null)
        {
            _fellings[index] = felling = new Felling { Tile = tile };
            _nature.Lift(index, true);
        }
        (felling.From, felling.Work, felling.Chopped) = (from, work, true);
    }

    /// <summary>Lets the trees of a tile fall that is felled already; <paramref name="seconds"/> is for the art lab, where time stands still.</summary>
    internal void Topple(TilePos tile, Vector2 from, float seconds = 0f) =>
        _fellings[_driver.Sim.Map.Index(tile)] = new Felling { Tile = tile, From = from, Fall = seconds };

    public override void _Process(double delta)
    {
        if (_fellings.Count == 0 || _driver?.Sim is not { } sim) return;
        var t = FrameProfile.Now();
        var seconds = sim.IsPaused ? 0f : Math.Min((float)delta, 0.1f) * sim.State.Speed;
        Array.Clear(_count);
        _done.Clear();
        foreach (var (index, felling) in _fellings)
        {
            if (felling.Fall is null && !felling.Chopped)
            {
                var felled = sim.Grid.HasTree(index) && !sim.Grid.HasGrownTree(index, sim.State.Tick);
                _nature.Lift(index, false);
                if (!felled)
                {
                    _done.Add(index);
                    continue;
                }
                felling.Fall = 0f;
                Toppled++;
                if (WorldAudio.Active is { } audio) audio.Play(SoundId.TreeFall, _nature.TreeAt(felling.Tile.X, felling.Tile.Y, 0).At.Origin);
            }
            felling.Chopped = false;
            if (felling.Fall is { } fall)
            {
                fall += seconds;
                felling.Fall = fall;
                if (fall > SecondDelay + FallSeconds + LieSeconds + FadeSeconds)
                {
                    _done.Add(index);
                    continue;
                }
            }
            for (var k = 0; k < 2; k++) Draw(felling, k);
        }
        foreach (var index in _done) _fellings.Remove(index);
        for (var kind = 0; kind < _trees.Length; kind++) _trees[kind].VisibleInstanceCount = _count[kind];
        FrameProfile.Add("Felling", t);
    }

    private void Draw(Felling felling, int k)
    {
        var (kind, at, tint) = _nature.TreeAt(felling.Tile.X, felling.Tile.Y, k);
        if (_count[(int)kind] >= MaxTrees) return;
        var foot = new Vector2(at.Origin.X, at.Origin.Z);
        // Both fall the same way, over each other, never onto the woodcutter.
        var away = (NatureRenderer.Trunk(felling.Tile.X, felling.Tile.Y, 0) - felling.From).Normalized();
        if (k == 1) away = away.Rotated(TerrainHeights.Hash01(felling.Tile.X, felling.Tile.Y, 7) < 0.5f ? 0.35f : -0.35f);
        var axis = Vector3.Up.Cross(new Vector3(away.X, 0, away.Y)).Normalized();
        float angle = 0f, size = 1f;
        if (felling.Fall is { } fall)
        {
            var since = fall - k * SecondDelay;
            var down = Mathf.Clamp(since / FallSeconds, 0f, 1f);
            // Leans slowly, then drops, and springs up once on its crown.
            var spring = Mathf.Max(0f, since - FallSeconds);
            angle = 1.42f * down * down * down - 0.10f * Mathf.Sin(Mathf.Min(spring / 0.22f, 1f) * Mathf.Pi);
            size = 1f - Mathf.SmoothStep(0f, FadeSeconds, since - FallSeconds - LieSeconds);
            if (since >= FallSeconds && felling.Landed == k)
            {
                felling.Landed++;
                Puffs?.Add(new Vector3(foot.X + away.X * 0.55f, at.Origin.Y + 0.02f, foot.Y + away.Y * 0.55f), 1.7f);
            }
            if (size <= 0.01f) return;
        }
        else if (WorkMotion.SinceBlow(felling.Work) is { } blow) angle = (k == 0 ? 0.075f : 0.018f) * Mathf.Exp(-6f * blow) * Mathf.Cos(30f * blow);
        var turned = new Transform3D(new Basis(axis, angle) * at.Basis * Basis.FromScale(Vector3.One * size), at.Origin);
        var i = _count[(int)kind]++;
        _trees[(int)kind].SetInstanceTransform(i, turned);
        _trees[(int)kind].SetInstanceCustomData(i, tint);
    }
}
