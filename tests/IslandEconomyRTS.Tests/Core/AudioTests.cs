using IslandEconomyRTS.Client.Audio;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Tests.Core;

public class AudioTests
{
    private static string ClientDir()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "IslandEconomyRTS.slnx"))) return Path.Combine(dir.FullName, "client");
        throw new DirectoryNotFoundException("Repository root not found.");
    }

    [Fact]
    public void Every_catalog_file_exists_on_disk()
    {
        var client = ClientDir();
        var ids = Enum.GetValues<SoundId>();
        Assert.Equal(ids.Length, SoundCatalog.All.Count);
        var files = new HashSet<string>();
        foreach (var id in ids)
        {
            var def = SoundCatalog.Get(id);
            Assert.Equal(id, def.Id);
            Assert.Equal(def.Variants, def.Paths.Count());
            foreach (var path in def.Paths)
            {
                Assert.StartsWith("res://", path);
                var file = Path.Combine(client, path["res://".Length..]);
                Assert.True(File.Exists(file), $"{id}: {file} is missing");
                Assert.True(new FileInfo(file).Length > 0, $"{id}: {file} is empty");
                Assert.True(files.Add(path), $"{path} is used twice");
            }
        }
    }

    [Fact]
    public void Volumes_are_clamped_and_zero_is_silent()
    {
        var v = new AudioVolumes(2f, -1f, float.NaN, 0.5f, 0.5f, true).Clamped();
        Assert.Equal(1f, v.Master);
        Assert.Equal(0f, v.Music);
        Assert.Equal(AudioVolumes.Default.Ambience, v.Ambience);
        Assert.Equal(-80f, AudioVolumes.ToDb(0f));
        Assert.Equal(0f, AudioVolumes.ToDb(1f), 3);
    }

    [Fact]
    public void Zooming_out_fades_details_but_keeps_combat()
    {
        Assert.Equal(1f, WorldMix.ZoomGain(SoundId.Chop, 10f));
        Assert.InRange(WorldMix.ZoomGain(SoundId.Chop, 45f), 0.1f, 0.9f);
        Assert.Equal(0f, WorldMix.ZoomGain(SoundId.Chop, 85f));
        Assert.True(WorldMix.ZoomGain(SoundId.Cannon, 85f) > 0.3f);
    }

    [Fact]
    public void Sounds_fade_with_distance_from_the_focus()
    {
        var radius = WorldMix.Radius(26f);
        Assert.Equal(1f, WorldMix.DistanceGain(0f, 26f));
        Assert.InRange(WorldMix.DistanceGain(radius * 0.6f, 26f), 0.05f, 0.95f);
        Assert.Equal(0f, WorldMix.DistanceGain(radius, 26f));
    }

    [Fact]
    public void Pause_silences_work_and_speed_keeps_pitch()
    {
        Assert.True(WorldMix.Gain(SoundId.Smithy, 0f, 20f, false) > 0f);
        Assert.Equal(0f, WorldMix.Gain(SoundId.Smithy, 0f, 20f, true));
        Assert.Equal(0f, WorldMix.Gain(SoundId.Chop, 0f, 20f, true));
        Assert.Equal(WorldMix.Pitch(1.03f, 1), WorldMix.Pitch(1.03f, 4));
    }

    [Fact]
    public void Production_loops_play_only_while_working()
    {
        var content = ContentLoader.Default;
        Assert.Equal(SoundId.Smithy, WorldMix.LoopOf(content.GetBuilding("tool_smith")));
        Assert.Equal(SoundId.Mill, WorldMix.LoopOf(content.GetBuilding("windmill")));
        Assert.Equal(SoundId.Saw, WorldMix.LoopOf(content.GetBuilding("forester")));
        Assert.Equal(SoundId.Saw, WorldMix.LoopOf(content.GetBuilding("small_shipyard")));
        Assert.Equal(SoundId.Market, WorldMix.LoopOf(content.GetBuilding("marketplace")));
        Assert.Null(WorldMix.LoopOf(content.GetBuilding("pioneer_residence")));

        var b = new BuildingState { Status = ProductionStatus.Producing };
        Assert.Equal(SoundId.Smithy, WorldMix.Playing(b, SoundId.Smithy));
        b.Status = ProductionStatus.MissingInput;
        Assert.Null(WorldMix.Playing(b, SoundId.Smithy));
        b.Construction = ConstructionState.UnderConstruction;
        Assert.Equal(SoundId.Construction, WorldMix.Playing(b, null));
        b.FireTicks = 1;
        Assert.Null(WorldMix.Playing(b, null));

        var yard = new BuildingState { Shipyard = new ShipyardState() };
        Assert.Null(WorldMix.Playing(yard, SoundId.Saw));
        yard.Shipyard.Queue.Add(new ShipBuildOrder());
        Assert.Equal(SoundId.Saw, WorldMix.Playing(yard, SoundId.Saw));
        Assert.Equal(SoundId.Market, WorldMix.Playing(new BuildingState(), SoundId.Market));
    }

    [Fact]
    public void Ambience_follows_the_view_time_and_weather()
    {
        var land = new AmbienceScene(0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, 26f);
        Assert.True(AmbienceMix.Level(SoundId.Sea, land with { Water = 1f }) > AmbienceMix.Level(SoundId.Sea, land));
        Assert.True(AmbienceMix.Level(SoundId.Birds, land) > 0.5f);
        Assert.Equal(0f, AmbienceMix.Level(SoundId.Gulls, land));
        Assert.Equal(0f, AmbienceMix.Level(SoundId.Crickets, land));
        var night = land with { Night = 1f };
        Assert.Equal(0f, AmbienceMix.Level(SoundId.Birds, night));
        Assert.True(AmbienceMix.Level(SoundId.Crickets, night) > 0.5f);
        Assert.True(AmbienceMix.Level(SoundId.Forest, land with { Forest = 1f }) > 0.5f);
        Assert.True(AmbienceMix.Level(SoundId.City, land with { City = 1f }) > 0.5f);
        Assert.True(AmbienceMix.Level(SoundId.Harbour, land with { Harbour = 1f }) > 0.5f);
        Assert.True(AmbienceMix.Level(SoundId.Rain, land with { Rain = 0.7f }) > 0.5f);
        var shore = land with { Shore = 1f };
        Assert.True(AmbienceMix.Level(SoundId.Gulls, shore) > 0.5f);
        Assert.True(AmbienceMix.Level(SoundId.Birds, shore) < AmbienceMix.Level(SoundId.Birds, land));
        Assert.Equal(0f, AmbienceMix.Level(SoundId.Gulls, shore with { Night = 1f }));
        Assert.Equal(0f, AmbienceMix.Level(SoundId.Gulls, shore with { Zoom = 84f }));
        var storm = land with { Rain = 1f, Storm = 1f, Wind = 3.2f };
        Assert.Equal(1f, AmbienceMix.Level(SoundId.Storm, storm));
        Assert.Equal(0f, AmbienceMix.Level(SoundId.Birds, storm));
        Assert.Equal(0f, AmbienceMix.Level(SoundId.Gulls, storm with { Shore = 1f }));
        foreach (var layer in AmbienceMix.Layers)
        {
            Assert.True(SoundCatalog.Get(layer).Loop);
            Assert.Equal(AudioBus.Ambience, SoundCatalog.Get(layer).Bus);
            Assert.InRange(AmbienceMix.Level(layer, storm with { Water = 0.5f, City = 1f, Harbour = 1f, Forest = 1f, Shore = 1f }), 0f, 1f);
        }
    }

    [Fact]
    public void Limiter_caps_each_kind_and_keeps_cooldowns()
    {
        var limiter = new VoiceLimiter();
        var max = WorldMix.Of(SoundId.Chop).Voices;
        var now = 0.0;
        for (var i = 0; i < max; i++, now += 1)
            Assert.True(limiter.Acquire(SoundId.Chop, now, 0.5f) >= 0);
        Assert.Equal(-1, limiter.Acquire(SoundId.Chop, now, 0.5f));
        Assert.Equal(max, limiter.Count(SoundId.Chop));

        Assert.True(limiter.Acquire(SoundId.Cannon, now, 0.5f, 1) >= 0);
        Assert.Equal(-1, limiter.Acquire(SoundId.Cannon, now + 0.01, 0.5f, 1));
        limiter.Expire(now + 2);
        Assert.Equal(0, limiter.Count(SoundId.Cannon));
        Assert.Equal(-1, limiter.Acquire(SoundId.Sword, now + 2, 0f));
    }

    [Fact]
    public void Full_pool_gives_way_to_more_important_sounds()
    {
        var limiter = new VoiceLimiter(2);
        Assert.True(limiter.Acquire(SoundId.Chop, 0, 0.5f) >= 0);
        Assert.True(limiter.Acquire(SoundId.Pickaxe, 0, 0.5f) >= 0);
        Assert.Equal(-1, limiter.Acquire(SoundId.Cargo, 0, 0.5f));
        var slot = limiter.Acquire(SoundId.Cannon, 0, 0.5f);
        Assert.True(slot >= 0);
        Assert.Equal(SoundId.Cannon, limiter.SoundAt(slot));
        Assert.Equal(2, limiter.Active);
        limiter.Release(slot);
        Assert.Equal(1, limiter.Active);
        Assert.Equal(16, new VoiceLimiter().Capacity);
    }

    [Fact]
    public void Events_map_to_cues_for_the_local_player()
    {
        SoundId? Cue(SimEventType type, int who = 1, int entity = 0, string? message = null, bool won = false) =>
            EventCues.Of(new SimEvent(0, type, who) { EntityId = entity, Message = message }, 1, won);

        Assert.Equal(SoundId.Urgent, Cue(SimEventType.AiInvasionLaunched));
        Assert.Equal(SoundId.Urgent, Cue(SimEventType.DiplomacyChanged, message: nameof(DiplomaticStatus.War)));
        Assert.Null(Cue(SimEventType.DiplomacyChanged, message: nameof(DiplomaticStatus.Peace)));
        Assert.Equal(SoundId.Warning, Cue(SimEventType.RouteWarning));
        Assert.Equal(SoundId.Unlock, Cue(SimEventType.MonumentUnlocked));
        Assert.Equal(SoundId.Fire, Cue(SimEventType.BuildingCaughtFire));
        Assert.Equal(SoundId.Plague, Cue(SimEventType.PlagueOutbreak));
        Assert.Null(Cue(SimEventType.BuildingCaughtFire, who: 2));
        Assert.Equal(SoundId.Defeat, Cue(SimEventType.PlayerDefeated));
        Assert.Equal(SoundId.Victory, Cue(SimEventType.MatchEnded, 0, 1, won: true));
        Assert.Equal(SoundId.Defeat, Cue(SimEventType.MatchEnded, 0, 2));
        Assert.Null(EventCues.Of(new SimEvent(0, SimEventType.MatchEnded, 0) { EntityId = 1 }, 0));
    }
}
