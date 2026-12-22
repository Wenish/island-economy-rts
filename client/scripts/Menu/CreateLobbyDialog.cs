using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Networking;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Create lobby dialog (frame 03). Replaces Create Steam lobby, Host direct match and Join saved match:
/// new match or continue a saved multiplayer match (saved players get their old slot back), who can join (Steam
/// public, Steam friends only, Direct connect), lobby name or port, max. connections 2 to 16 with a tooltip. The body
/// scrolls, title and buttons stay. Primary Create lobby (Host lobby for a saved match).</summary>
public static class CreateLobbyDialog
{
    private enum Access { SteamPublic, SteamFriends, Direct }

    /// <summary>Opens the dialog. <paramref name="push"/> opens the lobby screen.</summary>
    public static ModalDialog Open(Action<MenuScreen> push)
    {
        var steam = SteamManager.IsRunning || MenuDemo.Active;
        var dialog = new ModalDialog("Create lobby", 640);
        var body = dialog.Body;
        body.AddThemeConstantOverride("separation", 0);

        // Match: new or saved.
        body.AddChild(Ui.Overline("Match"));
        body.AddChild(Ui.Gap(0, 8));
        var kind = new SegmentedControl(new[] { "New match", "Continue saved match" });
        body.AddChild(kind);
        body.AddChild(Ui.Gap(0, 8));
        var newNote = Ui.Paragraph("Map and rules are set in the lobby. Players can join while you configure.", TextStyle.Small, UiTokens.Text3);
        body.AddChild(newNote);
        var savedBox = Ui.VBox(UiTokens.S4);
        savedBox.Visible = false;
        body.AddChild(savedBox);
        var saves = (MenuDemo.Active ? MenuDemo.Saves() : SaveManager.List(MatchLauncher.Content)).Where(e => e.Header?.IsMultiplayer == true).ToList();
        string? savePath = null;
        var saveGroup = new ButtonGroup();
        savedBox.AddChild(Ui.Paragraph("Saved players get their old slot back when they join. Settings come from the save.", TextStyle.Small, UiTokens.Text3));
        savedBox.AddChild(Ui.Gap(0, 4));
        if (saves.Count == 0)
            savedBox.AddChild(Ui.Paragraph("No multiplayer saves yet. The host saves a running match from the match menu.", TextStyle.Secondary, UiTokens.Text2));
        var savedList = new ScrollRegion(UiTokens.S4) { CustomMinimumSize = new Vector2(0, Math.Min(saves.Count, 4) * 52) };
        if (saves.Count > 0) savedBox.AddChild(savedList);
        KitButton? primary = null;
        Action? refresh = null;
        foreach (var e in saves)
        {
            var row = Ui.Row("", 48);
            row.ToggleMode = true;
            row.ButtonGroup = saveGroup;
            var line = Ui.HBox(UiTokens.S12);
            line.MouseFilter = Control.MouseFilterEnum.Ignore;
            line.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            line.OffsetLeft = 16; line.OffsetRight = -16;
            var players = e.Header!.Players.Count(p => !p.IsAi);
            var name = Ui.Text($"{e.DisplayName}, {players} player{(players == 1 ? "" : "s")}", TextStyle.BodyStrong, e.Compatible ? UiTokens.Text : UiTokens.Text3, ellipsis: true);
            name.MouseFilter = Control.MouseFilterEnum.Ignore;
            line.AddChild(name);
            var note = Ui.Text(e.Compatible ? MenuText.Saved(e.Header.CreatedUtc) : "Cannot load", TextStyle.Small, e.Compatible ? UiTokens.Text3 : UiTokens.DangerLabel);
            note.MouseFilter = Control.MouseFilterEnum.Ignore;
            line.AddChild(note);
            row.AddChild(line);
            if (!e.Compatible) row.DisabledReason = e.Error ?? "This save cannot be loaded.";
            var path = e.Path;
            row.Pressed += () => { savePath = path; refresh?.Invoke(); };
            savedList.Content.AddChild(row);
        }

        // Who can join.
        body.AddChild(Ui.Gap(0, 24));
        body.AddChild(Ui.Overline("Who can join"));
        body.AddChild(Ui.Gap(0, 8));
        var group = RadioCard.Group();
        var port = AppSettings.DirectPort;
        var cards = new[]
        {
            new RadioCard("Steam, public", steam ? "Listed in the lobby browser for everyone with your game version." : "Steam is not running.", group, steam),
            new RadioCard("Steam, friends only", steam ? "Only your Steam friends see it. Invite through the Steam overlay." : "Steam is not running.", group),
            new RadioCard("Direct connect (LAN or IP)", $"No Steam needed. Players enter your address. Port {port}.", group, !steam),
        };
        var radios = Ui.VBox(UiTokens.S8);
        foreach (var c in cards) radios.AddChild(c);
        if (!steam) { cards[0].Disabled = true; cards[1].Disabled = true; }
        body.AddChild(radios);

        // Name or port, max connections.
        body.AddChild(Ui.Gap(0, 24));
        var fields = Ui.HBox(UiTokens.S24);
        var nameCol = Ui.VBox(UiTokens.S8);
        nameCol.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        nameCol.AddChild(Ui.Overline("Lobby name"));
        var lobbyName = Ui.Input("", $"{(SteamManager.PersonaName is { Length: > 0 } p ? p : "Player")}'s match", 48);
        nameCol.AddChild(lobbyName);
        var portCol = Ui.VBox(UiTokens.S8);
        portCol.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        portCol.AddChild(Ui.Overline("Port"));
        var portRow = Ui.HBox(UiTokens.S12);
        var portInput = Ui.Input(port.ToString(CultureInfo.InvariantCulture), "27960", 5);
        portInput.SizeFlagsHorizontal = Control.SizeFlags.Fill;
        portInput.CustomMinimumSize = new Vector2(140, UiTokens.InputHeight);
        portRow.AddChild(portInput);
        portRow.AddChild(Ui.Info("Port", "Network port your PC listens on. Players need the same port when they connect.",
            "Default 27960. TCP, unencrypted. Forward it on your router for players outside your network."));
        portRow.GetChild<Control>(1).SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        portCol.AddChild(portRow);
        var portError = Ui.Text("", TextStyle.Small, UiTokens.DangerLabel);
        portError.Visible = false;
        portCol.AddChild(portError);
        fields.AddChild(nameCol);
        fields.AddChild(portCol);
        var maxCol = Ui.VBox(UiTokens.S8);
        maxCol.AddChild(Ui.Overline("Max. connections"));
        var maxRow = Ui.HBox(UiTokens.S12);
        var max = new Stepper(ProtocolConstants.MinConnections, ProtocolConstants.MaxConnections, 8, width: 120);
        maxRow.AddChild(max);
        var info = Ui.Info("Max. connections", "Total network seats: players in slots, spectators and you. Player slots are set by the map in the lobby.",
            "Cannot go below the current member count.");
        info.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        maxRow.AddChild(info);
        maxCol.AddChild(maxRow);
        fields.AddChild(maxCol);
        body.AddChild(fields);

        Access Selected() => cards[1].ButtonPressed ? Access.SteamFriends : cards[2].ButtonPressed ? Access.Direct : Access.SteamPublic;

        void Refresh()
        {
            var saved = kind.Selected == 1;
            newNote.Visible = !saved;
            savedBox.Visible = saved;
            var direct = Selected() == Access.Direct;
            nameCol.Visible = !direct;
            portCol.Visible = direct;
            if (primary is null) return;
            primary.Text = saved ? "Host lobby" : "Create lobby";
            primary.DisabledReason = saved && savePath is null ? (saves.Count == 0 ? "There is no multiplayer save yet." : "Pick a saved match first.") : null;
        }

        void Create()
        {
            var access = Selected();
            var mode = access == Access.Direct ? MatchSetupMode.DirectHost : MatchSetupMode.SteamHost;
            var p = port;
            if (access == Access.Direct)
            {
                if (!int.TryParse(portInput.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out p) || p is < 1024 or > 65535)
                {
                    Ui.SetError(portInput, true);
                    portError.Text = "Enter a port from 1024 to 65535.";
                    portError.Visible = true;
                    return;
                }
                AppSettings.DirectPort = p;
                AppSettings.Save();
            }
            void Setup(MatchSetupScreen s)
            {
                s.LobbyName = lobbyName.Text.Trim();
                s.FriendsOnly = access == Access.SteamFriends;
                s.InitialMaxConnections = max.Value;
            }
            if (MenuDemo.Active) { dialog.Close(); return; }
            if (kind.Selected == 1 && savePath is not null)
            {
                var (screen, error) = DirectConnect.SaveLobby(savePath, mode, p, Setup);
                if (screen is null)
                {
                    portError.Text = error ?? "The save could not be opened.";
                    portError.Visible = true;
                    return;
                }
                dialog.Close();
                push(screen);
                return;
            }
            var lobby = new MatchSetupScreen(mode, p);
            Setup(lobby);
            dialog.Close();
            push(lobby);
        }

        refresh = Refresh;
        kind.SelectionChanged += _ => Refresh();
        foreach (var c in cards) c.Toggled += _ => Refresh();
        portInput.TextChanged += _ => { Ui.SetError(portInput, false); portError.Visible = false; };
        dialog.SetCancel("Cancel");
        primary = dialog.SetPrimary("Create lobby", Create);
        primary.CustomMinimumSize = new Vector2(220, primary.CustomMinimumSize.Y);
        Refresh();
        return dialog.Open();
    }
}
