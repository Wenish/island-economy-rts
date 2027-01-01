using Godot;
using IslandEconomyRTS.Client.Core;

namespace IslandEconomyRTS.Client.World;

/// <summary>What the camera sees in this frame, shared by all world renderers (DD-094). Nothing disappears at a fixed zoom: small
/// things shrink away over a wide range while zooming out, each at its own moment (<see cref="Fade"/>). Whatever is outside
/// <see cref="Area"/> needs no work from the renderers.</summary>
public static class ViewDetail
{
    /// <summary>Zoom range over which a kind of small thing goes. A thing with rank 0 goes first, rank 1 last.</summary>
    public sealed class Fade(float from, float to)
    {
        /// <summary>Share of the range one thing needs to shrink. Must equal <c>kept</c> in painterly.gdshaderinc.</summary>
        private const float Span = 0.3f;

        public float From { get; set; } = from;
        public float To { get; set; } = to;
        /// <summary>Progress through the range: 0 or less = everything is there, 1 or more = everything is gone.</summary>
        public float Progress { get; private set; } = -1f;
        public bool Gone => Progress >= 1f;
        /// <summary>Materials whose shaders do the shrinking.</summary>
        public Func<ShaderMaterial[]>? Materials { get; init; }

        internal void Update(float zoom)
        {
            var progress = Mathf.Clamp((zoom - From) / (To - From), -1f, 1f);
            if (progress == Progress) return;
            Progress = progress;
            foreach (var material in Materials?.Invoke() ?? []) material.SetShaderParameter("shrink", progress);
        }

        /// <summary>Size of the thing with this rank, 1 to 0.</summary>
        public float Size(float rank) => 1f - Mathf.SmoothStep(rank * (1f - Span), rank * (1f - Span) + Span, Progress);

        /// <summary>How many of <paramref name="count"/> things are left if they are sorted by falling rank.</summary>
        public int Left(int count) => Gone ? 0 : Mathf.CeilToInt(count * (1f - Mathf.Clamp((Progress - Span) / (1f - Span), 0f, 1f)));
    }

    /// <summary>Tufts, flowers and pebbles; the range follows the vegetation setting.</summary>
    public static readonly Fade Meadow = new(44f, 72f) { Materials = () => [World.Materials.MeadowDetail, World.Materials.ContactShade] };
    public static readonly Fade Animals = new(46f, 70f);
    /// <summary>Residents in the streets (DD-165); the range follows the effects setting.</summary>
    public static readonly Fade Residents = new(34f, 58f);
    /// <summary>Smoke of chimneys and fires, dust in front of buildings; the range follows the effects setting.</summary>
    public static readonly Fade Smoke = new(52f, 84f) { Materials = () => [World.Materials.Smoke, World.Materials.Puff, World.Materials.Spray, World.Materials.WaterfallMist, World.Materials.MillSpray] };
    public static readonly Fade Gulls = new(52f, 84f) { Materials = () => [World.Materials.Gull] };
    private static readonly Fade[] Fades = [Meadow, Animals, Residents, Smoke, Gulls];

    /// <summary>Share of the tufts, flowers and pebbles that is drawn at all.</summary>
    public static float MeadowDensity { get; private set; } = 1f;

    /// <summary>The camera of the photo mode sees to the horizon (DD-170). Small things are moved and drawn up to this distance.</summary>
    private const float Reach = 240f;

    /// <summary>Visible tiles, vertically. With perspective those at the nearest ground in view.</summary>
    public static float Zoom { get; private set; } = 26f;
    private static Rect2? _area;
    private static ulong _frame = ulong.MaxValue;

    static ViewDetail()
    {
        GraphicsSettings.Changed += ApplyQuality;
        ApplyQuality();
    }

    private static void ApplyQuality()
    {
        var o = GraphicsSettings.Options;
        (Meadow.From, Meadow.To, MeadowDensity) = o.Vegetation switch
        {
            GraphicsLevel.Low => (26f, 50f, 0.55f),
            GraphicsLevel.Medium => (36f, 62f, 0.8f),
            GraphicsLevel.Ultra => (62f, 110f, 1f),
            _ => (44f, 72f, 1f),
        };
        (Smoke.From, Smoke.To) = o.Effects == GraphicsLevel.Low ? (34f, 58f) : (52f, 84f);
        (Gulls.From, Gulls.To) = (Smoke.From, Smoke.To);
        (Residents.From, Residents.To) = o.Effects == GraphicsLevel.Low ? (22f, 40f) : (34f, 58f);
        _frame = ulong.MaxValue;
    }

    /// <summary>Brings the view up to date once per frame; the first renderer that asks pays for it.</summary>
    public static void Update(Node node)
    {
        var frame = Engine.GetProcessFrames();
        if (frame == _frame) return;
        _frame = frame;
        var viewport = node.GetViewport();
        if (viewport.GetCamera3D() is not { } camera)
        {
            _area = null;
            return;
        }
        if (camera is Input.PhotoCamera photo)
        {
            Zoom = photo.EquivalentZoom;
            foreach (var fade in Fades) fade.Update(Zoom);
            _area = Ahead(viewport, camera);
            return;
        }
        Zoom = camera.Size;
        foreach (var fade in Fades) fade.Update(Zoom);
        _area = Ground(viewport, camera);
    }

    /// <summary>Ground rectangle (x, z) seen by the camera; null if unknown.</summary>
    private static Rect2? Ground(Viewport viewport, Camera3D camera)
    {
        var size = viewport.GetVisibleRect().Size;
        var (min, max) = (new Vector2(float.MaxValue, float.MaxValue), new Vector2(float.MinValue, float.MinValue));
        for (var i = 0; i < 4; i++)
        {
            var screen = new Vector2(i % 2 * size.X, i / 2 * size.Y);
            var (from, dir) = (camera.ProjectRayOrigin(screen), camera.ProjectRayNormal(screen));
            if (dir.Y > -1e-3f) return null;
            var hit = from + dir * (-from.Y / dir.Y);
            (min, max) = (min.Min(new Vector2(hit.X, hit.Z)), max.Max(new Vector2(hit.X, hit.Z)));
        }
        return new Rect2(min, max - min);
    }

    /// <summary>The same with perspective: from the place of the camera to where its corner rays reach the ground or <see cref="Reach"/>.</summary>
    private static Rect2 Ahead(Viewport viewport, Camera3D camera)
    {
        var size = viewport.GetVisibleRect().Size;
        var at = new Vector2(camera.GlobalPosition.X, camera.GlobalPosition.Z);
        var area = new Rect2(at, Vector2.Zero);
        for (var i = 0; i < 4; i++)
        {
            var dir = camera.ProjectRayNormal(new Vector2(i % 2 * size.X, i / 2 * size.Y));
            var flat = new Vector2(dir.X, dir.Z);
            var far = dir.Y < -1e-3f ? Mathf.Min(Reach, camera.GlobalPosition.Y / -dir.Y * flat.Length()) : Reach;
            area = area.Expand(at + flat.Normalized() * far);
        }
        return area;
    }

    /// <summary>Whether a thing on the ground may be in view. The margin covers its height, shadow and smoke.</summary>
    public static bool Sees(float x, float z, float margin = 6f) => _area is not { } r
        || x >= r.Position.X - margin && x <= r.End.X + margin && z >= r.Position.Y - margin && z <= r.End.Y + margin;

    /// <summary>Things out of view are only moved now and then, in turns: whoever asks for their position gets one that is a few
    /// frames old, and they are right again before they come into view.</summary>
    public static bool Turn(int id) => ((ulong)id + _frame) % 12 == 0;

    /// <summary><see cref="Sees"/> for a square of tiles.</summary>
    public static bool SeesChunk(int x, int z, int size, float margin = 6f) => _area is not { } r
        || x + size >= r.Position.X - margin && x <= r.End.X + margin && z + size >= r.Position.Y - margin && z <= r.End.Y + margin;
}
