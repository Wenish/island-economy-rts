using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Steam;

namespace IslandEconomyRTS.Client.Menu;

public sealed partial class SteamLobbyScreen : MenuScreen
{
    private readonly string? _save;
    private readonly ulong _joinId;
    private MatchConfig? _config;
    private GameSimulation? _restored;
    private SteamLobbyService _lobby = null!;
    private Label _members = null!;
    private Label _slots = null!;
    private Button _start = null!;
    private RichTextLabel _chatLog = null!;
    private bool _connected;

    public SteamLobbyScreen(string? save = null, MatchConfig? config = null, ulong joinId = 0)
    {
        _save = save;
        _config = config;
        _joinId = joinId;
    }

    public override string Title => "Steam Lobby";

    protected override void Build()
    {
        _lobby = SteamManager.GetLobby()!;
        _lobby.LobbyError += Failed;
        _lobby.LobbyEntered += Entered;
        _lobby.MembersChanged += Refresh;
        _lobby.LobbyDataChanged += Refresh;
        _lobby.MatchStarted += Connect;
        _slots = Note("");
        Body.AddChild(_slots);
        Body.AddChild(Section("Players"));
        _members = Note("Contacting Steam…");
        Body.AddChild(_members);
        BuildChat();
        _start = MenuButton("Start Match", Start);
        _start.Disabled = true;
        if (_joinId != 0)
        {
            var ready = new CheckBox { Text = "Ready" };
            ready.Toggled += _lobby.SetReady;
            Body.AddChild(ready);
            _lobby.JoinLobby(_joinId);
            return;
        }

        if (_save is not null)
        {
            try
            {
                _restored = SaveManager.Load(_save, MatchLauncher.Content);
                _config = _restored.State.Match;
                if (!_config.IsMultiplayer || _restored.State.Players[_config.HostPlayerId].SteamId != SteamManager.LocalSteamId
                    || Humans.Any(s => s.SteamId is null or 0))
                {
                    Failed("This save requires its original Steam host. For TCP saves use Direct Host.");
                    return;
                }
            }
            catch (Exception e) { Failed(e.Message); return; }
        }
        Body.AddChild(MenuButton("Invite Friends", _lobby.OpenInviteOverlay));
        Footer.AddChild(_start);
        _lobby.CreateLobby($"{SteamManager.PersonaName} · {_config!.VictoryConditionId}", Humans.Count(),
            friendsOnly: _save is not null);
    }

    // DD-078: lobby chat over Steam lobby messages, so players can talk before the match starts.
    private void BuildChat()
    {
        Body.AddChild(Section("Chat"));
        _chatLog = new RichTextLabel
        {
            BbcodeEnabled = true, ScrollFollowing = true, FitContent = false, SelectionEnabled = true,
            CustomMinimumSize = new Vector2(0, 120), SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _chatLog.AddThemeColorOverride("default_color", Palette.UiText);
        _chatLog.AppendText("[color=#8c96a0]Say hello while everyone gets ready.[/color]");
        Body.AddChild(_chatLog);
        var row = new HBoxContainer();
        var input = new LineEdit
        {
            PlaceholderText = "Type a message, Enter to send", MaxLength = IslandEconomyRTS.Networking.ProtocolConstants.MaxChatChars,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        void Send()
        {
            if (_lobby.SendChat(input.Text)) input.Clear();
        }
        input.TextSubmitted += _ => Send();
        row.AddChild(input);
        row.AddChild(MenuButton("Send", Send, "Send to everyone in the lobby"));
        Body.AddChild(row);
        _lobby.ChatReceived += ChatLine;
    }

    private void ChatLine(SteamLobbyChatLine line)
    {
        static string Escape(string s) => s.Replace("[", "[lb]");
        _chatLog.AppendText(line.IsSystem
            ? $"\n[color=#8c96a0]• {Escape(line.Text)}[/color]"
            : $"\n[b]{Escape(line.SenderName)}:[/b] {Escape(line.Text)}");
        if (!line.IsSystem && line.SenderSteamId != SteamManager.LocalSteamId) SoundFx.Play(Sfx.Click);
    }

    private IEnumerable<PlayerSlotConfig> Humans => _config!.Slots.Where(s => s.Kind == SlotKind.Human);
    private void Failed(string reason) => ShowStatus(reason);

    private void Entered(ulong id)
    {
        if (_lobby.IsOwner && _config is not null)
        {
            var slots = string.Join("\n", _config.Slots.Where(s => s.Kind is SlotKind.Ai or SlotKind.Human)
                .Select(s => $"{s.SlotIndex + 1} · {s.Name} · {s.Kind} · team {s.Team} · {s.Color}"));
            if (!_lobby.SetSlotConfig($"{GameText.MapName(MatchLauncher.Content, _config.MapId)} · {_config.VictoryConditionId}\n{slots}"))
                Failed("Failed to publish the slot list.");
        }
        Refresh();
    }

    private bool CanStart()
    {
        if (_config is null || !_lobby.IsOwner || !_lobby.AllMembersReady || Humans.Count() != _lobby.Members.Count) return false;
        return _save is null || Humans.All(s => _lobby.Members.Any(m => m.SteamId == s.SteamId));
    }

    private void Refresh()
    {
        _members.Text = string.Join("\n", _lobby.Members.OrderByDescending(m => m.IsOwner)
            .Select(m => $"{m.Name} · {(m.IsOwner ? "Host" : m.IsReady ? "Ready" : "Waiting")}"));
        _slots.Text = _lobby.GetSlotConfig();
        _start.Disabled = !CanStart();
        if (_save is not null) ShowStatus(_start.Disabled ? "Waiting for all original players to join and ready up." : "", false);
    }

    private void Start()
    {
        if (!CanStart()) return;
        var members = _lobby.Members.OrderByDescending(m => m.IsOwner).ToArray();
        if (_restored is null)
        {
            foreach (var (slot, member) in Humans.Zip(members))
            {
                slot.SteamId = member.SteamId;
                slot.Name = member.Name;
            }
        }
        SteamTransport? transport = null;
        try
        {
            var sim = _restored ?? MatchFactory.Create(MatchLauncher.Content, _config!);
            transport = SteamTransport.CreateHost(id => members.Any(m => m.SteamId == id && !m.IsOwner));
            if (!_lobby.StartMatch()) throw new InvalidOperationException("Steam could not start the match.");
            MatchLauncher.StartHost(GetTree(), sim, transport, "Steam", true);
        }
        catch (Exception e)
        {
            transport?.Dispose();
            Failed(e.Message);
        }
    }

    private void Connect(ulong host)
    {
        if (_connected || host != _lobby.OwnerSteamId || _joinId == 0) return;
        _connected = true;
        Push?.Invoke(new ConnectScreen(host));
    }

    public override void OnClosed()
    {
        _lobby.LobbyError -= Failed;
        _lobby.LobbyEntered -= Entered;
        _lobby.MembersChanged -= Refresh;
        _lobby.LobbyDataChanged -= Refresh;
        _lobby.MatchStarted -= Connect;
        _lobby.ChatReceived -= ChatLine;
        if (MatchLauncher.Current?.UsesSteamLobby != true) _lobby.LeaveLobby();
    }
}
