using Godot;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.World;

/// <summary>Wheel of one water mill (DD-175): it turns only while the mill grinds, starts and stops softly and takes its water
/// (<see cref="MillWater"/>) along. Independent of the game speed like the river that drives it.</summary>
public sealed class MillWheel
{
    private const float TurnSpeed = 0.7f, StartSeconds = 2f, StopSeconds = 3f;
    /// <summary>The mill is idle for a moment between two lots of grain. The wheel turns on for so long.</summary>
    private const float PatienceSeconds = 1.5f;
    /// <summary>The run goes on below zero until the last drops have landed.</summary>
    private const float Dry = -0.5f;
    /// <summary>Whole turns, so that the shader can count paddles without a jump.</summary>
    private const float Wrap = Mathf.Tau * 8f;
    private static readonly StringName WheelParameter = "wheel", StateParameter = "mill";

    private readonly MeshInstance3D _node, _water;
    private readonly bool _clockwise;
    private float _run, _angle, _idle;

    public MillWheel(MeshInstance3D node, BuildingState b, bool clockwise)
    {
        (_node, _clockwise) = (node, clockwise);
        _run = Grinds(b) ? 1f : Dry;
        // No two wheels in step.
        _angle = TerrainHeights.Hash01(b.Id, 3, 71) * Mathf.Tau;
        _water = new MeshInstance3D { Name = "MillWater", Mesh = MillWater.Mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        node.AddChild(_water);
        Show(0f);
    }

    /// <summary>Speed of the wheel, 0 to 1.</summary>
    public float Run => Mathf.SmoothStep(0f, 1f, _run);
    public float Angle => _angle;
    public bool Wet => _water.Visible;

    private static bool Grinds(BuildingState b) => b.Construction == ConstructionState.Completed && b.Status == ProductionStatus.Producing;

    public void Update(BuildingState b, float delta)
    {
        var grinds = Grinds(b);
        _idle = grinds ? 0f : _idle + delta;
        if (!grinds && _run <= Dry) return;
        var before = _run;
        if (grinds) _run = Mathf.Min(Mathf.Max(_run, 0f) + delta / StartSeconds, 1f);
        else if (_idle > PatienceSeconds || b.Construction != ConstructionState.Completed) _run = Mathf.Max(_run - delta / StopSeconds, Dry);
        _angle = (_angle + TurnSpeed * Run * delta) % Wrap;
        Show(_run > before ? 1f / StartSeconds : _run < before ? -1f / StopSeconds : 0f);
    }

    /// <param name="change">How fast the run changes, so that a drop in the air knows how much water there was when it left the wheel.</param>
    private void Show(float change)
    {
        _node.SetInstanceShaderParameter(WheelParameter, _angle);
        _water.Visible = _run > Dry;
        if (!_water.Visible) return;
        // W: direction of the river along X and, as its amount, how far the water lies below the ground of the mill.
        var level = Mathf.Max(_node.Position.Y - ArtStyle.InlandWaterLevel, 0.01f);
        if (_node.Position == Vector3.Zero) level = ArtStyle.LandLevel; // not placed yet
        _water.SetInstanceShaderParameter(StateParameter, new Vector4(_angle, _run, change, _clockwise ? -level : level));
    }
}
