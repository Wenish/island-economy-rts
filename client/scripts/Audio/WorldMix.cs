using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.Audio;

/// <summary>How a sound behaves in the world.</summary>
/// <param name="Voices">Most voices of this sound at the same time.</param>
/// <param name="Priority">Higher ones take a voice from lower ones when all are busy.</param>
/// <param name="Gain">Level of this sound against the other world sounds.</param>
/// <param name="Cooldown">Shortest seconds between two starts.</param>
/// <param name="Far">What is left of it when zoomed far out.</param>
/// <param name="Work">Silenced while the game is paused.</param>
public readonly record struct WorldVoice(int Voices, int Priority, float Gain, float Cooldown, float Far, bool Work);

/// <summary>Godot-free mixing of the sounds in the world (DD-135): limits per kind, fading with zoom and distance, pause.</summary>
public static class WorldMix
{
    /// <summary>Zoom up to which details are fully there, and from which they are at their lowest.</summary>
    public const float NearZoom = 20f, FarZoom = 72f;
    /// <summary>Most production loops at the same time, so one-shots keep voices.</summary>
    public const int MaxLoops = 6;
    /// <summary>Below this gain a sound is not started.</summary>
    public const float Audible = 0.02f;

    private static readonly WorldVoice[] Table = Build();

    public static WorldVoice Of(SoundId id) => Table[(int)id];

    private static WorldVoice[] Build()
    {
        var table = new WorldVoice[SoundCatalog.All.Count];
        for (var i = 0; i < table.Length; i++) table[i] = new(1, 0, 1f, SoundCatalog.All[i].CooldownMs / 1000f, 0f, true);
        void Set(SoundId id, int voices, int priority, float gain, float cooldown = -1f, float far = 0f, bool work = true) =>
            table[(int)id] = new(voices, priority, gain, cooldown < 0f ? SoundCatalog.Get(id).CooldownMs / 1000f : cooldown, far, work);

        Set(SoundId.Smithy, 2, 2, 0.55f);
        Set(SoundId.Mill, 2, 2, 0.6f);
        Set(SoundId.Saw, 2, 2, 0.5f);
        Set(SoundId.Market, 1, 2, 0.6f);
        Set(SoundId.Construction, 2, 2, 0.5f);

        Set(SoundId.Chop, 3, 1, 0.6f, 0.12f);
        Set(SoundId.Pickaxe, 2, 1, 0.45f, 0.4f);
        Set(SoundId.TreeFall, 2, 3, 0.7f, 0.6f, 0.1f);
        Set(SoundId.Sheep, 1, 1, 0.55f, 4f);
        Set(SoundId.Cow, 1, 1, 0.55f, 5f);
        Set(SoundId.ShipSail, 1, 1, 0.45f, 4f);
        Set(SoundId.HarbourBell, 1, 3, 0.5f, 3f, 0.15f);
        Set(SoundId.Cargo, 2, 1, 0.55f, 0.5f);
        Set(SoundId.Fire, 1, 3, 0.7f, 2f, 0.2f);

        Set(SoundId.Cannon, 4, 5, 0.8f, 0.08f, 0.4f, false);
        Set(SoundId.Impact, 3, 4, 0.6f, 0.1f, 0.3f, false);
        Set(SoundId.Sword, 3, 4, 0.55f, 0.1f, 0.15f, false);
        Set(SoundId.Musket, 3, 4, 0.6f, 0.08f, 0.25f, false);
        Set(SoundId.ShipSink, 2, 6, 0.85f, 1f, 0.5f, false);
        return table;
    }

    /// <summary>0 close up, 1 zoomed far out.</summary>
    public static float Distance(float zoom) => Smooth(NearZoom, FarZoom, zoom);

    /// <summary>What zoom leaves of <paramref name="id"/>: details fade when zooming out, combat stays faintly.</summary>
    public static float ZoomGain(SoundId id, float zoom) => 1f - (1f - Of(id).Far) * Distance(zoom);

    /// <summary>Tiles from the middle of the view up to which sounds are heard.</summary>
    public static float Radius(float zoom) => MathF.Max(14f, zoom * 0.85f);

    /// <summary>Fading from the middle of the view to <see cref="Radius"/>.</summary>
    public static float DistanceGain(float distance, float zoom)
    {
        var radius = Radius(zoom);
        return 1f - Smooth(radius * 0.25f, radius, distance);
    }

    /// <summary>Final level of a world sound, 0 to 1. Work is silent while paused.</summary>
    public static float Gain(SoundId id, float distance, float zoom, bool paused, float scale = 1f)
    {
        var voice = Of(id);
        if (paused && voice.Work) return 0f;
        return Math.Clamp(voice.Gain * scale * ZoomGain(id, zoom) * DistanceGain(distance, zoom), 0f, 1f);
    }

    /// <summary>Pitch of a world sound. The game speed never changes it.</summary>
    public static float Pitch(float variation, int gameSpeed) => variation;

    /// <summary>Decibels of a linear gain.</summary>
    public static float ToDb(float gain) => gain <= 0.0001f ? -80f : 20f * MathF.Log10(gain);

    public static float Smooth(float from, float to, float x)
    {
        var t = Math.Clamp((x - from) / (to - from), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>Moves <paramref name="value"/> towards <paramref name="target"/> by at most <paramref name="step"/>.</summary>
    public static float Approach(float value, float target, float step) =>
        value < target ? MathF.Min(target, value + step) : MathF.Max(target, value - step);

    /// <summary>The loop a building plays while it works, null for silent buildings.</summary>
    public static SoundId? LoopOf(BuildingDefinition def) => def.Id switch
    {
        "tool_smith" or "swordsmith" or "gunsmith" or "goldsmith" or "cannon_foundry" or "iron_smelter" or "pirate_forge" => SoundId.Smithy,
        "windmill" or "water_mill" => SoundId.Mill,
        "forester" or "pirate_woodcutter" => SoundId.Saw,
        _ when def.BuildableShips.Count > 0 => SoundId.Saw,
        _ when def.ServiceId == "marketplace" => SoundId.Market,
        _ => null,
    };

    /// <summary>The loop <paramref name="b"/> plays right now: construction while built or repaired, otherwise its
    /// <see cref="LoopOf"/> while it produces.</summary>
    public static SoundId? Playing(BuildingState b, SoundId? loop)
    {
        if (b.IsRuin || b.FireTicks > 0) return null;
        if (b.Construction == ConstructionState.UnderConstruction || b.RepairTicksRemaining > 0) return SoundId.Construction;
        if (loop is null || !b.Enabled) return null;
        if (b.Shipyard is { } yard) return yard.Queue.Count > 0 ? loop : null;
        if (loop == SoundId.Market) return b.Status is ProductionStatus.Disabled or ProductionStatus.NoWorkers ? null : loop;
        return b.Status == ProductionStatus.Producing ? loop : null;
    }

    /// <summary>Buildings that sound like a harbour.</summary>
    public static bool IsHarbour(BuildingDefinition def) =>
        def.IsSettlementCore || def.BuildableShips.Count > 0 || def.FleetLimitBonus > 0;
}

/// <summary>What surrounds the middle of the view, each 0 to 1 except <see cref="Wind"/> (1 = calm day).</summary>
public readonly record struct AmbienceScene(
    float Water, float Forest, float Shore, float Harbour, float City, float Night, float Rain, float Storm, float Wind, float Zoom);

/// <summary>Levels of the ambience loops for one <see cref="AmbienceScene"/>.</summary>
public static class AmbienceMix
{
    public static readonly SoundId[] Layers =
        [SoundId.Sea, SoundId.Wind, SoundId.Birds, SoundId.Gulls, SoundId.Forest, SoundId.Harbour, SoundId.City, SoundId.Crickets, SoundId.Rain, SoundId.Storm];

    public static float Level(SoundId layer, in AmbienceScene s)
    {
        var water = Clamp(s.Water);
        var land = 1f - water;
        var night = Clamp(s.Night);
        var day = 1f - night;
        var storm = Clamp(s.Storm);
        var rain = Clamp(s.Rain);
        var dry = 1f - MathF.Max(rain, storm);
        var far = WorldMix.Distance(s.Zoom);
        var near = 1f - 0.55f * far;
        var city = Clamp(s.City);
        var forest = Clamp(s.Forest);
        var shore = Clamp(s.Shore);
        var gullsNear = 1f - WorldMix.Smooth(52f, 84f, s.Zoom);
        var level = layer switch
        {
            SoundId.Sea => 0.15f + 0.85f * WorldMix.Smooth(0f, 0.8f, water),
            SoundId.Wind => (0.25f + 0.35f * far + 0.2f * Math.Clamp(s.Wind - 1f, 0f, 2f)) * (1f - storm),
            SoundId.Birds => day * dry * land * (1f - 0.6f * city) * (1f - 0.4f * forest) * (1f - 0.5f * shore) * near,
            SoundId.Gulls => 0.7f * day * dry * shore * gullsNear,
            SoundId.Forest => forest * (0.35f + 0.65f * day) * (0.4f + 0.6f * dry) * near,
            SoundId.Harbour => 0.75f * Clamp(s.Harbour) * (0.4f + 0.6f * day) * (0.5f + 0.5f * dry) * near,
            SoundId.City => 0.8f * city * (0.25f + 0.75f * day) * (0.5f + 0.5f * dry) * near,
            SoundId.Crickets => night * dry * land * (1f - 0.5f * city) * near,
            SoundId.Rain => rain * (1f - 0.5f * storm),
            SoundId.Storm => storm,
            _ => 0f,
        };
        return Clamp(level);
    }

    /// <summary>Harbour presence from the distance to the nearest harbour building.</summary>
    public static float Harbour(float distance, float zoom) => 1f - WorldMix.Smooth(6f, WorldMix.Radius(zoom) + 8f, distance);

    /// <summary>City presence from the residents around the middle of the view.</summary>
    public static float City(int residents) => WorldMix.Smooth(10f, 220f, residents);

    private static float Clamp(float v) => Math.Clamp(v, 0f, 1f);
}

/// <summary>Shares a fixed number of voices among world sounds: limits per kind, cooldowns and priority.</summary>
public sealed class VoiceLimiter
{
    public const int Voices = 16;

    private struct Slot
    {
        public bool Active;
        public SoundId Id;
        public double Start, End;
        public float Gain;
    }

    private readonly Slot[] _slots;
    private readonly double[] _last = new double[SoundCatalog.All.Count];
    private readonly int[] _count = new int[SoundCatalog.All.Count];
    private int _active;

    public VoiceLimiter(int voices = Voices)
    {
        _slots = new Slot[voices];
        Array.Fill(_last, double.NegativeInfinity);
    }

    public int Capacity => _slots.Length;
    public int Active => _active;
    public bool IsActive(int slot) => _slots[slot].Active;
    public SoundId SoundAt(int slot) => _slots[slot].Id;
    public int Count(SoundId id) => _count[(int)id];

    /// <summary>Whether <paramref name="id"/> is past its cooldown.</summary>
    public bool Ready(SoundId id, double now) => now - _last[(int)id] >= WorldMix.Of(id).Cooldown;

    /// <summary>Takes a voice for <paramref name="id"/> or returns -1. Loops stay until <see cref="Release"/>.
    /// A returned slot that was busy before has been taken over.</summary>
    public int Acquire(SoundId id, double now, float gain, double duration = double.PositiveInfinity)
    {
        Expire(now);
        if (gain < WorldMix.Audible || !Ready(id, now)) return -1;
        var voice = WorldMix.Of(id);
        int slot;
        if (_count[(int)id] >= voice.Voices)
        {
            // At the limit of its kind only a clearly louder one replaces the quietest.
            slot = Weakest(id);
            if (slot < 0 || gain < _slots[slot].Gain * 1.5f) return -1;
        }
        else
        {
            slot = Free();
            if (slot < 0)
            {
                slot = Weakest(null);
                if (slot < 0 || !Beats(voice.Priority, gain, _slots[slot])) return -1;
            }
        }
        if (_slots[slot].Active) Release(slot);
        _slots[slot] = new Slot { Active = true, Id = id, Start = now, End = now + duration, Gain = gain };
        _count[(int)id]++;
        _active++;
        _last[(int)id] = now;
        return slot;
    }

    /// <summary>Keeps the level of a playing voice up to date for later choices.</summary>
    public void Update(int slot, float gain)
    {
        if (_slots[slot].Active) _slots[slot].Gain = gain;
    }

    public void Release(int slot)
    {
        if (!_slots[slot].Active) return;
        _count[(int)_slots[slot].Id]--;
        _active--;
        _slots[slot] = default;
    }

    /// <summary>Frees voices whose sound has ended.</summary>
    public void Expire(double now)
    {
        if (_active == 0) return;
        for (var i = 0; i < _slots.Length; i++)
            if (_slots[i].Active && now >= _slots[i].End) Release(i);
    }

    private static bool Beats(int priority, float gain, in Slot other)
    {
        var theirs = WorldMix.Of(other.Id).Priority;
        return priority > theirs || priority == theirs && gain > other.Gain * 1.5f;
    }

    private int Free()
    {
        for (var i = 0; i < _slots.Length; i++)
            if (!_slots[i].Active) return i;
        return -1;
    }

    private int Weakest(SoundId? only)
    {
        var best = -1;
        for (var i = 0; i < _slots.Length; i++)
        {
            ref var s = ref _slots[i];
            if (!s.Active || only is { } id && s.Id != id) continue;
            if (best < 0) { best = i; continue; }
            ref var b = ref _slots[best];
            var (p, q) = (WorldMix.Of(s.Id).Priority, WorldMix.Of(b.Id).Priority);
            if (p < q || p == q && (s.Gain < b.Gain || s.Gain == b.Gain && s.Start < b.Start)) best = i;
        }
        return best;
    }
}

/// <summary>Signal sounds for the events of the match (DD-135).</summary>
public static class EventCues
{
    /// <summary>The cue of <paramref name="e"/> for <paramref name="player"/>, null for none.
    /// <paramref name="won"/> is whether the player won when the match ended.</summary>
    public static SoundId? Of(SimEvent e, int player, bool won = false)
    {
        if (player == SimConstants.NoPlayer) return null;
        if (e.Type == SimEventType.MatchEnded) return e.EntityId == 0 ? null : won ? SoundId.Victory : SoundId.Defeat;
        if (e.PlayerId != player && e.PlayerId != SimConstants.NoPlayer) return null;
        return e.Type switch
        {
            SimEventType.PlayerDefeated => e.PlayerId == player ? SoundId.Defeat : null,
            SimEventType.BuildingCaughtFire => SoundId.Fire,
            SimEventType.PlagueOutbreak => SoundId.Plague,
            SimEventType.MonumentUnlocked or SimEventType.TriumphalArchUnlocked or SimEventType.NativeVillageDiscovered => SoundId.Unlock,
            SimEventType.AiInvasionLaunched or SimEventType.SettlementLost or SimEventType.PirateRaidWarning or SimEventType.PirateRaid
                or SimEventType.PiratesHiredAgainstYou or SimEventType.NativeWarDeclared or SimEventType.PirateShipPlundered
                or SimEventType.BuildingAttacked => SoundId.Urgent,
            SimEventType.DiplomacyChanged => e.Message == nameof(DiplomaticStatus.War) ? SoundId.Urgent : null,
            SimEventType.DiplomacyOfferReceived => e.Message == nameof(DiplomaticOfferKind.Ultimatum) ? SoundId.Urgent : SoundId.Warning,
            SimEventType.PirateIntelUpdated => e.Message is "rumor" or "known" ? SoundId.Warning : null,
            SimEventType.NativeVillageDestroyed => e.PlayerId == player ? SoundId.Warning : null,
            SimEventType.RouteWarning or SimEventType.ResidenceDowngraded or SimEventType.ResidentsEmigrated or SimEventType.ResidenceDecayed
                or SimEventType.BuildingDestroyed or SimEventType.BuildingBurnedDown or SimEventType.ShipDestroyed or SimEventType.MineDepleted
                or SimEventType.MarketCartLost or SimEventType.EmbarkShipFull or SimEventType.PirateWaveArrived or SimEventType.PirateNestFounded
                or SimEventType.PirateTributeVoided or SimEventType.PirateShipSurrendered or SimEventType.DiplomacyFavorPosted => SoundId.Warning,
            _ => null,
        };
    }

    /// <summary>Seconds before the same kind of event sounds again, so spreading disasters and repeated shots stay calm.</summary>
    public static float Repeat(SimEventType type) => type switch
    {
        SimEventType.BuildingAttacked or SimEventType.ShipAttacked => 20f,
        SimEventType.PlagueOutbreak or SimEventType.BuildingCaughtFire => 12f,
        SimEventType.ResidentsEmigrated or SimEventType.ResidenceDowngraded or SimEventType.RouteWarning => 15f,
        _ => 2f,
    };
}
