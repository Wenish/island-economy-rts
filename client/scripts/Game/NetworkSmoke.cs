using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Networking;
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

    private const string ReconnectChat = "back after reconnect";
    private int _reconnectPhase;
    private bool _sawHold, _chatAfterReconnect;
    private ClientSession? _dropped;

    // DD-078: guest kills its socket, the reconnect overlay takes the slot back, then a command and a chat line must
    // cross in both directions. The host must have paused (PauseAndWait) and resumed.
    private void ProcessReconnect(SimDriver driver)
    {
        var tier = driver.Sim.Content.Tiers[0].Id;
        bool HasRate(int rate) => driver.Sim.State.Players[2].TaxRates.TryGetValue(tier, out var value) && value == rate;
        if (driver.Host is { } host)
        {
            if (_reconnectPhase == 1)
            {
                if (!_sawHold || host.IsHoldingForReconnect || !HasRate(120) || !_chatAfterReconnect) return;
                if (host.Presence.FirstOrDefault(p => p.PlayerId == 2)?.State != PresenceState.Connected)
                    throw new InvalidOperationException("Guest slot not connected after reconnect");
                GD.Print($"NETWORK RECONNECT PASSED player=1 tick={driver.Sim.CurrentTick}");
                _reconnectPhase = 2;
            }
            // Stay up until the guest (which leaves at tick 100) is done.
            if (driver.Sim.CurrentTick >= 120) Finish(0.4);
            return;
        }
        var guest = driver.Client!;
        if (_reconnectPhase == 1)
        {
            _dropped = guest;
            GD.Print("Guest dropping its connection");
            MatchLauncher.Current!.Transport!.Dispose();
            _reconnectPhase = 2;
            return;
        }
        if (ReferenceEquals(guest, _dropped) || guest.State != ClientConnectionState.Connected || guest.PlayerId != 2) return;
        if (_reconnectPhase == 2)
        {
            GD.Print("Guest reconnected to its slot");
            driver.Submit(new SetTaxRateCommand(tier, 120));
            driver.SendChat(ChatChannel.All, 0, ReconnectChat);
            _reconnectPhase = 3;
            return;
        }
        // Tick 100 guarantees the host already ran its own checks at tick 80 or later.
        if (!HasRate(120) || driver.Sim.CurrentTick < 100) return;
        GD.Print($"NETWORK RECONNECT PASSED player=2 tick={driver.Sim.CurrentTick}");
        Finish(0.4);
    }

    private long? _spectatorSeenAt;
    private long _spectatorStartTick = -1;

    // DD-079: the third process joined the running match as a spectator: it must follow the host's ticks, see both
    // players and have its orders refused.
    private void ProcessSpectator(SimDriver driver, ClientSession watcher)
    {
        if (watcher.MemberId < ProtocolConstants.MemberIdBase) throw new InvalidOperationException("Spectator without member id");
        if (_spectatorStartTick < 0)
        {
            _spectatorStartTick = driver.Sim.CurrentTick;
            var tier = driver.Sim.Content.Tiers[0].Id;
            watcher.SubmitCommand(new SetTaxRateCommand(tier, 130));
            return;
        }
        if (driver.Sim.State.Players.Count < 2 || driver.Sim.CurrentTick < _spectatorStartTick + 30) return;
        if (driver.Sim.State.Players.Values.Any(p => p.TaxRates.Values.Contains(130)))
            throw new InvalidOperationException("Spectator command changed the match");
        GD.Print($"NETWORK SPECTATOR PASSED member={watcher.MemberId} tick={driver.Sim.CurrentTick}");
        Finish(0.4);
    }

    private UI.Kit.ModalDialog? _question;
    private long _askedAt = -1;

    /// <summary>DD-118: host and guest are asked on their own while the match runs on, and each has an own guide.</summary>
    private void CheckGuideQuestion(GameRoot root)
    {
        var guide = root.Hud.Guide;
        var tick = root.Driver.Sim.CurrentTick;
        if (_askedAt < 0)
        {
            if (!guide.IsNewMatch || guide.Active) throw new InvalidOperationException("The guide would not ask in this new match");
            _askedAt = tick;
            _question = root.GetNode<MatchControls>("UI/MatchControls").AskForGuide();
            return;
        }
        if (_question is null || tick < _askedAt + 5) return; // the match runs on behind the question
        _question._Input(new InputEventKey { Keycode = Key.Enter, Pressed = true });
        _question = null;
        var ship = root.Driver.Sim.State.Ships.TryGetValue(guide.Target.Entity, out var s) ? s.OwnerId : 0;
        if (guide.Progress?.Current != UI.Guide.GuideStep.Settle || ship != root.Driver.LocalPlayerId) throw new InvalidOperationException("The guide does not start with the own ship");
        guide.Stop();
        GD.Print($"NETWORK GUIDE PASSED player={root.Driver.LocalPlayerId}");
    }

    private void Finish(double quitDelay)
    {
        SetProcess(false);
        var tree = GetTree();
        MatchLauncher.ReturnToMenu(tree);
        tree.CreateTimer(quitDelay).Timeout += () => tree.Quit();
    }

    public override void _Ready()
    {
        var root = GetParent<GameRoot>();
        root.Hud.Performance.Toggle();
        root.Driver.ChatReceived += m => _chatAfterReconnect |= m.SenderPlayerId == 2 && m.Text == ReconnectChat;
    }

    public override void _Process(double delta)
    {
        try
        {
            _elapsed += delta;
            if (_elapsed > 30) throw new TimeoutException("Timed out waiting for both players' commands");
            var root = GetParent<GameRoot>();
            _sawHold |= root.Driver.Host?.IsHoldingForReconnect == true;
            if (_reconnectPhase > 0)
            {
                ProcessReconnect(root.Driver);
                return;
            }
            if (root.Driver.Client is { IsSpectator: true } watcher)
            {
                ProcessSpectator(root.Driver, watcher);
                return;
            }
            var overlay = root.Hud.Performance;
            _sawPing |= overlay.HasPing;
            _sawTraffic |= overlay.HasTraffic;
            _sawJitter |= overlay.HasJitter;
            var driver = root.Driver;
            var host = driver.Host;
            if (LaunchOptions.DirectHost is null && LaunchOptions.DirectJoin is null)
                throw new InvalidOperationException("Network smoke requires a fresh direct match");
            if (driver.WaitingForPlayers || driver.Sim.CurrentTick < 10) return;
            CheckGuideQuestion(root);
            // Noted from the start: a quick spectator has left again before the other checks are through.
            if (host is not null && host.Spectators.Any()) _spectatorSeenAt ??= driver.Sim.CurrentTick;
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
            var guestRateSeen = HasRate(2, 110) || (LaunchOptions.NetworkReconnect && HasRate(2, 120));
            if (_question is not null || !_sawPing || !_sawTraffic || !_sawJitter || !HasRate(1, 90) || !guestRateSeen) return;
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
            if (host != null && LaunchOptions.NetworkSpectator)
            {
                // Keep the match running until the spectator saw it advance (it leaves on its own).
                if (_spectatorSeenAt is null || state.Tick < _spectatorSeenAt + 60) return;
                GD.Print($"NETWORK SPECTATOR HOSTED since tick {_spectatorSeenAt}");
            }
            if (LaunchOptions.ScreenshotPath is { } path && DisplayServer.GetName() != "headless")
            {
                using var image = GetViewport().GetTexture().GetImage();
                if (image.SavePng(path) != Error.Ok) throw new System.IO.IOException("Could not save network smoke screenshot");
            }
            // DD-120: both sides have to draw the same looks. Only what stood at the start, the two processes stop at different ticks.
            var (seen, looks) = (0, 17);
            foreach (var b in state.Buildings.Values.Where(b => b.PlacedTick == 0).OrderBy(b => b.Id))
                foreach (var kind in new[] { "pioneer", "settler", "citizen", "merchant", "aristocrat" })
                    (seen, looks) = (seen + 1, unchecked(looks * 31 + World.BuildingMeshFactory.VariantOf($"building_{kind}_residence", b)));
            GD.Print($"NETWORK LOOKS {seen} {looks}");
            GD.Print("F7 measured ping, jitter and bidirectional traffic");
            GD.Print($"NETWORK SMOKE PASSED player={driver.LocalPlayerId} tick={driver.Sim.CurrentTick}");
            if (LaunchOptions.NetworkReconnect)
            {
                _reconnectPhase = 1;
                _elapsed = 0;
                return;
            }
            Finish(0.4);
        }
        catch (Exception e)
        {
            GD.PushError(e.ToString());
            GetTree().Quit(1);
        }
    }
}
