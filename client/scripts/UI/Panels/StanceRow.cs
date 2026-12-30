using Godot;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>What the selected units or ships do about enemies on their own (DD-154): caption with the key of Stand ground, below one
/// segment per stance. Nothing is marked while the selection has different stances.</summary>
public sealed partial class StanceRow : VBoxContainer
{
    private static readonly UnitStance[] All = [UnitStance.Normal, UnitStance.Defensive, UnitStance.Hold, UnitStance.Passive];
    private static readonly UnitStance[] NoChase = [UnitStance.Hold, UnitStance.Passive];

    private readonly UnitStance[] _stances;
    private readonly SegmentedControl _toggle;
    private readonly Keycap _key;
    private string _keyText = "";

    /// <param name="who">"units" or "ships" for the tooltips.</param>
    /// <param name="chases">False: ships that never chase, only the stances that make a difference for them.</param>
    public StanceRow(string who, Action<UnitStance> changed, bool chases = true)
    {
        AddThemeConstantOverride("separation", 4);
        _stances = chases ? All : NoChase;
        var head = Ui.HBox(8);
        var label = Sel.Label("Stance", UiFonts.Regular, 13, UiTokens.Text3);
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(label);
        _key = new Keycap("H") { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        head.AddChild(_key);
        AddChild(head);
        _toggle = new SegmentedControl([], 0, 0, 30);
        foreach (var stance in _stances) _toggle.AddSegment(NameOf(stance), null, 0, new TooltipSpec(NameOf(stance), Explain(stance, who)));
        _toggle.SelectionChanged += i => changed(_stances[i]);
        AddChild(_toggle);
    }

    public void Set(UnitStance? stance, string key)
    {
        var index = stance is { } s ? Array.IndexOf(_stances, s) : -1;
        if (_toggle.Selected != index) _toggle.Selected = index;
        if (key == _keyText) return;
        _keyText = key;
        _key.Key = key;
    }

    public static string NameOf(UnitStance? stance) => stance switch
    {
        UnitStance.Normal => "Aggressive",
        UnitStance.Defensive => "Defensive",
        UnitStance.Hold => "Stand ground",
        UnitStance.Passive => "No attack",
        _ => "Mixed",
    };

    private static string Explain(UnitStance stance, string who) => stance switch
    {
        UnitStance.Normal => $"The {who} go for every enemy they see and stay where the fight ends.",
        UnitStance.Defensive => $"The {who} go for enemies nearby and return to their post after the fight.",
        UnitStance.Hold => $"The {who} stay where they are and only fight what comes into range.",
        _ => $"The {who} only fight when you order an attack.",
    };
}
