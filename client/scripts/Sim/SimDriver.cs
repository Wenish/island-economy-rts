using Godot;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Client.Sim;

/// <summary>Local match host: advances the authoritative simulation with a fixed 20 Hz accumulator scaled by
/// the game speed (pause/1x/2x/4x). While paused it still ticks at 20 Hz so queued commands (e.g. unpause)
/// are processed. Rendering interpolates with <see cref="InterpolationAlpha"/>. The UI only submits commands
/// through <see cref="Submit"/>; nothing here mutates state outside <see cref="GameSimulation.Tick"/>.</summary>
public sealed partial class SimDriver : Node
{
    /// <summary>Max ticks per rendered frame; beyond that the sim slows down instead of spiralling.</summary>
    public const int MaxCatchUpTicks = 12;

    private double _accumulator;

    public GameSimulation Sim { get; private set; } = null!;
    public int LocalPlayerId { get; private set; }

    /// <summary>0..1 position between the previous and the current tick (for interpolated visuals).</summary>
    public float InterpolationAlpha { get; private set; } = 1f;

    /// <summary>Total ticks driven by this node (including paused ticks).</summary>
    public long DrivenTicks { get; private set; }

    /// <summary>Set if a tick threw; the driver stops ticking (smoke test reports it).</summary>
    public string? FatalError { get; private set; }

    /// <summary>Raised right before each tick (renderers capture previous positions).</summary>
    public event Action? BeforeTick;

    /// <summary>Sim events after each processed frame, in emission order.</summary>
    public event Action<SimEvent>? EventRaised;

    public void Initialize(GameSimulation sim, int localPlayerId)
    {
        Sim = sim;
        LocalPlayerId = localPlayerId;
        ProcessPriority = -100; // tick before renderers read state
    }

    public long Submit(IGameCommand command) => Sim.Submit(LocalPlayerId, command);

    /// <summary>Dry-run validation for immediate UI feedback (never mutates state).</summary>
    public CommandResult Validate(IGameCommand command) => Sim.Validate(LocalPlayerId, command);

    public void SetSpeed(int speed) => Submit(new SetGameSpeedCommand(speed));

    public override void _Process(double delta)
    {
        if (Sim is null || FatalError is not null) return;
        var rate = Sim.IsPaused ? SimConstants.TicksPerSecond : Sim.TicksPerRealSecond;
        _accumulator += delta * rate;
        var ticks = (int)_accumulator;
        if (ticks > MaxCatchUpTicks)
        {
            ticks = MaxCatchUpTicks;
            _accumulator = ticks + (_accumulator - Math.Floor(_accumulator));
        }

        for (var i = 0; i < ticks; i++)
        {
            BeforeTick?.Invoke();
            try
            {
                Sim.Tick();
            }
            catch (Exception e)
            {
                FatalError = e.ToString();
                GD.PushError($"Simulation tick failed: {e}");
                return;
            }
            DrivenTicks++;
        }
        _accumulator -= ticks;
        InterpolationAlpha = Sim.IsPaused ? 1f : (float)Math.Clamp(_accumulator, 0, 1);

        if (Sim.PendingEvents.Count > 0)
        {
            foreach (var e in Sim.DrainEvents()) EventRaised?.Invoke(e);
        }
    }
}
