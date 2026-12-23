using System.Runtime.InteropServices;
using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Levels of detail (DD-094). While a model is built, every primitive becomes one <see cref="Part"/>; round ones also
/// store coarser versions of themselves. On commit the parts form many fine steps, each with the largest deviation from the full
/// model in tiles: small parts go, round parts get fewer sides. The engine picks the step whose deviation is below a fraction of a
/// pixel (<c>Viewport.MeshLodThreshold</c>), for the picture and for the shadows. So models get simpler while zooming out without
/// a zoom limit anywhere and without a visible change.</summary>
public sealed partial class MeshKit
{
    /// <summary>Vertices Start..Start+Count. Alternatives live in <see cref="_coarse"/>, their error is relative to the part size.</summary>
    private struct Part
    {
        public int Start, Count;
        public bool Free;
        public (float Error, int Start, int Count) Fewer, Fewest;
    }

    /// <summary>A step must save at least this share of the triangles of the step before.</summary>
    private const float MinSaving = 0.12f;
    /// <summary>Dropped parts may cover this share of the model's surface at most: a wall of small stones never disappears.</summary>
    private const float MaxDroppedArea = 0.10f;
    /// <summary>The engine compares half the deviation (it measures against half the view width), this makes the threshold mean pixels.</summary>
    internal const float EngineScale = 2f;
    private const int MaxLevels = 7;

    private readonly List<Part> _parts = new(256);
    private MeshKit? _coarse;
    private readonly List<(float Error, int Start, int Count)> _whole = new();
    private int _depth;

    /// <summary>Opens a part; nested calls belong to the outer one. Close it with <see cref="End"/>.</summary>
    private int Begin() => _depth++ == 0 ? _v.Count : -1;

    private void End(int start, bool free = false)
    {
        _depth--;
        if (start >= 0 && _v.Count > start) _parts.Add(new Part { Start = start, Count = _v.Count - start, Free = free });
    }

    /// <summary>Adds a coarser version to the part that was just closed.</summary>
    private void Coarser(int start, float error, Action<MeshKit> build)
    {
        if (start < 0 || _parts.Count == 0) return;
        _coarse ??= new MeshKit { Upright = Upright };
        (_coarse._local, _coarse._hasLocal) = (_local, _hasLocal);
        _coarse._depth = 1; // its primitives are no parts of their own
        var from = _coarse._v.Count;
        build(_coarse);
        var alternative = (error, from, _coarse._v.Count - from);
        ref var part = ref CollectionsMarshal.AsSpan(_parts)[^1];
        if (part.Fewer.Count == 0) part.Fewer = alternative;
        else part.Fewest = alternative;
    }

    /// <summary>A hand-made simple version of the whole model, used from a deviation of <paramref name="error"/> tiles on.</summary>
    public void Simplified(float error, Action<MeshKit> build)
    {
        _coarse ??= new MeshKit { Upright = Upright };
        _coarse._depth = 1;
        var from = _coarse._v.Count;
        build(_coarse);
        _whole.Add((error, from, _coarse._v.Count - from));
    }

    private void ClearParts()
    {
        _parts.Clear();
        _whole.Clear();
        _coarse?.Clear();
        _depth = 0;
    }

    /// <summary>Coarser round parts are a little wider. At the edge of a model they must not reach beyond it, buildings fill their
    /// footprint.</summary>
    private void KeepBounds()
    {
        if (_coarse is null || _whole.Count > 0) return;
        var (low, high) = (_v[0], _v[0]);
        foreach (var p in _v) (low, high) = (low.Min(p), high.Max(p));
        for (var i = 0; i < _coarse._v.Count; i++) _coarse._v[i] = _coarse._v[i].Clamp(low, high);
    }

    private readonly record struct Corner(Vector3 V, Vector3 N, Color C, Vector2 Uv, Vector2 Uv2, uint Custom);

    /// <summary>All vertices once, with an index per triangle corner: full model first, then the coarser versions.</summary>
    private (List<Corner> Corners, int[] Full, int[] Coarse) Indexed()
    {
        var known = new Dictionary<Corner, int>(_v.Count);
        var corners = new List<Corner>(_v.Count / 2);
        int[] Of(MeshKit kit)
        {
            var custom = MemoryMarshal.Cast<byte, uint>(CollectionsMarshal.AsSpan(kit._custom));
            var index = new int[kit._v.Count];
            for (var i = 0; i < index.Length; i++)
            {
                var corner = new Corner(kit._v[i], kit._n[i], kit._c[i], kit._uv[i], kit._uv2[i], custom[i]);
                if (!known.TryGetValue(corner, out var at))
                {
                    known.Add(corner, at = corners.Count);
                    corners.Add(corner);
                }
                index[i] = at;
            }
            return index;
        }
        return (corners, Of(this), _coarse is null ? [] : Of(_coarse));
    }

    /// <summary>Loose faces that touch each other are one part: single quads of a round tower or a tree skirt must not vanish one
    /// by one. Returns the parts as groups with their extent and area.</summary>
    private List<(List<Part> Parts, float Size, float Area)> Groups()
    {
        var groups = new List<(List<Part> Parts, float Size, float Area)>();
        var owner = new Dictionary<Vector3, int>();
        var parent = new List<int>();
        int Root(int i)
        {
            while (parent[i] != i) i = parent[i] = parent[parent[i]];
            return i;
        }
        var free = new List<Part>();
        foreach (var part in _parts)
        {
            if (!part.Free)
            {
                groups.Add(([part], 0, 0));
                continue;
            }
            var id = parent.Count;
            parent.Add(id);
            free.Add(part);
            for (var i = part.Start; i < part.Start + part.Count; i++)
            {
                var key = (_v[i] * 512f).Round();
                if (owner.TryGetValue(key, out var other)) parent[Root(id)] = Root(other);
                else owner.Add(key, id);
            }
        }
        foreach (var group in free.Select((p, i) => (Part: p, Root: Root(i))).GroupBy(p => p.Root)) groups.Add((group.Select(p => p.Part).ToList(), 0, 0));
        for (var g = 0; g < groups.Count; g++)
        {
            var (parts, _, _) = groups[g];
            var (low, high, area) = (Vector3.Inf, -Vector3.Inf, 0f);
            foreach (var part in parts)
                for (var i = part.Start; i < part.Start + part.Count; i += 3)
                {
                    foreach (var p in (ReadOnlySpan<Vector3>)[_v[i], _v[i + 1], _v[i + 2]]) (low, high) = (low.Min(p), high.Max(p));
                    area += (_v[i + 1] - _v[i]).Cross(_v[i + 2] - _v[i]).Length() / 2f;
                }
            var e = high - low;
            var longest = Mathf.Max(e.X, Mathf.Max(e.Y, e.Z));
            var shortest = Mathf.Min(e.X, Mathf.Min(e.Y, e.Z));
            var middle = e.X + e.Y + e.Z - longest - shortest;
            // Long thin things (beams, rails) still read as a line when their width is below a pixel.
            groups[g] = (parts, Mathf.Max(middle, longest * 0.35f), area);
        }
        return groups;
    }

    /// <summary>Index lists of the simpler steps by deviation.</summary>
    private Godot.Collections.Dictionary Levels(int[] full, int[] coarse)
    {
        var levels = new Godot.Collections.Dictionary();
        var groups = Groups();
        groups.Sort((a, b) => a.Size.CompareTo(b.Size));
        var total = groups.Sum(g => g.Area);
        var last = full.Length;
        for (var error = 0.004f; error < 0.6f && levels.Count < MaxLevels; error *= 1.3f)
        {
            var index = new List<int>(last);
            var dropped = 0f;
            var whole = _whole.FindLastIndex(w => w.Error < error);
            if (whole >= 0) index.AddRange(coarse.AsSpan(_whole[whole].Start, _whole[whole].Count));
            else
            foreach (var (parts, size, area) in groups)
            {
                if (size < error && dropped + area <= total * MaxDroppedArea)
                {
                    dropped += area;
                    continue;
                }
                foreach (var part in parts)
                {
                    if (part.Fewest.Count > 0 && part.Fewest.Error * size < error) index.AddRange(coarse.AsSpan(part.Fewest.Start, part.Fewest.Count));
                    else if (part.Fewer.Count > 0 && part.Fewer.Error * size < error) index.AddRange(coarse.AsSpan(part.Fewer.Start, part.Fewer.Count));
                    else index.AddRange(full.AsSpan(part.Start, part.Count));
                }
            }
            if (index.Count == 0 || index.Count > last * (1f - MinSaving)) continue;
            last = index.Count;
            levels[error * EngineScale] = index.ToArray();
        }
        return levels;
    }

    /// <summary>Everything the engine needs for one surface. Computed on any thread, added to a mesh on the main thread.</summary>
    public sealed record Baked(Godot.Collections.Array Arrays, Godot.Collections.Dictionary Levels)
    {
        public void CommitTo(ArrayMesh mesh, Material? material)
        {
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, Arrays, null, Levels,
                (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.Rgba8Unorm << (int)Mesh.ArrayFormat.FormatCustom0Shift));
            if (material is not null) mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
        }
    }

    /// <summary>Appends the collected triangles as a new surface of <paramref name="mesh"/>.</summary>
    public void CommitTo(ArrayMesh mesh, Material? material) => Bake()?.CommitTo(mesh, material);

    /// <summary>The collected triangles with their levels of detail; null without any.</summary>
    public Baked? Bake()
    {
        if (_v.Count == 0) return null;
        KeepBounds();
        var (corners, full, coarse) = Indexed();
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = corners.Select(c => c.V).ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = corners.Select(c => c.N).ToArray();
        arrays[(int)Mesh.ArrayType.Color] = corners.Select(c => c.C).ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = corners.Select(c => c.Uv).ToArray();
        arrays[(int)Mesh.ArrayType.TexUV2] = corners.Select(c => c.Uv2).ToArray();
        arrays[(int)Mesh.ArrayType.Custom0] = MemoryMarshal.AsBytes<uint>(corners.Select(c => c.Custom).ToArray()).ToArray();
        arrays[(int)Mesh.ArrayType.Index] = full;
        return new Baked(arrays, Levels(full, coarse));
    }
}
