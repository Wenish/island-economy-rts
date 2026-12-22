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

    /// <summary>Wrapped text cut to <paramref name="maxLines"/> lines of <paramref name="width"/>: returns
    /// <paramref name="text"/> or its longest prefix plus "..." that wraps into the lines (card names).</summary>
    public static string FitLines(string text, Font font, int size, float width, int maxLines)
    {
        if (string.IsNullOrEmpty(text) || width <= 0 || maxLines <= 0) return text;
        if (Lines(text, font, size, width) <= maxLines) return text;
        int lo = 0, hi = text.Length;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            if (Lines(text[..mid].TrimEnd(' ', ',', '.') + Dots, font, size, width) <= maxLines) lo = mid;
            else hi = mid - 1;
        }
        return lo == 0 ? Dots : text[..lo].TrimEnd(' ', ',', '.') + Dots;
    }

    private static int Lines(string text, Font font, int size, float width)
    {
        var p = new TextParagraph { Width = width, BreakFlags = TextServer.LineBreakFlag.Mandatory | TextServer.LineBreakFlag.WordBound | TextServer.LineBreakFlag.Adaptive };
        p.AddString(text, font, size);
        return p.GetLineCount();
    }
}

/// <summary>Label with the kit's text rules: optional cut with three dots that shows the full text in a tooltip when
/// it was cut, and an optional rich tooltip. Set <see cref="Label.Text"/> as usual, also while it starts empty: the cut
/// follows size and text changes, and a resize that comes before the next frame takes the new text as the full
/// text.</summary>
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

    /// <summary>Full text, also while it is shown cut (and right after a new text was set from outside).</summary>
    public string FullText => _ellipsis && Text == _shown ? _full : Text;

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
    public bool IsCut => _ellipsis && Text == _shown && _shown != _full;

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
