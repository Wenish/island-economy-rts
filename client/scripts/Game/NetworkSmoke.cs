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

    private bool _sawPing, _sawTraffic, _sawJitter;
    private int _shipId;
    private Vector2 _origin, _lastPosition;
    private ulong _sent, _lastMotion;
    private ulong _longestGap;

    // Observe the rendered transform, excluding the purely cosmetic bob on the vertical axis.
    private bool MeasureMovement(GameRoot root)
    {
        var driver = root.Driver;
        var now = Time.GetTicksMsec();
        if (_shipId == 0)
        {
            var ship = driver.Sim.State.Ships.Values.First(s => s.OwnerId == driver.LocalPlayerId);
            _shipId = ship.Id;
            var origin = root.Ships.GetShipPosition(ship.Id)!.Value;
            _origin = _lastPosition = new Vector2(origin.X, origin.Z);
            foreach (var offset in new[] { Vector3.Right, Vector3.Left, Vector3.Forward, Vector3.Back })
            {
                var target = origin + offset * 8;
                var command = new MoveShipCommand([ship.Id], target.X, target.Z);
                if (!driver.Validate(command).Success) continue;
                _sent = Time.GetTicksMsec();
                if (!root.Actions.MoveShips([ship.Id], target, false)) throw new InvalidOperationException("Move failed");
                return false;
            }
            throw new InvalidOperationException("No reachable ship target");
        }
        var point = root.Ships.GetShipPosition(_shipId)!.Value;
        var position = new Vector2(point.X, point.Z);
        if (position.DistanceSquaredTo(_lastPosition) > 1e-10f)
        {
            if (_lastMotion == 0) GD.Print($"Guest first motion {now - _sent} ms");
            _lastMotion = now;
            _lastPosition = position;
        }
        if (_lastMotion == 0) return false;
        _longestGap = Math.Max(_longestGap, now - _lastMotion);
        if (now - _sent < 850) return false;
        var confirmed = driver.Sim.State.Ships[_shipId];
        if (_origin.DistanceSquaredTo(new Vector2((float)confirmed.X, (float)confirmed.Y)) < 1e-6f)
            throw new InvalidOperationException("Host did not confirm guest ship movement");
        GD.Print($"Guest longest stationary interval after first motion {_longestGap} ms");
        return true;
    }

    public override void _Ready() => GetParent<GameRoot>().Hud.Performance.Toggle();

    public override void _Process(double delta)
    {
        try
        {
            _elapsed += delta;
            if (_elapsed > 30) throw new TimeoutException("Timed out waiting for both players' commands");
            var root = GetParent<GameRoot>();
            var overlay = root.Hud.Performance;
            _sawPing |= overlay.HasPing;
            _sawTraffic |= overlay.HasTraffic;
            _sawJitter |= overlay.HasJitter;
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
                if (host == null && !MeasureMovement(root)) return;
                // Host can respond only after the guest command has crossed the socket.
                if (host != null && !HasRate(2, 110)) return;
                driver.Submit(new SetTaxRateCommand(tier, host == null ? 110 : 90));
                _submitted = true;
                return;
            }
            if (!_sawPing || !_sawTraffic || !_sawJitter || !HasRate(1, 90) || !HasRate(2, 110)) return;
            if (host != null)
            {
                // Leave time for both peers to receive two pongs and measure jitter.
                if (state.Tick < 80) return;
                using var stream = new MemoryStream();
                SaveGameSerializer.Write(stream, SaveGameSerializer.CreateHeader(state, "TCP", DateTime.UtcNow), state);
                stream.Position = 0;
                var restored = SaveGameSerializer.Read(stream, driver.Sim.Content).State;
                if (!SaveGameSerializer.SerializeStateJson(state).SequenceEqual(SaveGameSerializer.SerializeStateJson(restored)))
                    throw new InvalidOperationException("Multiplayer state changed on restore");
                GD.Print($"TCP bytes sent={host.Stats.BytesSent} received={host.Stats.BytesReceived} snapshot={host.Stats.LastSnapshotBytes}");
            }
            if (driver.Client is { } guest)
            {
                if (state.Tick < 55) return; // Includes the first periodic checksum.
                if (guest.ReplaySteps == 0 || guest.ResyncRequests != 0 || guest.Stats.SnapshotsReceived != 1 ||
                    !ReferenceEquals(driver.Sim, guest.Replica))
                    throw new InvalidOperationException("Expected uninterrupted hybrid replay on guest");
                GD.Print($"Guest replay steps={guest.ReplaySteps} snapshots={guest.Stats.SnapshotsReceived} resyncs={guest.ResyncRequests}");
            }
            if (LaunchOptions.ScreenshotPath is { } path && DisplayServer.GetName() != "headless")
            {
                using var image = GetViewport().GetTexture().GetImage();
                if (image.SavePng(path) != Error.Ok) throw new System.IO.IOException("Could not save network smoke screenshot");
            }
            GD.Print("F7 measured ping, jitter and bidirectional traffic");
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
