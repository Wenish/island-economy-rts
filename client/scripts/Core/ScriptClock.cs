using Godot;

namespace IslandEconomyRTS.Client.Core;

/// <summary>Time of all scripts in this frame. It notes the start of the frame before every other node; an owner that runs last
/// (<see cref="Node.ProcessPriority"/> <see cref="int.MaxValue"/>) reads the time since then. Godot's own process time also counts
/// waiting for the screen.</summary>
public sealed partial class ScriptClock : Node
{
    private ulong _start;

    public double ElapsedMs => _start == 0 ? 0 : (Time.GetTicksUsec() - _start) / 1000.0;

    public override void _Ready() => ProcessPriority = int.MinValue;

    public override void _Process(double delta) => _start = Time.GetTicksUsec();
}
