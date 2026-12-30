using Godot;

namespace IslandEconomyRTS.Client.UI.Kit;

/// <summary>Tooltip types of the design (DS 2 "Tooltip types").</summary>
public enum TooltipKind
{
    /// <summary>Name and hotkey only, for icon buttons.</summary>
    Label,
    /// <summary>Explains a rule in plain words, footer adds the default or consequence.</summary>
    Mechanic,
    /// <summary>What it does, needs, costs and why it matters. Title with hotkey, several paragraphs, footer.</summary>
    Building,
}

/// <summary>Content of a rich tooltip. Title, 1 to 3 sentences, optional footer line (default or consequence).
/// Tooltips explain; they never hold the only copy of a number the player needs to act.</summary>
/// <param name="Title">Name of the thing (bold 14).</param>
/// <param name="Body">Body text. Separate paragraphs with a blank line ("\n\n").</param>
/// <param name="Footer">Last line in text3, e.g. "Default: on" or "Settlers need Cloth to grow."</param>
/// <param name="Hotkey">Keycap shown right of the title, e.g. "B" or "Esc".</param>
/// <param name="Kind">Layout type.</param>
public sealed record TooltipSpec(string Title, string? Body = null, string? Footer = null, string? Hotkey = null,
    TooltipKind Kind = TooltipKind.Mechanic)
{
    /// <summary>Label tooltip: name plus optional hotkey.</summary>
    public static TooltipSpec Label(string title, string? hotkey = null) => new(title, null, null, hotkey, TooltipKind.Label);

    /// <summary>Plain text used for the engine's TooltipText (non-empty so the tooltip triggers, readable as fallback).</summary>
    public string PlainText => Title + (string.IsNullOrEmpty(Body) ? "" : "\n" + Body)
        + (string.IsNullOrEmpty(Footer) ? "" : "\n" + Footer);
}

/// <summary>Builds tooltip content in the design's layout. Godot wraps the returned control in the themed
/// TooltipPanel (popup ground, lineStrong outline, r6, shadow) and opens it after 400 ms
/// (project setting gui/timers/tooltip_delay_sec). Kit controls call this from <c>_MakeCustomTooltip</c>; to give
/// any other control a rich tooltip, wrap it or subclass and do the same.</summary>
public static class RichTooltip
{
    private const int MaxContent = UiTokens.TooltipMaxWidth - 28;

    /// <summary>Creates the tooltip content for <paramref name="spec"/>.</summary>
    public static Control Build(TooltipSpec spec, string? disabledReason = null)
    {
        var box = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 6);
        var width = Width(spec, disabledReason);

        var head = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", 16);
        var title = Text(spec.Title, UiFonts.Bold, 14, UiTokens.Text, spec.Hotkey is null ? width : width - 36);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(title);
        if (spec.Hotkey is { } key) head.AddChild(new Keycap(key) { SizeFlagsVertical = Control.SizeFlags.ShrinkBegin });
        box.AddChild(head);

        if (!string.IsNullOrWhiteSpace(spec.Body))
        {
            foreach (var para in spec.Body.Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
                box.AddChild(Text(para.Trim(), UiFonts.Regular, 13, UiTokens.Text2, width));
        }
        if (!string.IsNullOrWhiteSpace(spec.Footer))
        {
            if (!string.IsNullOrWhiteSpace(spec.Body)) box.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4), MouseFilter = Control.MouseFilterEnum.Ignore });
            box.AddChild(Text(spec.Footer, UiFonts.Regular, 12, UiTokens.Text3, width));
        }
        if (disabledReason is not null)
            box.AddChild(Text(disabledReason, UiFonts.Regular, 13, UiTokens.Warning, width));
        return box;
    }

    /// <summary>Tooltip for plain tooltip text: one line becomes a label tooltip, several lines a title plus body.</summary>
    public static Control FromText(string text)
    {
        var nl = text.IndexOf('\n');
        return nl < 0 ? Build(TooltipSpec.Label(text)) : Build(new TooltipSpec(text[..nl], text[(nl + 1)..]));
    }

    private static float Width(TooltipSpec spec, string? disabledReason)
    {
        var widest = UiFonts.Bold.GetStringSize(spec.Title, HorizontalAlignment.Left, -1, 14).X + (spec.Hotkey is null ? 0 : 36);
        if (!string.IsNullOrEmpty(spec.Body))
            foreach (var para in spec.Body.Split("\n\n"))
                widest = Math.Max(widest, UiFonts.Regular.GetStringSize(para.Trim(), HorizontalAlignment.Left, -1, 13).X);
        if (!string.IsNullOrEmpty(spec.Footer))
            widest = Math.Max(widest, UiFonts.Regular.GetStringSize(spec.Footer, HorizontalAlignment.Left, -1, 12).X);
        if (disabledReason is not null)
            widest = Math.Max(widest, UiFonts.Regular.GetStringSize(disabledReason, HorizontalAlignment.Left, -1, 13).X);
        return Math.Min(MaxContent, (float)Math.Ceiling(widest) + 2);
    }

    private static Label Text(string text, Font font, int size, Color color, float width)
    {
        var l = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        l.AddThemeFontOverride("font", font);
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        l.CustomMinimumSize = new Vector2(width, 0);
        return l;
    }
}
