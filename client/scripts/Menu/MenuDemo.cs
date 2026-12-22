using System.Text.Json;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Steam;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Fixed sample data for dev screenshots (<see cref="MenuShots"/>): saves, lobbies, recent hosts and records,
/// so every menu frame can be compared with the design without a Steam session or real saves. Screens read it only
/// while <see cref="Active"/> is set and then skip actions that would touch files or the network.</summary>
public static class MenuDemo
{
    /// <summary>True while the screenshot run is active.</summary>
    public static bool Active { get; set; }

    private const string Isles = "proc_isles_g5_fair_ns_4_48213_a_sl";
    private const string IslesRandom = "proc_isles_g5_rand_rc_3_7731_a_tm";
    private static readonly DateTime Now = DateTime.UtcNow;

    public static List<SaveEntry> Saves() =>
    [
        Save("Harbour of Tidewater", Isles, 2.4, 0.1, false, 312_000, "economic_skirmish", 1840, 21_450, 3),
        Save("Autosave 1", Isles, 2.3, 0.4, true, 298_000, "economic_skirmish", 1712, 19_300, 3),
        Save("Spice route attempt", "archipelago_01", 30, 1.6, false, 142_000, "continuous", 820, 8_900, 2),
        Save("Long night with pirates and a much too long save name", IslesRandom, 74, 4.2, false, 96_000, "continuous", 410, 5_200, 1),
        Save("Friday coop", Isles, 26, 2.7, false, 205_000, "economic_skirmish", 1220, 14_000, 2, multiplayer: true),
        new SaveEntry("demo/old.iesave", "Old harbour.iesave", null, Now.AddDays(-40), "Saved with version 0.0.0. This version cannot read it.", false),
    ];

    private static SaveEntry Save(string name, string map, double hoursAgo, double hoursPlayed, bool auto, long seed, string victory,
        int residents, int coins, int settlements, bool multiplayer = false)
    {
        var header = new SaveHeader
        {
            FormatVersion = 18,
            GameVersion = SaveGameSerializer.GameVersion,
            MapId = map,
            Tick = (long)(hoursPlayed * 3600 * 20),
            CreatedUtc = Now.AddHours(-hoursAgo),
            SaveName = name,
            IsMultiplayer = multiplayer,
            Seed = (ulong)seed,
            VictoryConditionId = victory,
            Players =
            [
                Player(1, AppSettings.PlayerName is { Length: > 0 } n ? n : "Jonas", false, "#3070C0", residents, coins, settlements),
                multiplayer ? Player(2, "Mara", false, "#C04030", residents * 4 / 5, coins / 2, 2) : Player(2, "Lady Leona", true, "#C04030", residents * 3 / 4, coins / 3, 2),
                Player(3, "Sir Fenwick", true, "#D0A030", residents / 2, coins / 4, 1),
            ],
        };
        return new SaveEntry($"demo/{name}.iesave", name + ".iesave", header, header.CreatedUtc, null, auto);
    }

    private static SaveHeaderPlayer Player(int id, string name, bool ai, string color, int residents, int coins, int settlements) => new()
    {
        Id = id,
        Name = name,
        IsAi = ai,
        SlotIndex = id - 1,
        Color = color,
        AiDifficultyId = ai ? "medium" : null,
        Treasury = coins,
        Settlements = settlements,
        Population =
        [
            new SaveHeaderTier { TierId = "pioneers", Residents = residents * 3 / 10 },
            new SaveHeaderTier { TierId = "settlers", Residents = residents * 5 / 10 },
            new SaveHeaderTier { TierId = "citizens", Residents = residents * 2 / 10 },
        ],
    };

    public static List<SteamLobbyInfo> Lobbies() =>
    [
        Lobby(1, "Relaxed builders, no rush", 11, Isles, "economic_skirmish", 2, 4, "1:Mara;2:Tomasz;3:(free);4:(free)", 34),
        Lobby(2, "Friday coop", 12, "archipelago_01", "continuous", 1, 2, "1:Ben;2:(free)", 58),
        Lobby(3, "Pirate coast, hard AI", 13, IslesRandom, "continuous", 3, 3, "1:Ilka;2:Ruben;3:Sam", 112),
        Lobby(4, "Old friends", 14, Isles, "economic_skirmish", 1, 4, "1:Henrik;2:(free);3:(free);4:(free)", 140, "0.0.0"),
    ];

    private static SteamLobbyInfo Lobby(ulong id, string name, ulong host, string map, string victory, int seated, int slots, string seats,
        int ping, string? version = null)
    {
        var config = new MatchConfig
        {
            MapId = map,
            VictoryConditionId = victory,
            IsMultiplayer = true,
            Slots = Enumerable.Range(0, slots).Select(i => new PlayerSlotConfig
            {
                SlotIndex = i,
                Color = MatchConfigs.PlayerColors[i % MatchConfigs.PlayerColors.Length],
            }).ToList(),
        };
        var json = JsonSerializer.Serialize(config, SaveGameSerializer.JsonOptions);
        var gameVersion = version ?? SaveGameSerializer.GameVersion;
        return new SteamLobbyInfo(id, name, host, seated, 8, 0, "", gameVersion, SteamLobbyService.StateLobby, "", "", "new",
            seated, slots, seats, json, version is null ? null : $"Host runs version {version}", ping);
    }

    public static string HostName(SteamLobbyInfo m) => m.HostSteamId switch
    {
        11 => "Mara",
        12 => "Ben",
        13 => "Ilka",
        _ => "Henrik",
    };

    public static List<RecentHost> RecentHosts()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        return
        [
            new RecentHost("192.168.1.20", 27960, "Mara", now - 3600 * 26),
            new RecentHost("game.example.net", 27961, "Tomasz", now - 3600 * 24 * 6),
        ];
    }

    public static List<LeaderboardEntry> Records() =>
    [
        new("Jonas", 48_210, Isles, 1, 3 * 3600 + 812, true, "2026-12-18"),
        new("Jonas", 31_905, "archipelago_01", 2, 2 * 3600 + 95, false, "2026-12-11"),
        new("Jonas", 12_400, IslesRandom, 3, 3600 + 1200, false, "2026-12-02"),
    ];

    // ---- Lobby (frames 07 to 10) -----------------------------------------------------------------------

    private static string Me => AppSettings.PlayerName is { Length: > 0 } n ? n : "Jonas";

    /// <summary>Settings of the demo lobby: generated fair map, seed 48213, three humans, one AI, one open slot.</summary>
    public static MatchConfig LobbyConfig()
    {
        var config = new MatchConfig
        {
            MapId = "proc_isles_g5_fair_ns_5_48213_a_sl",
            Seed = 48213,
            VictoryConditionId = "economic_skirmish",
            IsMultiplayer = true,
            HostPlayerId = 1,
        };
        for (var i = 0; i < 10; i++)
        {
            config.Slots.Add(new PlayerSlotConfig
            {
                SlotIndex = i,
                Kind = i switch { 3 => SlotKind.Ai, < 5 => SlotKind.Human, _ => SlotKind.Closed },
                Name = i == 3 ? "Admiral Hood" : $"Player {i + 1}",
                Color = MatchConfigs.PlayerColors[i],
                Team = i + 1,
                AiDifficultyId = "medium",
            });
        }
        return config;
    }

    /// <summary>Members of the demo lobby and who is host and who is "you" (host view: you host, guest view: you are Mara).</summary>
    public static (List<LobbyMemberEntry> Members, int Host, int Me) LobbyMembers(bool guest)
    {
        var members = new List<LobbyMemberEntry>
        {
            new(1000, Me, 0, 0, true),
            new(1001, "Mara", 1, 38, !guest),
            new(1002, "Teun", 2, guest ? 72 : 94, guest),
            new(1003, "Lina", -1, 61),
        };
        return (members, 1000, guest ? 1001 : 1000);
    }

    /// <summary>Chat lines (name null = system line) with the sender's slot.</summary>
    public static List<(string? Name, int Slot, string Text)> LobbyChat(bool guest) =>
    [
        (null, -1, guest ? "You joined and took slot 2." : "Mara joined and took slot 2."),
        (null, -1, "Teun joined and took slot 3."),
        (guest ? Me : "Mara", guest ? 0 : 1, guest ? "Welcome, map is fair this time" : "Fair map please, last time I spawned next to the pirates"),
        ("Teun", 2, "brb 2 min, grabbing coffee"),
        (null, -1, "Lina joined as spectator."),
    ];
}
