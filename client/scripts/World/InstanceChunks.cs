using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Many copies of one mesh, one MultiMesh per <see cref="Size"/>² tiles, so the engine only draws what is in view. A
/// single MultiMesh for the whole map would always be drawn completely.</summary>
internal sealed class InstanceChunks(Node3D parent, string name, Mesh mesh, int mapWidth, int size, Action<MultiMeshInstance3D> setup)
{
    private sealed class Entry
    {
        public required MultiMeshInstance3D Node;
        public int Count, Shown;
    }

    private readonly Dictionary<int, Entry> _chunks = new();
    public int Size => size;
    private readonly int _columns = (mapWidth + size - 1) / size;

    public int ChunkOf(int x, int y) => y / size * _columns + x / size;
    public bool Sees(int chunk) => ViewDetail.SeesChunk(chunk % _columns * size, chunk / _columns * size, size);

    /// <summary>The MultiMesh of a chunk with room for <paramref name="count"/> copies; null if there is nothing to fill in.</summary>
    public MultiMesh? Resize(int chunk, int count)
    {
        if (!_chunks.TryGetValue(chunk, out var entry))
        {
            if (count == 0) return null;
            var node = NatureRenderer.NewMultiMesh($"{name}_{chunk}", mesh);
            setup(node);
            parent.AddChild(node);
            _chunks.Add(chunk, entry = new Entry { Node = node });
        }
        entry.Node.Multimesh.InstanceCount = count;
        entry.Count = entry.Shown = count;
        return count == 0 ? null : entry.Node.Multimesh;
    }

    /// <summary>Shows only the first <paramref name="left"/>(count) copies of every chunk in view.</summary>
    public void Limit(Func<int, int> left)
    {
        foreach (var (chunk, entry) in _chunks)
        {
            if (!Sees(chunk)) continue;
            var shown = Math.Clamp(left(entry.Count), 0, entry.Count);
            if (shown == entry.Shown) continue;
            entry.Shown = shown;
            entry.Node.Visible = shown > 0;
            entry.Node.Multimesh.VisibleInstanceCount = shown;
        }
    }
}
