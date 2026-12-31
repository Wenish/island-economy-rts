using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Draws the animals of the farms (<see cref="HerdRenderer"/>) and of the woods (<see cref="WildlifeRenderer"/>): one MultiMesh
/// per body, head and leg of each coat, no node per animal.</summary>
internal sealed class AnimalBatch
{
    private sealed class Batch
    {
        public required MultiMesh Body, Head, Leg;
        /// <summary>Body under the fleece, only drawn where the wool is short.</summary>
        public MultiMesh? Shorn;
        public readonly List<MultiMeshInstance3D> Nodes = [];
        public int Count, Bare;
        public bool Shown;
    }

    private readonly TerrainHeights _heights;
    private readonly Node3D _parent;
    private readonly Batch[]?[] _batches = new Batch[]?[Enum.GetValues<Species>().Length];

    public AnimalBatch(Node3D parent, TerrainHeights heights, params Species[] kinds)
    {
        (_parent, _heights) = (parent, heights);
        foreach (var species in kinds)
        {
            var coats = _batches[(int)species] = new Batch[AnimalModels.Coats(species)];
            for (var coat = 0; coat < coats.Length; coat++)
            {
                var (body, head, leg) = (NewPart($"{species}Body{coat}", AnimalModels.Body(species, coat)), NewPart($"{species}Head{coat}", AnimalModels.Head(species, coat)),
                    NewPart($"{species}Legs{coat}", AnimalModels.Leg(species, coat)));
                var shorn = species == Species.Sheep ? NewPart($"SheepShorn{coat}", AnimalModels.ShornBody(coat)) : null;
                var batch = coats[coat] = new Batch { Body = body.Multimesh, Head = head.Multimesh, Leg = leg.Multimesh, Shorn = shorn?.Multimesh };
                batch.Nodes.AddRange([body, head, leg]);
                if (shorn is not null) batch.Nodes.Add(shorn);
            }
        }
    }

    private MultiMeshInstance3D NewPart(string name, Mesh mesh)
    {
        var parts = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh };
        var node = new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = parts,
            Visible = false, // until there is an animal: empty parts still cost the renderer time
            // The animals move all the time: one box for the map is cheaper than measuring them every frame.
            CustomAabb = new Aabb(new Vector3(0, -2, 0), new Vector3(_heights.Width, 12, _heights.Height)),
        };
        _parent.AddChild(node);
        return node;
    }

    /// <summary>Starts a frame with at most <paramref name="room"/> animals of a species.</summary>
    public void Begin(Species species, int room)
    {
        foreach (var batch in _batches[(int)species]!)
        {
            batch.Count = batch.Bare = 0;
            // Growing empties the buffer, so it happens before anybody is drawn.
            if (batch.Body.InstanceCount >= room) continue;
            var size = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)room);
            (batch.Body.InstanceCount, batch.Head.InstanceCount, batch.Leg.InstanceCount) = (size, size, size * 4);
            if (batch.Shorn is { } shorn) shorn.InstanceCount = size;
        }
    }

    public void End()
    {
        foreach (var species in _batches)
            foreach (var batch in species ?? [])
            {
                batch.Body.VisibleInstanceCount = batch.Head.VisibleInstanceCount = batch.Count;
                batch.Leg.VisibleInstanceCount = batch.Count * 4;
                if (batch.Shorn is { } shorn) shorn.VisibleInstanceCount = batch.Bare;
                if (batch.Shown == batch.Count > 0) continue;
                batch.Shown = batch.Count > 0;
                foreach (var node in batch.Nodes) node.Visible = batch.Shown;
            }
    }

    public void Put(Species species, Animal a)
    {
        var kept = ViewDetail.Animals.Size(a.Size * 53.7f % 1f);
        if (kept <= 0f) return;
        var batch = _batches[(int)species]![a.Coat];
        var i = batch.Count++;
        var joints = AnimalModels.Of(species);
        var size = a.Size * a.Grown * kept;
        var stride = Mathf.Sin(a.Gait) * 0.55f * a.Swing * (1f - a.Fallen);
        // The body rises twice per step, lambs leap, and at a gallop everybody flies once per stride.
        var bounce = Mathf.Abs(Mathf.Sin(a.Gait)) * a.Swing * (a.Young && a.Hurry ? 0.050f : 0.008f);
        var leap = Mathf.Max(0f, Mathf.Sin(a.Gait)) * a.Gallop * joints.Hip * 0.55f;
        var sink = a.Lie * joints.Hip * 0.72f;
        var ground = _heights.HeightAt(a.At.X, a.At.Y);
        var turn = new Basis(Vector3.Up, a.Yaw);
        if (a.Gallop > 0.01f) turn *= new Basis(Vector3.Right, -Mathf.Cos(a.Gait) * 0.16f * a.Gallop);
        if (a.Fallen > 0f)
        {
            // Tips over its feet onto the side.
            turn *= new Basis(Vector3.Back, a.Fallen * 1.5f);
            sink -= a.Fallen * joints.HipX * 1.25f;
        }
        var body = new Transform3D(turn.Scaled(Vector3.One * size), new Vector3(a.At.X, ground + (bounce + leap - sink) * size, a.At.Y));
        // Nibbling with the head down, chewing and looking round with the head up.
        var nibble = Mathf.Sin(a.Age * 5.5f) * 0.07f * a.Nod;
        var look = Mathf.Sin(a.Age * 0.7f + a.Size * 40f) * Mathf.Sin(a.Age * 0.31f) * 0.55f * (1f - a.Nod) * (1f - 0.7f * a.Swing) * (1f - a.Alert);
        var head = new Basis(Vector3.Up, look) * new Basis(Vector3.Right, Mathf.Lerp(Mathf.Sin(a.Age * 1.3f) * 0.04f, joints.Nod + nibble, a.Nod) + 0.35f * a.Gallop + 0.65f * a.Fallen);
        if (a.Young) head = head.Scaled(Vector3.One * 1.22f);
        var tint = a.Tint;
        var fleece = body;
        if (a.Wool < 1f && batch.Shorn is { } shorn)
        {
            // The fleece shrinks into the thin body, and comes out of it again.
            var wool = Mathf.Max(0.01f, a.Wool <= 0f ? 0f : 0.50f + 0.50f * a.Wool);
            fleece = body * new Transform3D(Basis.FromScale(Vector3.One * wool), AnimalModels.FleeceCore * (1f - wool));
            shorn.SetInstanceTransform(batch.Bare, body);
            shorn.SetInstanceColor(batch.Bare++, tint);
        }
        batch.Body.SetInstanceTransform(i, fleece);
        batch.Body.SetInstanceColor(i, tint);
        batch.Head.SetInstanceTransform(i, body * new Transform3D(head, joints.Head.Lerp(joints.Graze, a.Nod)));
        batch.Head.SetInstanceColor(i, tint);
        for (var leg = 0; leg < 4; leg++)
        {
            var (x, z) = (leg % 2 == 0 ? -1f : 1f, leg < 2 ? 1f : -1f);
            // Diagonal legs swing together, at a gallop the front ones and the back ones. Lying down they fold under the belly.
            var swing = x * z > 0 ? stride : -stride;
            if (a.Gallop > 0f) swing = Mathf.Lerp(swing, z * Mathf.Sin(a.Gait + 0.35f * x) * -0.85f, a.Gallop);
            var angle = swing + a.Lie * (z > 0 ? -1.35f : 1.35f);
            var hip = new Vector3(x * joints.HipX, joints.Hip - bounce * 0.4f + a.Lie * 0.012f, z * joints.HipZ);
            batch.Leg.SetInstanceTransform(i * 4 + leg, body * new Transform3D(new Basis(Vector3.Right, angle).Scaled(Vector3.One * (1f - 0.35f * a.Lie)), hip));
            batch.Leg.SetInstanceColor(i * 4 + leg, tint);
        }
    }
}
