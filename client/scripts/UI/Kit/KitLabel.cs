using Godot;

namespace IslandEconomyRTS.Client.UI.Kit;

/// <summary>Cuts single-line text with three dots ("...") to a pixel width. Godot's own overrun only allows a
/// one-character ellipsis, and the text rules forbid the ellipsis character.</summary>
public static class TextFit
{
    /// <summary>Three dots used for cut text.</summary>
    public const string Dots = "...";

    /// <summary>Returns <paramref name="text"/> or its longest prefix plus "..." that fits <paramref name="width"/>.</summary>
    public static string Fit(string text, Font font, int size, float width)
    {
        if (string.IsNullOrEmpty(text) || width <= 0) return text;
        if (font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X <= width + 0.5f) return text;
        var dots = font.GetStringSize(Dots, HorizontalAlignment.Left, -1, size).X;
        int lo = 0, hi = text.Length;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            if (font.GetStringSize(text[..mid], HorizontalAlignment.Left, -1, size).X + dots <= width) lo = mid;
            else hi = mid - 1;
        }
        return lo == 0 ? Dots : text[..lo].TrimEnd(' ', ',', '.') + Dots;
    }
}

/// <summary>Label with the kit's text rules: optional cut with three dots that shows the full text in a tooltip when
/// it was cut, and an optional rich tooltip. Set <see cref="Label.Text"/> as usual; the cut follows size and text
/// changes.</summary>
public partial class KitLabel : Label
{
    private bool _ellipsis;
    private TooltipSpec? _tip;
    private string _full = "";
    private string _shown = "";

    /// <summary>Creates an empty label; prefer <see cref="Ui.Text"/>.</summary>
    public KitLabel()
    {
        VerticalAlignment = VerticalAlignment.Center;
        SetProcess(false);
    }

    /// <summary>Single line, cut with three dots at the column edge, full text on hover.</summary>
    public bool Ellipsis
    {
        get => _ellipsis;
        set
        {
            _ellipsis = value;
            ClipText = value;
            SetProcess(value);
            if (value)
            {
                _full = Text;
                SizeFlagsHorizontal |= SizeFlags.Expand;
                MouseFilter = MouseFilterEnum.Pass;
                Refit();
            }
        }
    }

    /// <summary>Full text, also while it is shown cut.</summary>
    public string FullText => _ellipsis ? _full : Text;

    /// <summary>Rich tooltip for this label (mechanic explanations on values).</summary>
    public TooltipSpec? Tip
    {
        get => _tip;
        set
        {
            _tip = value;
            if (value is not null) MouseFilter = MouseFilterEnum.Pass;
        }
    }

    /// <summary>True when the text does not fit and is shown cut.</summary>
    public bool IsCut => _ellipsis && _shown != _full;

    /// <inheritdoc/>
    public override void _Ready() => SetProcess(_ellipsis);

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        // Text was set from outside: take it as the new full text.
        if (Text != _shown) { _full = Text; Refit(); }
    }

    /// <inheritdoc/>
    public override void _Notification(int what)
    {
        if (_ellipsis && (what == NotificationResized || what == NotificationThemeChanged)) Refit();
    }

    private void Refit()
    {
        if (!_ellipsis) return;
        // Text set from outside since the last fit (a resize can come before _Process sees it).
        if (Text != _shown) _full = Text;
        var font = GetThemeFont("font");
        var size = GetThemeFontSize("font_size");
        var source = Uppercase ? _full.ToUpperInvariant() : _full;
        var fitted = Size.X > 0 ? TextFit.Fit(source, font, size, Size.X) : source;
        _shown = fitted == source ? _full : fitted;
        if (Text != _shown) Text = _shown;
    }

    /// <inheritdoc/>
    public override string _GetTooltip(Vector2 atPosition)
    {
        if (_tip is not null) return _tip.PlainText;
        return IsCut ? _full : TooltipText;
    }

    /// <inheritdoc/>
    public override GodotObject? _MakeCustomTooltip(string forText)
    {
        if (_tip is not null) return RichTooltip.Build(_tip);
        if (IsCut) return RichTooltip.Build(TooltipSpec.Label(_full));
        return string.IsNullOrEmpty(forText) ? null : RichTooltip.FromText(forText);
    }
}
