using Godot;
using IslandEconomyRTS.Client.Core;

namespace IslandEconomyRTS.Client.World;

/// <summary>Shared materials (created once, reused by all meshes and MultiMeshes). World objects use
/// <see cref="Painted"/>; colours and values come from <see cref="ArtStyle"/>.</summary>
public static class Materials
{
    private static readonly Dictionary<string, ShaderMaterial> Accent = new(StringComparer.Ordinal), AccentConstruction = new(StringComparer.Ordinal);
    private static ShaderMaterial? _painted, _accentDefault;
    private static StandardMaterial3D? _overlay, _overlayNoDepth, _ghostValid, _ghostInvalid;

    /// <summary>Hand-painted material of every world object built with <see cref="MeshKit"/>.</summary>
    public static ShaderMaterial Painted => _painted ??= ArtStyle.NewMaterial("painted");

    private static ShaderMaterial? _creature;

    /// <summary>Like <see cref="Painted"/> for animals that walk: the brush pattern belongs to the body and not to the place,
    /// otherwise it would flicker with every step.</summary>
    public static ShaderMaterial Creature
    {
        get
        {
            if (_creature is not null) return _creature;
            _creature = ArtStyle.NewMaterial("painted");
            _creature.SetShaderParameter("placed", 0f);
            return _creature;
        }
    }

    private static ShaderMaterial? _meadowDetail;

    /// <summary>Like <see cref="Painted"/> for tufts, flowers and pebbles, which shrink away while zooming out (<see cref="ViewDetail"/>).
    /// Instance custom data = tint and rank.</summary>
    public static ShaderMaterial MeadowDetail => _meadowDetail ??= ArtStyle.NewMaterial("painted_detail");

    private static ShaderMaterial? _contactShade;

    /// <summary>Soft dark spot on the ground below the same small things, a second surface of their meshes (DD-177). Drawn before the water, so none lies on it.</summary>
    public static ShaderMaterial ContactShade
    {
        get
        {
            if (_contactShade is not null) return _contactShade;
            _contactShade = ArtStyle.NewMaterial("contact_shade");
            _contactShade.RenderPriority = SeaPriority - 1;
            return _contactShade;
        }
    }

    private static ShaderMaterial? _wake, _seaMark, _smoke, _puff, _impact, _spray, _construction, _flame, _gull;

    /// <summary>Like <see cref="Painted"/>, but only up to the height in the instance parameter "built".</summary>
    public static ShaderMaterial Construction => _construction ??= ArtStyle.NewMaterial("painted_construction");

    /// <summary>Flames of burning buildings.</summary>
    public static ShaderMaterial Flame
    {
        get
        {
            if (_flame is not null) return _flame;
            _flame = ArtStyle.NewMaterial("flame");
            _flame.SetShaderParameter("c_core", ArtStyle.FlameCore);
            _flame.SetShaderParameter("c_body", ArtStyle.FlameBody);
            _flame.SetShaderParameter("c_tip", ArtStyle.FlameTip);
            return _flame;
        }
    }

    /// <summary>Circling gulls; instance custom data = phase, radius, speed, direction.</summary>
    public static ShaderMaterial Gull => _gull ??= ArtStyle.NewMaterial("gull");

    /// <summary>Drawing order: sea, rivers, wakes, then (0) smoke and other effects, then fog and rain, then marks and overlays, which stay clear in
    /// any weather.</summary>
    public const int SeaPriority = -3, WakePriority = -1, AirPriority = 1, SeaMarkPriority = 2, OverlayPriority = 3;

    /// <summary>Foam behind ships (<see cref="WakeRenderer"/>).</summary>
    public static ShaderMaterial Wake
    {
        get
        {
            if (_wake is not null) return _wake;
            _wake = ArtStyle.NewMaterial("wake");
            _wake.SetShaderParameter("c_foam", ArtStyle.Foam);
            _wake.SetShaderParameter("c_stirred", ArtStyle.WaterStroke);
            _wake.RenderPriority = WakePriority;
            return _wake;
        }
    }

    private static ShaderMaterial? _hullWater;

    /// <summary>Dark edge, foam seam and rings around a hull (<see cref="HullWaterRenderer"/>, DD-128).</summary>
    public static ShaderMaterial HullWater
    {
        get
        {
            if (_hullWater is not null) return _hullWater;
            _hullWater = ArtStyle.NewMaterial("hull_water");
            _hullWater.SetShaderParameter("c_foam", ArtStyle.Foam);
            _hullWater.SetShaderParameter("c_ripple", ArtStyle.WaterStroke);
            _hullWater.SetShaderParameter("c_shade", ArtStyle.WaterDeep.Darkened(0.55f));
            _hullWater.SetShaderParameter("reach", ShipHull.SkirtReach);
            _hullWater.RenderPriority = WakePriority;
            return _hullWater;
        }
    }

    private static ShaderMaterial? _lampPool;

    /// <summary>Glow of a ship's lantern and its reflection on the sea at night (DD-117).</summary>
    public static ShaderMaterial LampPool
    {
        get
        {
            if (_lampPool is not null) return _lampPool;
            _lampPool = ArtStyle.NewMaterial("lamp_pool");
            _lampPool.SetShaderParameter("sea_level", ArtStyle.SeaLevel);
            _lampPool.RenderPriority = WakePriority;
            return _lampPool;
        }
    }

    /// <summary>Rings and order markers on the sea; instance parameters "tint" and "progress" (below 0 = steady ring).</summary>
    public static ShaderMaterial SeaMark
    {
        get
        {
            if (_seaMark is not null) return _seaMark;
            _seaMark = ArtStyle.NewMaterial("sea_mark");
            _seaMark.SetShaderParameter("c_shade", ArtStyle.WaterDeep.Darkened(0.5f));
            _seaMark.RenderPriority = SeaMarkPriority;
            return _seaMark;
        }
    }

    /// <summary>Rising puffs; instance custom data = phase, size, darkness.</summary>
    public static ShaderMaterial Smoke => _smoke ??= ArtStyle.NewMaterial("smoke");

    /// <summary>Dust in front of buildings; instance custom data = age, seed, place in the ring.</summary>
    public static ShaderMaterial Puff
    {
        get
        {
            if (_puff is not null) return _puff;
            _puff = ArtStyle.NewMaterial("puff");
            _puff.SetShaderParameter("c_dust", ArtStyle.Dust);
            return _puff;
        }
    }

    /// <summary>Fire, smoke and water of impacts and the smoke of damaged ships (<see cref="ImpactRenderer"/>, DD-157).</summary>
    public static ShaderMaterial ImpactCloud => _impact ??= ArtStyle.NewMaterial("impact_cloud");

    /// <summary>Drops of a jet of water; instance custom data = way from the nozzle to the goal, age.</summary>
    public static ShaderMaterial Spray
    {
        get
        {
            if (_spray is not null) return _spray;
            _spray = ArtStyle.NewMaterial("spray");
            _spray.SetShaderParameter("c_water", ArtStyle.WaterStroke);
            _spray.SetShaderParameter("c_foam", ArtStyle.Foam);
            return _spray;
        }
    }

    private static ShaderMaterial? _mill, _millSpray, _millWake;

    /// <summary>Water mill: like <see cref="Painted"/>, but its wheel stands at the instance parameter "wheel" (<see cref="MillWheel"/>).</summary>
    public static ShaderMaterial Mill => _mill ??= ArtStyle.NewMaterial("painted_mill");

    /// <summary>Water in the air at the wheel of a water mill (<see cref="MillWater"/>).</summary>
    public static ShaderMaterial MillSpray => _millSpray ??= MillWater.NewMaterial("mill_spray", 0);

    /// <summary>Foam on the river at the wheel of a water mill (<see cref="MillWater"/>).</summary>
    public static ShaderMaterial MillWake => _millWake ??= MillWater.NewMaterial("mill_wake", SeaPriority + 2);

    private static ShaderMaterial? _waterfallMist;

    /// <summary>Mist and drops at waterfalls (<see cref="World.WaterfallMist"/>); instance custom data = phase, kind, seed, half width.</summary>
    public static ShaderMaterial WaterfallMist
    {
        get
        {
            if (_waterfallMist is not null) return _waterfallMist;
            _waterfallMist = ArtStyle.NewMaterial("waterfall_mist");
            _waterfallMist.SetShaderParameter("c_mist", ArtStyle.Foam);
            _waterfallMist.SetShaderParameter("c_shade", ArtStyle.MistShade);
            _waterfallMist.SetShaderParameter("c_water", ArtStyle.WaterStroke);
            _waterfallMist.SetShaderParameter("c_foam", ArtStyle.Foam);
            return _waterfallMist;
        }
    }

    /// <summary>Accent surface without an owner (white cloth).</summary>
    public static ShaderMaterial AccentDefault => _accentDefault ??= ArtStyle.NewMaterial("painted");

    /// <summary>Unshaded transparent vertex-colour material for grid, tiles and borders.</summary>
    public static StandardMaterial3D Overlay => _overlay ??= new StandardMaterial3D
    {
        VertexColorUseAsAlbedo = true,
        VertexColorIsSrgb = true,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        RenderPriority = OverlayPriority,
    };

    /// <summary>Like <see cref="Overlay"/> but drawn on top of everything (range rings, cursor marks).</summary>
    public static StandardMaterial3D OverlayOnTop => _overlayNoDepth ??= new StandardMaterial3D
    {
        VertexColorUseAsAlbedo = true,
        VertexColorIsSrgb = true,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        NoDepthTest = true,
        RenderPriority = OverlayPriority + 1,
    };

    public static StandardMaterial3D GhostValid => _ghostValid ??= Ghost(Palette.GhostValid);
    public static StandardMaterial3D GhostInvalid => _ghostInvalid ??= Ghost(Palette.GhostInvalid);

    /// <summary>Ghost of a site the beginner guide suggests (DD-130).</summary>
    public static StandardMaterial3D GhostSuggested(bool inRock)
    {
        ref var material = ref inRock ? ref _ghostRockSuggested : ref _ghostSuggested;
        if (material is not null) return material;
        material = Ghost(Palette.GhostSuggested);
        material.NoDepthTest = inRock;
        return material;
    }

    private static StandardMaterial3D? _ghostSuggested, _ghostRockSuggested;

    /// <summary>Ghost of a mine or quarry: shines through the mountain, which only opens once it is built.</summary>
    public static StandardMaterial3D GhostInRock(bool valid)
    {
        ref var material = ref valid ? ref _ghostRockValid : ref _ghostRockInvalid;
        if (material is not null) return material;
        material = Ghost(valid ? Palette.GhostValid : Palette.GhostInvalid);
        material.NoDepthTest = true;
        return material;
    }

    private static StandardMaterial3D? _ghostRockValid, _ghostRockInvalid;

    /// <summary>Player-coloured accent (flags, sails, awnings); <paramref name="construction"/> as in <see cref="Construction"/>.</summary>
    public static ShaderMaterial ForPlayerColor(string hex, bool construction = false)
    {
        var cache = construction ? AccentConstruction : Accent;
        if (cache.TryGetValue(hex, out var m)) return m;
        m = ArtStyle.NewMaterial(construction ? "painted_construction" : "painted");
        m.SetShaderParameter("tint", Palette.FromHex(hex));
        cache[hex] = m;
        return m;
    }

    private static readonly Dictionary<string, ShaderMaterial> ShipAccent = new(StringComparer.Ordinal);

    private static ShaderMaterial? _ship;

    /// <summary>Hulls and sails: like <see cref="Creature"/> with yards that turn ("trim" per instance).</summary>
    public static ShaderMaterial Ship
    {
        get
        {
            if (_ship is not null) return _ship;
            _ship = ArtStyle.NewMaterial("painted_ship");
            _ship.SetShaderParameter("placed", 0f);
            return _ship;
        }
    }

    /// <summary>Owner's colour on ships, for the accent surface of the same mesh.</summary>
    public static ShaderMaterial ForShip(string hex)
    {
        if (ShipAccent.TryGetValue(hex, out var m)) return m;
        m = ArtStyle.NewMaterial("painted_ship");
        m.SetShaderParameter("placed", 0f);
        m.SetShaderParameter("tint", Palette.FromHex(hex));
        return ShipAccent[hex] = m;
    }

    private static StandardMaterial3D Ghost(Color c) => Readable(new()
    {
        AlbedoColor = c,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.PerPixel,
        Roughness = 1f,
        RenderPriority = SeaMarkPriority,
    });

    private static readonly List<StandardMaterial3D> ReadableMaterials = new();
    private static float _dark;

    /// <summary>A lit material that the player has to read: it gives off light of its own as the world gets darker.</summary>
    public static StandardMaterial3D Readable(StandardMaterial3D material)
    {
        material.EmissionEnabled = true;
        material.Emission = material.AlbedoColor with { A = 1f };
        material.EmissionEnergyMultiplier = _dark * ReadableGlow;
        ReadableMaterials.Add(material);
        return material;
    }

    private const float ReadableGlow = 0.55f;

    /// <summary>How dark the world is, 0 (day) to 1 (night). Set by <see cref="Atmosphere"/>.</summary>
    public static float Dark
    {
        set
        {
            if (Mathf.Abs(value - _dark) < 0.01f && (value > 0f || _dark == 0f)) return;
            _dark = value;
            foreach (var m in ReadableMaterials) m.EmissionEnergyMultiplier = value * ReadableGlow;
        }
    }
}
