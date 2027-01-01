using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>The painted sky behind the world (DD-170), only there in the photo mode. Its broad colours are shader globals, because the sea
/// mirrors them and the haze fades into them (<see cref="Atmosphere"/>); everything only the sky needs is set here.</summary>
public sealed partial class SkyDome : MeshInstance3D
{
    private readonly ShaderMaterial _material;

    public SkyDome()
    {
        _material = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/sky.gdshader") };
        _material.SetShaderParameter("heaps", GD.Load<Texture2D>("res://assets/sky/clouds.png"));
        _material.SetShaderParameter("banks", GD.Load<Texture2D>("res://assets/sky/deck.png"));
        Mesh = new QuadMesh { Size = Vector2.One, Material = _material };
        CustomAabb = new Aabb(Vector3.One * -20000f, Vector3.One * 40000f);
        CastShadow = ShadowCastingSetting.Off;
    }

    public void Show(in SkyState s, Vector3 bolt)
    {
        void Colour(string name, Color c) => _material.SetShaderParameter(name, Atmosphere.Linear(c));
        Colour("c_lit", s.Lit);
        Colour("c_body", s.Body);
        Colour("c_shade", s.Shade);
        Colour("c_deck_lit", s.DeckLit);
        Colour("c_deck_body", s.DeckBody);
        Colour("c_deck_shade", s.DeckShade);
        _material.SetShaderParameter("deck", s.Deck);
        _material.SetShaderParameter("heap", s.Heaps);
        _material.SetShaderParameter("veil", s.Veils);
        _material.SetShaderParameter("stars", s.Stars);
        _material.SetShaderParameter("disc", s.Disc);
        _material.SetShaderParameter("moon", s.Moon);
        _material.SetShaderParameter("bolt_at", bolt);
    }
}
