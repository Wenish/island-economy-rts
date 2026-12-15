using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Save;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Two-process TCP regression test. Run with tools/build/network-smoke.sh.</summary>
public sealed partial class NetworkSmoke : Node
{
    private bool _submitted;
    private double _elapsed;

    private bool _sawPing;

    public override void _Ready() => GetParent<GameRoot>().Hud.Performance.Toggle();

    public override void _Process(double delta)
    {
        try
        {
            _elapsed += delta;
            if (_elapsed > 30) throw new TimeoutException("Timed out waiting for both players' commands");
            var root = GetParent<GameRoot>();
            _sawPing |= root.Hud.Performance.HasPing;
            var driver = root.Driver;
            var host = driver.Host;
            if (LaunchOptions.DirectHost is null && LaunchOptions.DirectJoin is null)
                throw new InvalidOperationException("Network smoke requires a fresh direct match");
            if (driver.WaitingForPlayers || driver.Sim.CurrentTick < 10) return;
            var state = driver.Sim.State;
            var tier = driver.Sim.Content.Tiers[0].Id;
            bool HasRate(int id, int rate) => state.Players[id].TaxRates.TryGetValue(tier, out var value) && value == rate;
            if (!_submitted)
            {
                // Host can respond only after the guest command has crossed the socket.
                if (host != null && !HasRate(2, 110)) return;
                driver.Submit(new SetTaxRateCommand(tier, host == null ? 110 : 90));
                _submitted = true;
                return;
            }
            if (!_sawPing || !HasRate(1, 90) || !HasRate(2, 110)) return;
            if (host != null)
            {
                // Allow time for a snapshot containing both rates to reach the guest.
                if (state.Tick < 60) return;
                using var stream = new MemoryStream();
                SaveGameSerializer.Write(stream, SaveGameSerializer.CreateHeader(state, "TCP", DateTime.UtcNow), state);
                stream.Position = 0;
                var restored = SaveGameSerializer.Read(stream, driver.Sim.Content).State;
                if (!SaveGameSerializer.SerializeStateJson(state).SequenceEqual(SaveGameSerializer.SerializeStateJson(restored)))
                    throw new InvalidOperationException("Multiplayer state changed on restore");
                GD.Print($"TCP bytes sent={host.Stats.BytesSent} received={host.Stats.BytesReceived} snapshot={host.Stats.LastSnapshotBytes}");
            }
            GD.Print($"NETWORK SMOKE PASSED player={driver.LocalPlayerId} tick={driver.Sim.CurrentTick}");
            SetProcess(false);
            var tree = GetTree();
            MatchLauncher.ReturnToMenu(tree);
            tree.CreateTimer(0.4).Timeout += () => tree.Quit();
        }
        catch (Exception e)
        {
            GD.PushError(e.ToString());
            GetTree().Quit(1);
        }
    }
}
