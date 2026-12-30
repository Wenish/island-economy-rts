using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Client.UI.Panels;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Client.UI;

/// <summary>What the HUD knows about one notification.</summary>
/// <param name="Clicked">What a click does besides the jump.</param>
/// <param name="Key">Merge key: a second notice with the same key refreshes the card and counts up.</param>
/// <param name="Location">World point the click jumps to (null = no jump).</param>
/// <param name="Link">Jump text at the card's bottom right ("Go to Weaver", "Show on map").</param>
/// <param name="Resolved">Urgent cards stay until this returns true or the player closes them.</param>
/// <param name="Subject">Entity <paramref name="Resolved"/> is about. A merged card stays until all of them are solved.</param>
/// <param name="Lifetime">Seconds a warning or info card stays (urgent cards ignore it).</param>
/// <param name="Replaces">A second notice with the same key replaces the card without counting up.</param>
public sealed record Notice(NotificationPriority Priority, string Title, string? Body = null, string? Time = null,
    Vector3? Location = null, string? Link = null, Func<bool>? Resolved = null, double Lifetime = NotificationStack.FadeSeconds,
    string? Key = null, Action? Clicked = null, int Subject = 0, bool Replaces = false);

/// <summary>Notifications top right (H01): 340 wide, at most 3 cards, urgent before warning before info, newest on
/// top. The rest collapse into an "N more in Events" chip. A click jumps to the place. Urgent cards stay until solved
/// or closed, the others fade after 12 s (they are already in the Events log). Identical notices merge.</summary>
public sealed partial class NotificationStack : VBoxContainer
{
    /// <summary>Seconds warning and info cards stay.</summary>
    public const double FadeSeconds = 12;
    /// <summary>Most cards shown at once.</summary>
    public const int MaxVisible = 3;
    private const int MaxKept = 12;
    private const double FadeOut = 0.6;

    private sealed class Entry
    {
        public required Notice Notice;
        public required NoticeCard Card;
        public readonly OpenProblems Open = new();
        public int Count = 1;
        public double Age;
        public long Order;
    }

    private readonly List<Entry> _entries = new();
    private float _maxHeight = float.MaxValue;
    private double _arrangeTimer;
    private readonly PanelContainer _more;
    private readonly Label _moreLabel;
    private long _counter;

    /// <summary>Click on a card with a location.</summary>
    public event Action<Vector3>? JumpRequested;

    /// <summary>Click on the "N more in Events" chip.</summary>
    public event Action? MoreRequested;

    public NotificationStack()
    {
        Name = "Notifications";
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 8);
        SetAnchorsPreset(LayoutPreset.TopRight);
        GrowHorizontal = GrowDirection.Begin;
        OffsetLeft = -(340 + 16);
        OffsetRight = -16;
        OffsetTop = UiTokens.TopBarHeight + 16;
        CustomMinimumSize = new Vector2(340, 0);

        _more = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand, SizeFlagsHorizontal = SizeFlags.ShrinkEnd };
        _more.AddThemeStyleboxOverride("panel", UiStyles.Box(new Color(UiTokens.Surface, 0.95f), null, 0, 13, 16, 4));
        _more.CustomMinimumSize = new Vector2(140, 26);
        _moreLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Ui.Style(_moreLabel, TextStyle.Caption, UiTokens.Text2);
        _moreLabel.AddThemeFontOverride("font", UiFonts.SemiBold);
        _more.AddChild(_moreLabel);
        _more.TooltipText = "Open the Events log (N)";
        _more.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                _more.AcceptEvent();
                MoreRequested?.Invoke();
            }
        };
        _more.Visible = false;
        AddChild(_more);
    }

    /// <summary>Titles of the active notices (smoke test, <see cref="Hud.ToastTexts"/>).</summary>
    public IEnumerable<string> Titles => _entries.Select(e => e.Notice.Title);

    /// <summary>Number of active notices (shown or collapsed).</summary>
    public int Count => _entries.Count;

    /// <summary>Shows a notice. Merges with an active one of the same key (or title).</summary>
    public void Push(Notice notice)
    {
        if (string.IsNullOrEmpty(notice.Title)) return;
        var key = notice.Key ?? notice.Title;
        foreach (var e in _entries)
        {
            if ((e.Notice.Key ?? e.Notice.Title) != key) continue;
            if (!notice.Replaces) e.Count++;
            e.Age = 0;
            e.Order = ++_counter;
            e.Notice = notice;
            if (notice.Resolved is { } solved) e.Open.Add(notice.Subject, solved, notice.Location);
            e.Card.Set(notice, e.Count);
            Arrange();
            return;
        }
        var card = new NoticeCard(notice);
        var entry = new Entry { Notice = notice, Card = card, Order = ++_counter };
        if (notice.Resolved is { } rule) entry.Open.Add(notice.Subject, rule, notice.Location);
        card.Activated += () => Activate(entry);
        card.Dismissed += () => Remove(entry);
        _entries.Add(entry);
        AddChild(card);
        while (_entries.Count > MaxKept)
        {
            var drop = _entries.Where(x => x.Notice.Priority != NotificationPriority.Urgent).OrderBy(x => x.Order).FirstOrDefault()
                ?? _entries.OrderBy(x => x.Order).First();
            Remove(drop, false);
        }
        Arrange();
    }

    private void Activate(Entry entry)
    {
        if (entry.Notice.Location is { } at) JumpRequested?.Invoke(at);
        entry.Notice.Clicked?.Invoke();
        if (entry.Notice.Priority != NotificationPriority.Urgent) Remove(entry);
    }

    private void Remove(Entry entry, bool arrange = true)
    {
        if (!_entries.Remove(entry)) return;
        entry.Card.QueueFree();
        if (arrange) Arrange();
    }

    /// <summary>Space down to the map cluster: cards that would reach into it collapse into the chip.</summary>
    public void LimitHeight(float height)
    {
        if (Math.Abs(height - _maxHeight) < 1) return;
        _maxHeight = height;
        Arrange();
    }

    /// <summary>Order: urgent, warning, info, newest first inside a priority. Shows the first three that fit.</summary>
    private void Arrange()
    {
        var sorted = _entries.OrderBy(e => (int)e.Notice.Priority).ThenByDescending(e => e.Order).ToList();
        const float gap = 8, chip = 26 + 8;
        var used = 0f;
        var shown = 0;
        for (var i = 0; i < sorted.Count; i++)
        {
            var card = sorted[i].Card;
            var h = card.MeasureHeight() + gap;
            var reserve = i < sorted.Count - 1 ? chip : 0;
            var fits = shown == i && shown < MaxVisible && used + h + reserve <= _maxHeight;
            if (fits) { used += h; shown++; }
            card.Visible = fits;
            MoveChild(card, i);
        }
        var hidden = sorted.Count - shown;
        _more.Visible = hidden > 0;
        _moreLabel.Text = $"{hidden} more in Events";
        MoveChild(_more, GetChildCount() - 1);
    }

    /// <summary>Ages cards, fades warning and info cards, drops resolved urgent cards.</summary>
    public void Update(double delta)
    {
        // The space changes with the map cluster and cards change their text, so the fit check repeats.
        _arrangeTimer -= delta;
        var changed = _arrangeTimer <= 0;
        if (changed) _arrangeTimer = 0.5;
        for (var i = _entries.Count - 1; i >= 0; i--)
        {
            var e = _entries[i];
            e.Age += delta;
            if (e.Notice.Priority == NotificationPriority.Urgent)
            {
                if (!e.Open.Update()) continue;
                if (e.Open.Count > 0)
                {
                    e.Notice = e.Notice with { Location = e.Open.Location ?? e.Notice.Location };
                    continue;
                }
                Remove(e, false);
                changed = true;
                continue;
            }
            var life = e.Notice.Lifetime;
            var fade = e.Age - (life - FadeOut);
            e.Card.Modulate = new Color(1, 1, 1, fade > 0 ? (float)Math.Max(0, 1 - fade / FadeOut) : 1f);
            if (e.Age < life) continue;
            Remove(e, false);
            changed = true;
        }
        if (changed) Arrange();
    }

    /// <summary>"1:23:52" game time of a tick.</summary>
    public static string Clock(long tick)
    {
        var s = (long)SimTime.TicksToSeconds(tick);
        return string.Create(CultureInfo.InvariantCulture, $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}");
    }
}

/// <summary>One notification card (DS "Notification"): priority icon, title, close X, body, time and jump link.
/// Urgent cards use the dark red ground. Text updates in place when a notice merges.</summary>
public sealed partial class NoticeCard : PanelContainer
{
    private readonly TextureRect _icon;
    private readonly KitLabel _title, _time, _link;
    private readonly Label _body;
    private readonly HBoxContainer _foot;
    private NotificationPriority _priority = (NotificationPriority)(-1);

    public event Action? Activated;
    public event Action? Dismissed;

    public NoticeCard(Notice notice)
    {
        CustomMinimumSize = new Vector2(340, 0);
        MouseFilter = MouseFilterEnum.Stop;
        var row = Ui.HBox(10);
        row.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(row);
        _icon = Ui.Icon("info", 20);
        _icon.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        row.AddChild(_icon);
        var col = Ui.VBox(2);
        col.MouseFilter = MouseFilterEnum.Ignore;
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(col);
        var head = Ui.HBox(8);
        head.MouseFilter = MouseFilterEnum.Ignore;
        _title = Ui.Paragraph("", TextStyle.CardTitle); // wraps: a cut title would hide what the card is about
        _title.MouseFilter = MouseFilterEnum.Ignore;
        head.AddChild(_title);
        var close = Ui.IconBtn("close", "Close", () => Dismissed?.Invoke(), null, bare: true, iconSize: 14);
        close.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        close.FocusMode = FocusModeEnum.None;
        head.AddChild(close);
        col.AddChild(head);
        _body = Ui.Paragraph("", TextStyle.Small);
        _body.MouseFilter = MouseFilterEnum.Ignore;
        col.AddChild(_body);
        _foot = Ui.HBox(8);
        _foot.MouseFilter = MouseFilterEnum.Ignore;
        _time = Ui.Text("", TextStyle.Caption);
        _time.AddThemeFontOverride("font", UiFonts.RegularTabular);
        _foot.AddChild(_time);
        _foot.AddChild(Ui.Spacer());
        _link = Ui.Text("", TextStyle.Caption, UiTokens.Focus);
        _link.AddThemeFontOverride("font", UiFonts.Bold);
        _foot.AddChild(_link);
        col.AddChild(Ui.Gap(0, 6));
        col.AddChild(_foot);
        Set(notice, 1);
    }

    /// <summary>Height the card needs. Wrapped text measures itself at its current width, and a card that is new or
    /// hidden has none yet: without the width it seems far too tall and would never show.</summary>
    public float MeasureHeight()
    {
        if (!IsVisibleInTree() || _body.Size.X < TextWidth)
        {
            Wrap(_title, TextWidth - CloseWidth);
            Wrap(_body, TextWidth);
        }
        return GetCombinedMinimumSize().Y;

        static void Wrap(Label label, float width)
        {
            label.Size = new Vector2(width, label.Size.Y);
            label.GetLineCount(); // wraps now instead of at the next draw
            label.UpdateMinimumSize(); // drops the height cached for the old width
        }
    }

    /// <summary>Text column: card width less padding, icon and gap. The title shares it with the close button.</summary>
    private const float TextWidth = 340 - 2 * 14 - 20 - 10, CloseWidth = 40;

    /// <summary>Shows <paramref name="notice"/>; <paramref name="count"/> above 1 adds "(3x)" to the title.</summary>
    public void Set(Notice notice, int count)
    {
        if (_priority != notice.Priority)
        {
            _priority = notice.Priority;
            var urgent = notice.Priority == NotificationPriority.Urgent;
            var box = urgent
                ? UiStyles.Box(UiTokens.UrgentFill, UiTokens.UrgentLine, 1, UiTokens.RadiusPanel, 14, 12)
                : UiStyles.Box(new Color(UiTokens.Surface, 0.98f), UiTokens.Line, 1, UiTokens.RadiusPanel, 14, 12);
            AddThemeStyleboxOverride("panel", box.WithShadow(10, 6));
            var (icon, color) = notice.Priority switch
            {
                NotificationPriority.Urgent => ("warning", UiTokens.DangerText),
                NotificationPriority.Warning => ("warning", UiTokens.Warning),
                _ => ("info", UiTokens.Focus),
            };
            _icon.Texture = UiIcons.Icon(icon, 20, Colors.White);
            _icon.SelfModulate = color;
        }
        _title.Text = count > 1 ? $"{notice.Title} ({count}x)" : notice.Title;
        _body.Text = notice.Body ?? "";
        _body.Visible = !string.IsNullOrEmpty(notice.Body);
        _time.Text = notice.Time ?? "";
        var opens = notice.Location is not null || notice.Clicked is not null;
        _link.Text = opens ? notice.Link ?? "Show on map" : "";
        _foot.Visible = _time.Text.Length > 0 || _link.Text.Length > 0;
        MouseDefaultCursorShape = opens ? CursorShape.PointingHand : CursorShape.Arrow;
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            AcceptEvent();
            Activated?.Invoke();
        }
    }
}

/// <summary>Priority of a simulation event as a notification (H01: urgent, warning, info). Urgent: something is lost
/// right now unless the player acts (fire, plague, raids, attacks, captured settlement), or a fire left a ruin that
/// waits to be cleared (DD-103). Warning: a problem that grows
/// (route problems, unhappy residents, pirates nearby, losses that already happened). Info: progress and results.</summary>
public static class NotificationRules
{
    /// <summary>Priority for <paramref name="type"/>. <paramref name="color"/> (the old toast colour) decides only for
    /// events the table does not list.</summary>
    public static NotificationPriority Priority(SimEventType type, Color color) => type switch
    {
        SimEventType.BuildingCaughtFire or SimEventType.BuildingBurnedDown or SimEventType.PlagueOutbreak
            or SimEventType.PirateRaidWarning or SimEventType.PirateRaid
            or SimEventType.SettlementLost or SimEventType.PlayerDefeated or SimEventType.AiInvasionLaunched
            or SimEventType.NativeWarDeclared or SimEventType.PiratesHiredAgainstYou
            or SimEventType.BuildingAttacked or SimEventType.ShipAttacked
            or SimEventType.PirateShipPlundered => NotificationPriority.Urgent,
        SimEventType.RouteWarning or SimEventType.ResidenceDowngraded
            or SimEventType.ResidentsEmigrated or SimEventType.ResidenceDecayed
            or SimEventType.BuildingDestroyed
            or SimEventType.ShipDestroyed or SimEventType.MineDepleted
            or SimEventType.MarketCartLost or SimEventType.EmbarkShipFull
            or SimEventType.UnitKilled or SimEventType.PirateWaveArrived
            or SimEventType.PirateNestFounded or SimEventType.PirateNestUpgraded
            or SimEventType.PirateRevierExpanded or SimEventType.PirateIntelUpdated
            or SimEventType.PirateTributeVoided or SimEventType.PirateCrewClash
            or SimEventType.PirateShipSurrendered or SimEventType.NativeVillageDestroyed
            or SimEventType.Notification or SimEventType.CommandRejected
            or SimEventType.DiplomacyOfferReceived or SimEventType.DiplomacyFavorPosted
            => NotificationPriority.Warning,
        SimEventType.MatchEnded or SimEventType.MatchContinued or SimEventType.DiplomacyFavorCompleted => NotificationPriority.Info,
        _ => color == Core.Palette.UiBad ? NotificationPriority.Warning : NotificationPriority.Info,
    };
}
