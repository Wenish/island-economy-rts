using Godot;
using IslandEconomyRTS.Client.World;

namespace IslandEconomyRTS.Client.UI;

/// <summary>Part of the F8 panel (DD-117): time of day and weather, each switched on its own, presets for both and the strength of the regional colours. Changes only this
/// view, never the match, so it also works for guests and while the game is paused.</summary>
public sealed partial class AtmospherePanel : VBoxContainer
{
    private Atmosphere _air = null!;
    private readonly Label _state = UiTheme.Label("", 13);
    private readonly HSlider _hour = new() { MinValue = 0, MaxValue = 24, Step = 0.05, SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly HSlider _strength = new() { MinValue = 0, MaxValue = 1, Step = 0.05, Value = 1, SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly HSlider _regions = new() { MinValue = 0, MaxValue = 0.5, Step = 0.05, SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly OptionButton _speed = new();
    private static readonly float[] Speeds = [0f, 1f, 10f, 60f];

    public void Initialize(Atmosphere air, Simulation.World.TileMap map)
    {
        _air = air;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(UiTheme.Label("Atmosphere", 15));
        AddChild(_state);
        Row(("Automatic, follow the match", _air.Automatic));

        AddChild(UiTheme.Label("Time of day", 13));
        AddChild(_hour);
        _hour.ValueChanged += h => _air.SetTime((float)h);
        Row([.. Atmosphere.Times.Select(t => (t.Name, (Action)(() => _air.SetTime(t.Hour))))]);
        foreach (var name in new[] { "Time stands still", "Time runs, a day in 40 min", "Time runs 10x", "Time runs 60x" }) _speed.AddItem(name);
        _speed.ItemSelected += i =>
        {
            if (!_air.ManualTime) _air.SetTime(_air.Hour);
            _air.ManualSpeed = Speeds[i];
        };
        AddChild(_speed);

        AddChild(UiTheme.Label("Weather and its strength", 13));
        AddChild(_strength);
        _strength.ValueChanged += s => _air.SetWeather(_air.ManualWeather ?? _air.Weather, (float)s);
        Row([.. Enum.GetValues<Weather>().Select(w => (w.ToString(), (Action)(() => _air.SetWeather(w, (float)_strength.Value)))), ("Strike lightning", _air.Strike)]);

        AddChild(UiTheme.Label("Presets", 13));
        Row([.. Atmosphere.Presets.Select(p => (p.Name, (Action)(() => { _strength.SetValueNoSignal(1); _air.Show(p); })))]);

        AddChild(UiTheme.Label("Regional colours (DD-167)", 13));
        AddChild(_regions);
        _regions.SetValueNoSignal(RegionLook.Strength * RegionStyle.MaxInfluence);
        _regions.ValueChanged += s => RegionLook.For(map).Show((float)s / RegionStyle.MaxInfluence);
    }

    private void Row(params (string Text, Action Run)[] buttons)
    {
        var row = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        AddChild(row);
        foreach (var (text, run) in buttons)
        {
            // No focus: the arrow keys and Space belong to the camera and the game.
            var b = new Button { Text = text, FocusMode = FocusModeEnum.None };
            b.Pressed += run;
            row.AddChild(b);
        }
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        _hour.SetValueNoSignal(_air.Hour);
        _speed.Selected = _air.ManualTime ? Math.Max(0, Array.IndexOf(Speeds, _air.ManualSpeed)) : -1;
        var weather = _air.Weather == Weather.Clear ? "clear" : $"{_air.Weather.ToString().ToLowerInvariant()} {_air.Strength * 100:0} %";
        _state.Text = $"{(int)_air.Hour:00}:{(int)(_air.Hour % 1 * 60):00} {(_air.ManualTime ? "(by hand)" : "(match)")}, {weather} {(_air.ManualWeather is null ? "(match)" : "(by hand)")}";
    }
}
