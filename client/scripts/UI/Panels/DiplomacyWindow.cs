using System.Text;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Natives;
using IslandEconomyRTS.Simulation.Systems.Pirates;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>D01 Diplomacy window (DD-068, Y). Left: incoming offer banners, one card per player with treaty and
/// relation, then the other parties (native tribes and pirate crews). Right: the selected party with the relation and
/// its factor lines, agreements, their trade offers and a fixed footer whose brass primary follows the state (Review
/// offer, Offer peace, Propose trade agreement, Offer alliance). Pay tribute opens an amount dialog with presets,
/// Declare war is a danger button with a confirmation that lists the effects and is hidden in peaceful mode.
/// Only reads sim state and submits diplomacy commands.</summary>
public sealed partial class DiplomacyWindow : UiWindow
{
    private enum PartyKind { Player, Natives, Pirates }

    private static readonly int[] TributePresets = [250, 500, 1000, 2500, 5000, 10000];

    private WindowFrame _frame = null!;
    private ScrollRegion _list = null!, _detail = null!;
    private HBoxContainer _footer = null!;
    private KitButton? _primary;
    private PartyKind _kind = PartyKind.Player;
    private int _selected;
    private string _listSig = "", _detailSig = "";
    private readonly List<(KitLabel Label, Func<string> Text)> _liveList = new(), _liveDetail = new(), _liveDialog = new();
    private readonly List<(KitButton Button, Func<string> Text)> _liveButtons = new();
    private ModalDialog? _dialog;
    private int _reviewFrom;
    private long _reviewCreated = -1;
    private SortedDictionary<int, PlayerScore>? _scores;
    private int _scoreAge;
    private readonly StringBuilder _sb = new(512);

    /// <summary>Opens the window with <paramref name="playerId"/> selected.</summary>
    public void OpenFor(int playerId)
    {
        _kind = PartyKind.Player;
        _selected = playerId;
        Open();
    }

    /// <summary>Selected party for tests and screenshots: 0 = player, 1 = natives, 2 = pirates, and its id.</summary>
    public (int Kind, int Id) SelectedParty => ((int)_kind, _selected);

    /// <summary>Selects a party (0 player, 1 natives, 2 pirates) by id.</summary>
    public void SelectParty(int kind, int id)
    {
        _kind = (PartyKind)Math.Clamp(kind, 0, 2);
        _selected = id;
        if (Visible) Refresh();
    }

    protected override void Build()
    {
        _frame = WindowChrome.Apply(this, Body, "Diplomacy", "Y", new Vector2(1440, 800));
        foreach (var side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
            _frame.Body.AddThemeConstantOverride(side, 0);

        var row = Ui.HBox(0);
        row.SizeFlagsVertical = SizeFlags.ExpandFill;
        _list = new ScrollRegion(UiTokens.S8);
        var left = Ui.Pad(_list, UiTokens.WindowPadding, 20, 24, 20);
        left.CustomMinimumSize = new Vector2(512, 0);
        left.SizeFlagsVertical = SizeFlags.ExpandFill;
        row.AddChild(left);
        row.AddChild(new ColorRect { Color = UiTokens.Line, CustomMinimumSize = new Vector2(1, 0), SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });

        var right = Ui.VBox(0);
        right.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        right.SizeFlagsVertical = SizeFlags.ExpandFill;
        _detail = new ScrollRegion(0);
        var detailPad = Ui.Pad(_detail, UiTokens.WindowPadding, 20, UiTokens.WindowPadding, 12);
        detailPad.SizeFlagsVertical = SizeFlags.ExpandFill;
        right.AddChild(detailPad);
        right.AddChild(Ui.Divider());
        _footer = Ui.HBox(UiTokens.S12);
        _footer.CustomMinimumSize = new Vector2(0, UiTokens.ButtonHeight);
        right.AddChild(Ui.Pad(_footer, UiTokens.WindowPadding, 16, UiTokens.WindowPadding, 16));
        row.AddChild(right);
        _frame.SetContent(row);

        Closed += CloseDialog;
        WindowShots.Attach(this);
    }

    public override void _UnhandledKeyInput(InputEvent e) => WindowChrome.HandleEnter(this, e, _primary);

    // ---------------------------------------------------------------- refresh

    public override void Refresh()
    {
        if (!Sim.State.Players.ContainsKey(Player)) return;
        if (_scores is null || _scoreAge++ % 8 == 0) _scores = ScoreRules.ComputeAll(Sim);
        EnsureSelection();

        var ls = ListSignature();
        if (ls != _listSig)
        {
            _listSig = ls;
            BuildList();
        }
        var ds = DetailSignature();
        if (ds != _detailSig)
        {
            _detailSig = ds;
            BuildDetail();
        }
        foreach (var (label, text) in _liveList) if (IsInstanceValid(label)) label.Text = text();
        foreach (var (label, text) in _liveDetail) if (IsInstanceValid(label)) label.Text = text();
        foreach (var (label, text) in _liveDialog) if (IsInstanceValid(label)) label.Text = text();
        foreach (var (button, text) in _liveButtons) if (IsInstanceValid(button)) button.Text = text();

        // The offer under review was answered, withdrawn or expired.
        if (_reviewCreated >= 0 && _dialog is not null && IsInstanceValid(_dialog))
        {
            var rel = DiplomacyRules.GetRelation(Sim, Player, _reviewFrom);
            if (rel?.PendingOffer is not { } o || o.ProposerId != _reviewFrom || o.CreatedTick != _reviewCreated) CloseDialog();
        }
    }

    private IEnumerable<PlayerState> Others() =>
        Sim.State.Players.Values.Where(p => p.Id != Player).OrderBy(p => p.Id);

    private IEnumerable<NativeTribeState> Tribes()
    {
        var tick = Sim.State.Tick;
        foreach (var t in Sim.State.NativeTribes)
        {
            var rel = t.FindRelation(Player);
            if (rel is null) continue;
            if (t.Status == NativeTribeStatus.Destroyed ? rel.IsCursed(tick) : rel.Discovered || rel.AtWar) yield return t;
        }
    }

    private IEnumerable<PirateCrewState> Crews()
    {
        var intel = Sim.State.Players.TryGetValue(Player, out var me) ? me.PirateIntel : null;
        foreach (var c in Sim.State.PirateCrews)
        {
            if (c.Status != PirateCrewStatus.Active) continue;
            var known = intel is not null && intel.TryGetValue(c.Id, out var i) && i.Level != PirateIntelLevel.None;
            if (known || c.HasTributeFrom(Player, Sim.State.Tick)) yield return c;
        }
    }

    private void EnsureSelection()
    {
        var valid = _kind switch
        {
            PartyKind.Player => _selected != Player && Sim.State.Players.ContainsKey(_selected),
            PartyKind.Natives => Tribes().Any(t => t.Id == _selected),
            _ => Crews().Any(c => c.Id == _selected),
        };
        if (valid) return;
        _kind = PartyKind.Player;
        var withOffer = Others().FirstOrDefault(p => IncomingOffer(p.Id) is not null);
        _selected = (withOffer ?? Others().FirstOrDefault(p => !p.IsDefeated) ?? Others().FirstOrDefault())?.Id ?? 0;
        if (_selected != 0) return;
        if (Tribes().FirstOrDefault() is { } tribe) { _kind = PartyKind.Natives; _selected = tribe.Id; }
        else if (Crews().FirstOrDefault() is { } crew) { _kind = PartyKind.Pirates; _selected = crew.Id; }
    }

    private DiplomaticOfferState? IncomingOffer(int other)
    {
        var rel = DiplomacyRules.GetRelation(Sim, Player, other);
        return rel?.PendingOffer is { } o && o.TargetId == Player && o.ProposerId == other ? o : null;
    }

    private string ListSignature()
    {
        _sb.Clear();
        _sb.Append((int)_kind).Append(':').Append(_selected).Append('|');
        foreach (var p in Others())
        {
            var o = IncomingOffer(p.Id);
            _sb.Append(p.Id).Append(p.Name).Append(p.IsDefeated).Append((int)DiplomacyRules.GetStatus(Sim, Player, p.Id))
                .Append(',').Append(DiplomacyRules.GetOpinion(Sim, Player, p.Id))
                .Append(',').Append(o is null ? "-" : $"{o.Kind}{o.ProposedStatus}{o.GoldAmount}{o.CreatedTick}").Append(';');
        }
        foreach (var t in Tribes())
        {
            var (text, _) = DiplomacyText.NativeStanding(Sim, t, Player);
            _sb.Append('n').Append(t.Id).Append(text).Append(';');
        }
        foreach (var c in Crews())
            _sb.Append('c').Append(c.Id).Append(c.HasTributeFrom(Player, Sim.State.Tick)).Append(c.NestBuildingId).Append(';');
        return _sb.ToString();
    }

    // ---------------------------------------------------------------- left column

    private void BuildList()
    {
        _list.Clear();
        _liveList.Clear();
        var content = _list.Content;

        var banners = 0;
        foreach (var p in Others())
        {
            if (IncomingOffer(p.Id) is not { } offer) continue;
            content.AddChild(OfferBanner(p, offer));
            banners++;
        }
        if (banners > 0) content.AddChild(Ui.Gap(0, 12));

        var players = 0;
        foreach (var p in Others())
        {
            content.AddChild(PlayerCard(p));
            players++;
        }
        if (players == 0) content.AddChild(Ui.Paragraph("You are the only player in this match.", TextStyle.Small, UiTokens.Text3));

        content.AddChild(Ui.Gap(0, 24));
        content.AddChild(Ui.Overline("Other parties", true));
        content.AddChild(Ui.Gap(0, 2));
        var parties = 0;
        foreach (var t in Tribes()) { content.AddChild(TribeCard(t)); parties++; }
        foreach (var c in Crews()) { content.AddChild(CrewCard(c)); parties++; }
        if (parties == 0)
        {
            var m = Sim.State.Match;
            var text = !m.NativesEnabled && !m.PiratesEnabled ? "No natives and no pirates in this match."
                : "You have not met natives or pirates yet. Explore with a ship to find them.";
            content.AddChild(Ui.Paragraph(text, TextStyle.Small, UiTokens.Text3));
        }
    }

    private Control OfferBanner(PlayerState from, DiplomaticOfferState offer)
    {
        var warn = offer.Kind == DiplomaticOfferKind.Ultimatum;
        var tone = warn ? Tone.Warning : Tone.Info;
        var panel = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand };
        panel.CustomMinimumSize = new Vector2(0, 64);
        var fill = UiTokens.ToneFill(tone);
        panel.AddThemeStyleboxOverride("panel", UiStyles.Box(fill, fill.Lerp(UiTokens.ToneText(tone), 0.18f), 1, UiTokens.RadiusCard, 14, 10));
        var row = Ui.HBox(12);
        panel.AddChild(row);
        var icon = Ui.Icon(warn ? "warning" : "diplomacy", 22, UiTokens.ToneText(tone));
        icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(icon);
        var col = Ui.VBox(1);
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        col.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        col.AddChild(Ui.Text(DiplomacyText.OfferTitle(offer, from.Name), TextStyle.CardTitle, ellipsis: true));
        var expiry = Ui.Text("", TextStyle.Caption, UiTokens.Text2);
        var expires = offer.ExpiresTick;
        _liveList.Add((expiry, () => $"Expires in {DiplomacyText.Clock(DiplomacyText.SecondsUntil(Sim, expires))}"));
        expiry.Text = _liveList[^1].Text();
        col.AddChild(expiry);
        row.AddChild(col);
        var review = Ui.Text("Review", TextStyle.SmallStrong, UiTokens.ToneText(tone));
        review.AddThemeFontOverride("font", UiFonts.Bold);
        review.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(review);
        WindowChrome.IgnoreMouse(row);
        var id = from.Id;
        panel.TooltipText = "Review the offer";
        panel.GuiInput += e =>
        {
            if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
            panel.AcceptEvent();
            SelectParty(0, id);
            OpenReview(id);
        };
        return panel;
    }

    private Control PlayerCard(PlayerState p)
    {
        var status = DiplomacyRules.GetStatus(Sim, Player, p.Id);
        var team = DiplomacyRules.AreFixedTeamAllies(Sim, Player, p.Id);
        var relation = DiplomacyRules.GetOpinion(Sim, Player, p.Id);

        var row = Ui.HBox(10);
        row.AddChild(SwatchColumn(Palette.FromHex(p.Color), 14, 3, 6));
        var main = Ui.VBox(0);
        main.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var head = Ui.HBox(8);
        var names = Ui.VBox(0);
        names.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        names.AddChild(Ui.Text(p.Name, TextStyle.BannerTitle, ellipsis: true));
        names.AddChild(Ui.Text(DiplomacyText.Kind(Sim, p), TextStyle.Caption));
        head.AddChild(names);
        var pill = p.IsDefeated ? Ui.Status("Defeated")
            : team ? Ui.Status("Team", Tone.Success)
            : Ui.Status(DiplomacyText.Status(status), DiplomacyText.StatusTone(status));
        pill.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        head.AddChild(pill);
        main.AddChild(head);
        main.AddChild(Ui.Gap(0, 6));
        main.AddChild(RelationRow(relation));
        row.AddChild(main);

        var card = new SelectCard(row, 84, 16, 10) { Selected = _kind == PartyKind.Player && _selected == p.Id };
        var id = p.Id;
        card.Pressed += () => SelectParty(0, id);
        return card;
    }

    private static Control RelationRow(int relation)
    {
        var row = Ui.HBox(0);
        row.AddChild(WindowChrome.Cell("Relation", TextStyle.Caption, null, 64));
        var bar = new ThinBar(relation / 100f, DiplomacyText.RelationColor(relation), 5) { CustomMinimumSize = new Vector2(240, 5) };
        row.AddChild(bar);
        var value = WindowChrome.Cell($"{relation} / 100", TextStyle.Caption, UiTokens.Text2, 0, HorizontalAlignment.Right);
        value.AddThemeFontOverride("font", UiFonts.SemiBoldTabular);
        row.AddChild(value);
        return row;
    }

    private Control TribeCard(NativeTribeState t)
    {
        var (standing, tone) = DiplomacyText.NativeStanding(Sim, t, Player);
        var island = Sim.Map.GetIsland(t.IslandId)?.Name;
        var where = t.Status == NativeTribeStatus.Destroyed ? "Village destroyed, the curse still lasts"
            : $"Village{(island is null ? "" : $" on {island}")}, trades {DiplomacyText.Good(Sim, t.OfferResource)}";
        var card = PartyCard("natives", t.Name, where, standing, tone, _kind == PartyKind.Natives && _selected == t.Id);
        var id = t.Id;
        card.Pressed += () => SelectParty(1, id);
        return card;
    }

    private Control CrewCard(PirateCrewState c)
    {
        var tribute = c.HasTributeFrom(Player, Sim.State.Tick);
        var known = NestKnown(c);
        var where = known ? $"{PirateView.StageName(Sim, c)}, raids ships and coastal towns" : "Nest not found yet, raids ships and coastal towns";
        var card = PartyCard("pirates", PirateView.CrewName(Sim, c.Id), where, tribute ? "Tribute paid" : "Hostile",
            tribute ? Tone.Success : Tone.Danger, _kind == PartyKind.Pirates && _selected == c.Id);
        var id = c.Id;
        card.Pressed += () => SelectParty(2, id);
        return card;
    }

    private static SelectCard PartyCard(string icon, string name, string description, string pillText, Tone tone, bool selected)
    {
        var row = Ui.HBox(12);
        var ic = Ui.Icon(icon, 24, UiTokens.Text2);
        ic.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(ic);
        var col = Ui.VBox(0);
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        col.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        col.AddChild(Ui.Text(name, TextStyle.BodyStrong, ellipsis: true));
        col.AddChild(Ui.Text(description, TextStyle.Small, UiTokens.Text3, ellipsis: true));
        row.AddChild(col);
        var pill = Ui.Status(pillText, tone);
        row.AddChild(pill);
        return new SelectCard(row, 64, 16, 10) { Selected = selected };
    }

    private static Control SwatchColumn(Color color, int size, int radius, int top)
    {
        var col = Ui.VBox(0);
        col.AddChild(Ui.Gap(0, top));
        var swatch = new Panel { CustomMinimumSize = new Vector2(size, size), MouseFilter = MouseFilterEnum.Ignore };
        swatch.AddThemeStyleboxOverride("panel", UiStyles.Box(color, null, 0, radius));
        col.AddChild(swatch);
        col.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        return col;
    }

    // ---------------------------------------------------------------- detail

    private string DetailSignature()
    {
        _sb.Clear();
        var tick = Sim.State.Tick;
        _sb.Append((int)_kind).Append(':').Append(_selected).Append(Sim.State.Match.PeacefulMode).Append('|');
        switch (_kind)
        {
            case PartyKind.Player when Sim.State.Players.TryGetValue(_selected, out var p):
                var rel = DiplomacyRules.GetRelation(Sim, Player, p.Id);
                _sb.Append(p.IsDefeated).Append((int)DiplomacyRules.GetStatus(Sim, Player, p.Id))
                    .Append(Sim.State.Settlements.Values.Count(s => s.OwnerId == p.Id)).Append('|');
                foreach (var f in DiplomacyRules.GetOpinionBreakdown(Sim, Player, p.Id).Factors) _sb.Append(f.Label).Append(f.Delta).Append(',');
                if (rel?.PendingOffer is { } o) _sb.Append("o").Append(o.ProposerId).Append(o.Kind).Append(o.ProposedStatus).Append(o.CreatedTick);
                if (rel?.Reparations is { } r) _sb.Append("r").Append(r.PayerId).Append(r.GoldPerMinute);
                if (rel?.ActiveFavor is { } fav) _sb.Append("f").Append(fav.SettlementId).Append(fav.ResourceId).Append(fav.Amount).Append(FavorShip(fav));
                _sb.Append("t").Append(TributeCooldown(rel) > 0).Append(Treasury >= SendTributeCommand.MinTribute);
                foreach (var s in Sim.State.Settlements.Values)
                    if (s.OwnerId == p.Id)
                        foreach (var offer in s.TradeOffers) _sb.Append(offer.Mode).Append(offer.Resource).Append(offer.Price).Append(',');
                break;
            case PartyKind.Natives when Sim.State.FindNativeTribe(_selected) is { } t:
                var nr = t.FindRelation(Player);
                _sb.Append(t.Status).Append(DiplomacyText.NativeStanding(Sim, t, Player).Text).Append(nr?.IsCursed(tick))
                    .Append(Math.Round(nr?.Credit ?? 0, 1)).Append(NativeTradeRules.Offer(Sim, t))
                    .Append(Math.Round((nr?.Friendship ?? 0) * 2));
                break;
            case PartyKind.Pirates when Sim.State.FindPirateCrew(_selected) is { } c:
                _sb.Append(c.Status).Append(NestKnown(c)).Append(c.HasTributeFrom(Player, tick)).Append(c.NestBuildingId).Append(c.NestStage);
                foreach (var k in c.Contracts) if (k.PlayerId == Player && k.ExpiresTick > tick) _sb.Append(k.TargetPlayerId).Append(',');
                break;
        }
        return _sb.ToString();
    }

    private int Treasury => Sim.State.Players.TryGetValue(Player, out var me) ? me.Treasury : 0;

    private void BuildDetail()
    {
        _detail.Clear();
        _liveDetail.Clear();
        _liveButtons.Clear();
        WindowChrome.Clear(_footer);
        _primary = null;
        switch (_kind)
        {
            case PartyKind.Player when Sim.State.Players.TryGetValue(_selected, out var p):
                BuildPlayerDetail(p);
                break;
            case PartyKind.Natives when Sim.State.FindNativeTribe(_selected) is { } t:
                BuildTribeDetail(t);
                break;
            case PartyKind.Pirates when Sim.State.FindPirateCrew(_selected) is { } c:
                BuildCrewDetail(c);
                break;
            default:
                _detail.Content.AddChild(Ui.Paragraph("Nobody to talk to yet.", TextStyle.Body, UiTokens.Text3));
                break;
        }
    }

    private Control Header(Control mark, string name, string subtitle, Pill pill, Action? showOnMap, out KitLabel sub)
    {
        var row = Ui.HBox(12);
        mark.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        row.AddChild(mark);
        var col = Ui.VBox(2);
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        col.AddChild(Ui.Text(name, TextStyle.WindowTitle, ellipsis: true));
        sub = Ui.Text(subtitle, TextStyle.Small, UiTokens.Text2, ellipsis: true);
        col.AddChild(sub);
        row.AddChild(col);
        pill.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        var pillBox = Ui.VBox(0);
        pillBox.AddChild(Ui.Gap(0, 8));
        pillBox.AddChild(pill);
        row.AddChild(pillBox);
        if (showOnMap is not null)
        {
            var go = WindowChrome.NoFocus(Ui.IconBtn("goto", "Show on map", showOnMap));
            go.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            row.AddChild(go);
        }
        return row;
    }

    private void Section(string overline, bool divider = true)
    {
        var c = _detail.Content;
        if (!divider) c.AddChild(Ui.Gap(0, 24));
        else if (c.GetChildCount() > 0)
        {
            c.AddChild(Ui.Gap(0, 16));
            c.AddChild(Ui.Divider());
            c.AddChild(Ui.Gap(0, 16));
        }
        c.AddChild(Ui.Overline(overline, true));
        c.AddChild(Ui.Gap(0, 6));
    }

    /// <summary>Factor line: label left, signed value right (relation table, 672 wide).</summary>
    private static Control FactorLine(string label, string value, Color valueColor, TooltipSpec? tip)
    {
        var row = tip is null ? Ui.HBox(8) : new TipRow(tip);
        row.CustomMinimumSize = new Vector2(0, 26);
        var l = WindowChrome.Cell(label, TextStyle.Secondary, UiTokens.Text2, 0);
        row.AddChild(l);
        var v = WindowChrome.Cell(value, TextStyle.Secondary, valueColor, 60, HorizontalAlignment.Right);
        v.AddThemeFontOverride("font", UiFonts.BoldTabular);
        row.AddChild(v);
        var wrap = Ui.HBox(0);
        row.CustomMinimumSize = new Vector2(672, 26);
        row.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        wrap.AddChild(row);
        return wrap;
    }

    /// <summary>Agreement or fact row: icon, label, state text right (386 wide), optional action after it.</summary>
    private static TipRow FactRow(string icon, Color iconColor, string label, string state, Color stateColor, TooltipSpec tip, Control? action = null)
    {
        var row = new TipRow(tip, 10) { CustomMinimumSize = new Vector2(0, 28) };
        var ic = Ui.Icon(icon, 16, iconColor);
        ic.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(ic);
        row.AddChild(WindowChrome.Cell(label, TextStyle.Small, UiTokens.Text, 220));
        var s = WindowChrome.Cell(state, TextStyle.SmallStrong, stateColor, 0, HorizontalAlignment.Right);
        s.SizeFlagsHorizontal = SizeFlags.Fill;
        s.CustomMinimumSize = new Vector2(150, 0);
        row.AddChild(s);
        if (action is not null)
        {
            row.AddChild(Ui.Gap(4));
            action.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            row.AddChild(action);
        }
        return row;
    }

    // ---- player ----

    private void BuildPlayerDetail(PlayerState p)
    {
        var c = _detail.Content;
        var status = DiplomacyRules.GetStatus(Sim, Player, p.Id);
        var team = DiplomacyRules.AreFixedTeamAllies(Sim, Player, p.Id);
        var rel = DiplomacyRules.GetRelation(Sim, Player, p.Id);
        var breakdown = DiplomacyRules.GetOpinionBreakdown(Sim, Player, p.Id);
        var pill = p.IsDefeated ? Ui.Status("Defeated") : team ? Ui.Status("Team", Tone.Success)
            : Ui.Status(DiplomacyText.Status(status), DiplomacyText.StatusTone(status));
        var mark = SwatchColumn(Palette.FromHex(p.Color), 18, 4, 9);
        var post = MainTradingPost(p.Id);
        c.AddChild(Header(mark, p.Name, PlayerSubtitle(p), pill, post == 0 ? null : () => JumpToBuilding(post), out var sub));
        _liveDetail.Add((sub, () => PlayerSubtitle(p)));

        // Relation with its factors.
        Section($"Relation {breakdown.Total} / 100", false);
        foreach (var f in breakdown.Factors)
        {
            var thirds = f.Label switch
            {
                "Gemeinsamer Feind" => DiplomacyText.Names(ThirdParties(p.Id, (o, me) => o == DiplomaticStatus.War && me == DiplomaticStatus.War)),
                "Vertrag mit Feind" => DiplomacyText.Names(ThirdParties(p.Id, (o, me) => o == DiplomaticStatus.War && me is DiplomaticStatus.Alliance or DiplomaticStatus.TradeAgreement)),
                _ => "",
            };
            var baseLine = f.Label is "Basis" or "Festes Team";
            var help = DiplomacyText.FactorHelp(f.Label);
            c.AddChild(FactorLine(DiplomacyText.Factor(f.Label, thirds), baseLine ? f.Delta.ToString() : DiplomacyText.Signed(f.Delta),
                baseLine ? UiTokens.Text2 : f.Delta >= 0 ? UiTokens.Success : UiTokens.DangerText,
                help.Length == 0 ? null : new TooltipSpec(DiplomacyText.Factor(f.Label, thirds), help)));
        }
        if (breakdown.Factors.Sum(f => f.Delta) != breakdown.Total)
            c.AddChild(Ui.Text("The relation stays between 0 and 100.", TextStyle.Caption, UiTokens.Text3));

        // Agreements.
        Section("Agreements");
        if (team)
        {
            c.AddChild(FactRow("check", UiTokens.Success, "Alliance", "Fixed team", UiTokens.Success,
                new TooltipSpec("Fixed team", "Team members are allied for the whole match. They share wars and trade freely.")));
        }
        else
        {
            AgreementRow(p, status, DiplomaticStatus.TradeAgreement);
            AgreementRow(p, status, DiplomaticStatus.Alliance);
        }
        if (rel?.PendingOffer is { } own && own.ProposerId == Player)
        {
            var expires = own.ExpiresTick;
            var row = FactRow("clock", UiTokens.Text2, $"Your offer: {DiplomacyText.Status(own.ProposedStatus).ToLowerInvariant()}", "", UiTokens.Text2,
                new TooltipSpec("Your offer", $"{p.Name} can accept or decline. The offer runs out after {DiplomacyRules.OfferDurationSeconds / 60} minutes."));
            var state = (KitLabel)row.GetChild(2);
            _liveDetail.Add((state, () => $"Waiting, {DiplomacyText.Clock(DiplomacyText.SecondsUntil(Sim, expires))} left"));
            state.Text = _liveDetail[^1].Text();
            c.AddChild(row);
        }
        if (rel?.Reparations is { } rep)
        {
            var pay = rep.PayerId == Player;
            var row = FactRow("coin", pay ? UiTokens.DangerText : UiTokens.Success, pay ? "You pay war reparations" : "You receive war reparations",
                "", pay ? UiTokens.DangerText : UiTokens.Success,
                new TooltipSpec("War reparations", $"{DiplomacyText.Coins(rep.GoldPerMinute)} per minute go from the loser to the winner of the last war.",
                    pay ? "Declaring war again stops the payments and costs relation." : null));
            var state = (KitLabel)row.GetChild(2);
            var r = rep;
            _liveDetail.Add((state, () => $"{r.GoldPerMinute} / min, {DiplomacyText.Clock(SimTime.TicksToSeconds(r.RemainingTicks))} left"));
            state.Text = _liveDetail[^1].Text();
            c.AddChild(row);
        }
        if (rel?.ActiveFavor is { } favor && favor.TargetPlayerId == Player && favor.RequesterId == p.Id)
            c.AddChild(FavorBlock(p, favor));

        // Their trade offers.
        if (!team)
        {
            Section("Their trade offers");
            var count = 0;
            foreach (var s in Sim.State.Settlements.Values.OrderBy(s => s.Id))
            {
                if (s.OwnerId != p.Id) continue;
                foreach (var offer in s.TradeOffers)
                {
                    if (count++ >= 12) break;
                    var row = Ui.HBox(12);
                    row.CustomMinimumSize = new Vector2(0, 44);
                    var icon = Ui.Goods(offer.Resource, 28);
                    icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                    row.AddChild(icon);
                    var verb = offer.Mode == TradeOfferMode.Sell ? "Sells" : "Buys";
                    row.AddChild(WindowChrome.Cell($"{verb} {DiplomacyText.Good(Sim, offer.Resource)}", TextStyle.BodyStrong, null, 220));
                    row.AddChild(WindowChrome.Cell($"{offer.Price} coins per t", TextStyle.Secondary, UiTokens.Text2, 160));
                    row.AddChild(WindowChrome.Cell($"at {s.Name}", TextStyle.Small, UiTokens.Text3, 240));
                    c.AddChild(row);
                }
            }
            if (count == 0) c.AddChild(Ui.Text("No trade offers right now.", TextStyle.Secondary, UiTokens.Text3));
            c.AddChild(Ui.Gap(0, 8));
            c.AddChild(Ui.Paragraph(DiplomacyRules.CanTrade(Sim, Player, p.Id)
                ? "You can trade at their Trading Posts. Sail a ship there and open the trade menu."
                : "Offers become usable at their Trading Posts after a trade agreement.", TextStyle.Caption, UiTokens.Text3));
        }

        BuildPlayerFooter(p, rel, status, team);
    }

    private string PlayerSubtitle(PlayerState p)
    {
        var settlements = Sim.State.Settlements.Values.Count(s => s.OwnerId == p.Id);
        var score = _scores is not null && _scores.TryGetValue(p.Id, out var sc) ? sc.Total : 0;
        var kind = DiplomacyText.Kind(Sim, p);
        if (p.IsDefeated) return $"{kind}. Out of the match.";
        return $"{kind}. {settlements} settlement{(settlements == 1 ? "" : "s")}, {DiplomacyText.N(score)} score";
    }

    private List<string> ThirdParties(int other, Func<DiplomaticStatus, DiplomaticStatus, bool> match)
    {
        var names = new List<string>();
        foreach (var third in Sim.State.Players.Values.OrderBy(x => x.Id))
        {
            if (third.Id == Player || third.Id == other) continue;
            if (match(DiplomacyRules.GetStatus(Sim, other, third.Id), DiplomacyRules.GetStatus(Sim, Player, third.Id))) names.Add(third.Name);
        }
        return names;
    }

    private void AgreementRow(PlayerState p, DiplomaticStatus status, DiplomaticStatus level)
    {
        var name = DiplomacyText.Status(level);
        var body = DiplomacyText.StatusEffect(level, p.Name);
        if (p.IsAi)
        {
            var (accept, counter) = DiplomacyText.AiThresholds(Sim, Player, p.Id, level);
            body += $"\n\nAn AI agrees from relation {accept}. From {counter} it asks for coins first.";
        }
        var tip = new TooltipSpec(name, body, "Either side can end it at any time.");
        var next = status switch
        {
            DiplomaticStatus.War => DiplomaticStatus.Peace,
            DiplomaticStatus.Peace => DiplomaticStatus.TradeAgreement,
            DiplomaticStatus.TradeAgreement => DiplomaticStatus.Alliance,
            _ => (DiplomaticStatus?)null,
        };
        if (status >= level)
        {
            KitButton? end = null;
            if (status == level && !p.IsDefeated)
            {
                end = WindowChrome.NoFocus(Ui.Btn("End", ButtonKind.Ghost, () => ConfirmCancel(p.Id), size: ButtonSize.Compact,
                    tip: new TooltipSpec($"End the {name.ToLowerInvariant()}", "Asks for confirmation first.")));
                end.CustomMinimumSize = new Vector2(64, 28);
            }
            _detail.Content.AddChild(FactRow("check", UiTokens.Success, name, "In force", UiTokens.Success, tip, end));
        }
        else if (level == next)
            _detail.Content.AddChild(FactRow("close", UiTokens.DangerText, name, "None", UiTokens.DangerText, tip));
        else
        {
            var needs = level == DiplomaticStatus.TradeAgreement ? "Needs peace" : "Needs a trade agreement";
            _detail.Content.AddChild(FactRow("lock", UiTokens.Text3, name, needs, UiTokens.Text3, tip));
        }
    }

    private Control FavorBlock(PlayerState p, DiplomaticFavorState favor)
    {
        var box = Ui.VBox(8);
        box.AddChild(Ui.Gap(0, 8));
        var row = Ui.HBox(12);
        var icon = Ui.Goods(favor.ResourceId, 28);
        icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(icon);
        var col = Ui.VBox(2);
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var town = Sim.State.Settlements.TryGetValue(favor.SettlementId, out var s) ? s.Name : "their Trading Post";
        col.AddChild(Ui.Text($"{p.Name} asks for {favor.Amount} t {DiplomacyText.Good(Sim, favor.ResourceId)} at {town}", TextStyle.BodyStrong, ellipsis: true));
        var reward = Ui.Text("", TextStyle.Small, UiTokens.Text2, ellipsis: true);
        var expires = favor.ExpiresTick;
        var gold = favor.GoldReward;
        var opinion = favor.OpinionReward;
        _liveDetail.Add((reward, () => $"Reward {DiplomacyText.Coins(gold)} and relation +{opinion}. Expires in {DiplomacyText.Clock(DiplomacyText.SecondsUntil(Sim, expires))}."));
        reward.Text = _liveDetail[^1].Text();
        col.AddChild(reward);
        row.AddChild(col);
        var ship = FavorShip(favor);
        var deliver = WindowChrome.NoFocus(Ui.Btn("Deliver", ButtonKind.Secondary, () =>
        {
            if (FavorShip(favor) is var id and not 0) Submit(new DeliverFavorCommand(id, p.Id));
        }, size: ButtonSize.Compact, disabledReason: ship == 0
            ? $"Dock a ship with {favor.Amount} t {DiplomacyText.Good(Sim, favor.ResourceId)} at {town} first." : null));
        deliver.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(deliver);
        if (s is not null && s.TradingPostBuildingId != 0)
        {
            var post = s.TradingPostBuildingId;
            var go = WindowChrome.NoFocus(Ui.IconBtn("goto", "Show on map", () => JumpToBuilding(post)));
            go.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            row.AddChild(go);
        }
        box.AddChild(row);
        return box;
    }

    private int FavorShip(DiplomaticFavorState favor)
    {
        foreach (var ship in Sim.State.Ships.Values.OrderBy(s => s.Id))
            if (ship.OwnerId == Player && ship.DockedAtId == favor.SettlementId && ship.CargoAmount(favor.ResourceId) >= favor.Amount)
                return ship.Id;
        return 0;
    }

    private double TributeCooldown(DiplomaticRelationState? rel)
    {
        if (rel is null || rel.LastTributeTick <= 0) return 0;
        var end = rel.LastTributeTick + SimTime.SecondsToTicks(DiplomacyRules.TributeCooldownSeconds);
        return DiplomacyText.SecondsUntil(Sim, end);
    }

    private void BuildPlayerFooter(PlayerState p, DiplomaticRelationState? rel, DiplomaticStatus status, bool team)
    {
        if (p.IsDefeated)
        {
            _footer.AddChild(Ui.Reason($"{p.Name} is out of the match. Nothing to negotiate."));
            return;
        }
        var id = p.Id;
        var incoming = IncomingOffer(p.Id);
        var outgoing = rel?.PendingOffer is { } o && o.ProposerId == Player ? o : null;
        DiplomaticStatus? next = team ? null : status switch
        {
            DiplomaticStatus.War => DiplomaticStatus.Peace,
            DiplomaticStatus.Peace => DiplomaticStatus.TradeAgreement,
            DiplomaticStatus.TradeAgreement => DiplomaticStatus.Alliance,
            _ => null,
        };

        if (incoming is not null)
        {
            _primary = Ui.Btn("Review offer", ButtonKind.Primary, () => OpenReview(id), "Enter", "diplomacy",
                new TooltipSpec(DiplomacyText.OfferTitle(incoming, p.Name), "Read what changes, then accept or decline."));
        }
        else if (next is { } n)
        {
            var (text, icon) = n switch
            {
                DiplomaticStatus.Peace => ("Offer peace", "diplomacy"),
                DiplomaticStatus.TradeAgreement => ("Propose trade agreement", "trade"),
                _ => ("Offer alliance", "diplomacy"),
            };
            _primary = Ui.Btn(text, ButtonKind.Primary, () => Submit(new ProposeDiplomacyCommand(id, n)), "Enter", icon,
                new TooltipSpec(text, DiplomacyText.StatusEffect(n, p.Name), ProposalExpectation(p, n)),
                outgoing is not null ? $"Waiting for {p.Name} to answer your offer." : null);
        }
        if (_primary is not null)
        {
            WindowChrome.NoFocus(_primary);
            _primary.CustomMinimumSize = new Vector2(Math.Max(240, _primary.CustomMinimumSize.X), _primary.CustomMinimumSize.Y);
            _footer.AddChild(_primary);
        }

        var tribute = WindowChrome.NoFocus(Ui.Btn("Pay tribute", ButtonKind.Secondary, () => OpenTribute(id), icon: "coin",
            tip: new TooltipSpec("Pay tribute", "A gift of coins raises their opinion of you, up to +12 per gift.", "Once per minute per player.")));
        tribute.CustomMinimumSize = new Vector2(176, tribute.CustomMinimumSize.Y);
        var cooldown = TributeCooldown(rel);
        if (cooldown > 0)
        {
            tribute.DisabledReason = "You can pay tribute to the same player once per minute.";
            _liveButtons.Add((tribute, () => $"Tribute in {DiplomacyText.Clock(TributeCooldown(DiplomacyRules.GetRelation(Sim, Player, id)))}"));
            tribute.Text = _liveButtons[^1].Text();
        }
        else if (Treasury < SendTributeCommand.MinTribute)
            tribute.DisabledReason = $"The smallest tribute is {DiplomacyText.Coins(SendTributeCommand.MinTribute)}. You have {DiplomacyText.Coins(Treasury)}.";
        _footer.AddChild(tribute);

        // Preview of the step after the next one, disabled with the reason.
        if (incoming is null && next is DiplomaticStatus.Peace or DiplomaticStatus.TradeAgreement)
        {
            var (later, reason) = next == DiplomaticStatus.Peace
                ? ("Propose trade agreement", "Make peace first.")
                : ("Offer alliance", "Needs a trade agreement first.");
            var preview = WindowChrome.NoFocus(Ui.Btn(later, ButtonKind.Secondary, disabledReason: reason));
            _footer.AddChild(preview);
        }

        if (team) _footer.AddChild(Ui.Reason("Fixed team. Treaties do not change in this match."));
        _footer.AddChild(Ui.Spacer());
        if (!Sim.State.Match.PeacefulMode && !team && status != DiplomaticStatus.War)
        {
            var war = WindowChrome.NoFocus(Ui.Btn("Declare war", ButtonKind.Danger, () => ConfirmWar(id),
                tip: new TooltipSpec("Declare war", "Asks for confirmation and lists what happens.")));
            war.CustomMinimumSize = new Vector2(164, war.CustomMinimumSize.Y);
            _footer.AddChild(war);
        }
    }

    private string ProposalExpectation(PlayerState p, DiplomaticStatus proposed)
    {
        if (!p.IsAi) return $"{p.Name} has {DiplomacyRules.OfferDurationSeconds / 60} minutes to answer.";
        var relation = DiplomacyRules.GetOpinion(Sim, Player, p.Id);
        var (accept, counter) = DiplomacyText.AiThresholds(Sim, Player, p.Id, proposed);
        if (relation >= accept) return $"Relation {relation}. {p.Name} agrees from {accept}, so expect a yes.";
        if (relation >= counter) return $"Relation {relation}. Below {accept} {p.Name} asks for coins first.";
        return $"Relation {relation}. {p.Name} refuses below {counter}. Trade or pay tribute first.";
    }

    // ---- natives ----

    private void BuildTribeDetail(NativeTribeState t)
    {
        var c = _detail.Content;
        var rel = t.FindRelation(Player);
        var (standing, tone) = DiplomacyText.NativeStanding(Sim, t, Player);
        var island = Sim.Map.GetIsland(t.IslandId)?.Name;
        var offer = DiplomacyText.Good(Sim, t.OfferResource);
        var subtitle = t.Status == NativeTribeStatus.Destroyed ? "Their village is destroyed."
            : $"Native village{(island is null ? "" : $" on {island}")}. Trades {offer} for {DiplomacyText.AcceptedGoods(Sim)}.";
        var mark = Ui.Icon("natives", 24, UiTokens.Text2);
        var hut = t.ChiefHutBuildingId;
        c.AddChild(Header(WrapTop(mark, 6), t.Name, subtitle, Ui.Status(standing, tone),
            hut != 0 && Sim.State.Buildings.ContainsKey(hut) ? () => JumpToBuilding(hut) : null, out _));

        var tier = NativeTradeRules.FriendshipTier(Sim, rel);
        Section($"Friendship: {DiplomacyText.Tier(Sim, tier)}", false);
        if (NativeView.NextTierProgress(Sim, t, Player) is { } next)
        {
            var bar = new ThinBar((float)(next.Tons / Math.Max(1, next.Next)), UiTokens.Success, 5) { CustomMinimumSize = new Vector2(240, 5) };
            var row = Ui.HBox(12);
            row.AddChild(bar);
            row.AddChild(Ui.Text($"{DiplomacyText.Tons(next.Tons)} of {DiplomacyText.Tons(next.Next)} traded to become {DiplomacyText.Tier(Sim, tier + 1)}", TextStyle.Secondary, UiTokens.Text2));
            c.AddChild(row);
        }
        else c.AddChild(Ui.Text("Highest friendship reached.", TextStyle.Secondary, UiTokens.Text2));
        c.AddChild(Ui.Gap(0, 6));
        c.AddChild(Ui.Paragraph($"Each ton of {DiplomacyText.AcceptedGoods(Sim)} you deliver gives {NativeTradeRules.CreditPerTon(Sim, rel):0.##} t {offer} at this level. Friendship grows with every ton you trade.",
            TextStyle.Small, UiTokens.Text3));

        Section("Standing");
        var tick = Sim.State.Tick;
        if (rel?.AtWar == true)
            c.AddChild(FactRow("attack", UiTokens.DangerText, "War", "At war", UiTokens.DangerText,
                new TooltipSpec("War with the tribe", "You attacked this tribe. Their warriors fight back and they no longer trade with you.", "Other tribes are not affected.")));
        else
            c.AddChild(FactRow("trade", UiTokens.Success, "Barter", t.Status == NativeTribeStatus.Destroyed ? "Closed" : "Open", t.Status == NativeTribeStatus.Destroyed ? UiTokens.Text3 : UiTokens.Success,
                new TooltipSpec("Barter", $"Bring {DiplomacyText.AcceptedGoods(Sim)} by ship or market cart to the chief hut and pick up {offer} for it.", t.Coastal ? null : "The chief hut is inland: barter by market cart only.")));
        c.AddChild(FactRow("storage", UiTokens.Text2, "Your credit", $"{DiplomacyText.Tons(rel?.Credit ?? 0)} {offer}", UiTokens.Text,
            new TooltipSpec("Barter credit", $"{offer} you have paid for and can still pick up at the chief hut.")));
        c.AddChild(FactRow("storage", UiTokens.Text2, "Village stock", $"{DiplomacyText.Tons(NativeTradeRules.Offer(Sim, t))} {offer}", UiTokens.Text,
            new TooltipSpec("Village stock", $"{offer} the village can hand out now.")));
        if (rel is not null && rel.IsCursed(tick))
        {
            var town = Sim.State.Settlements.TryGetValue(rel.CurseSettlementId, out var s) ? s.Name : "your farms";
            var row = FactRow("warning", UiTokens.Warning, $"Curse on {town}", "", UiTokens.Warning,
                new TooltipSpec("Curse", "Destroying the chief hut brought a drought on your farms there. Fires and plague are more likely while it lasts."));
            var state = (KitLabel)row.GetChild(2);
            var end = rel.CurseExpiresTick;
            _liveDetail.Add((state, () => $"{DiplomacyText.Clock(DiplomacyText.SecondsUntil(Sim, end))} left"));
            state.Text = _liveDetail[^1].Text();
            c.AddChild(row);
        }

        var tribeId = t.Id;
        if (t.Status != NativeTribeStatus.Destroyed)
        {
            _primary = WindowChrome.NoFocus(Ui.Btn("Open village", ButtonKind.Primary, () => OpenVillage(tribeId), "Enter", "natives",
                new TooltipSpec("Open village", "Barter, pick up credit or ask the tribe to move.")));
            _primary.CustomMinimumSize = new Vector2(220, _primary.CustomMinimumSize.Y);
            _footer.AddChild(_primary);
        }
        else _footer.AddChild(Ui.Reason("The tribe is gone for the rest of the match."));
    }

    private void OpenVillage(int tribeId)
    {
        if (GetParent() is Hud hud) hud.NativeVillage.OpenFor(tribeId);
    }

    // ---- pirates ----

    private bool NestKnown(PirateCrewState c) =>
        c.NestBuildingId != 0 && Sim.State.Players.TryGetValue(Player, out var me) && me.PirateIntel is { } map
        && map.TryGetValue(c.Id, out var intel) && intel.Level == PirateIntelLevel.Known;

    private void BuildCrewDetail(PirateCrewState crew)
    {
        var c = _detail.Content;
        var tick = Sim.State.Tick;
        var tribute = crew.Tributes.FirstOrDefault(t => t.PlayerId == Player && t.ExpiresTick > tick);
        var known = NestKnown(crew);
        var subtitle = known ? $"{PirateView.StageName(Sim, crew)}. You know where their nest is." : "Only rumors of their waters so far.";
        var nest = crew.NestBuildingId;
        c.AddChild(Header(WrapTop(Ui.Icon("pirates", 24, UiTokens.Text2), 6), PirateView.CrewName(Sim, crew.Id), subtitle,
            tribute is null ? Ui.Status("Hostile", Tone.Danger) : Ui.Status("Tribute paid", Tone.Success),
            known ? () => JumpToBuilding(nest) : null, out _));

        Section("Standing", false);
        if (tribute is not null)
        {
            var row = FactRow("check", UiTokens.Success, "Tribute", "", UiTokens.Success,
                new TooltipSpec("Tribute", "While it lasts the crew leaves your ships and towns alone.", "Attacking them ends it at once."));
            var state = (KitLabel)row.GetChild(2);
            var end = tribute.ExpiresTick;
            _liveDetail.Add((state, () => $"Safe for {DiplomacyText.Clock(DiplomacyText.SecondsUntil(Sim, end))}"));
            state.Text = _liveDetail[^1].Text();
            c.AddChild(row);
        }
        else
            c.AddChild(FactRow("close", UiTokens.DangerText, "Tribute", "None", UiTokens.DangerText,
                new TooltipSpec("Tribute", $"Pay {DiplomacyText.Coins(PirateVisitRules.TributePrice(Sim, Player))} at their nest with an unarmed ship and they leave you alone for {Sim.Content.Pirates.Tribute.DurationSeconds / 60:0} minutes.")));
        foreach (var k in crew.Contracts)
        {
            if (k.PlayerId != Player || k.ExpiresTick <= tick || !Sim.State.Players.TryGetValue(k.TargetPlayerId, out var victim)) continue;
            var row = FactRow("attack", UiTokens.Warning, $"Hired against {victim.Name}", "", UiTokens.Warning,
                new TooltipSpec("Contract", $"The crew prefers {victim.Name}'s ships and towns while the contract lasts.", $"{victim.Name} learns that someone hired them, not who."));
            var state = (KitLabel)row.GetChild(2);
            var end = k.ExpiresTick;
            _liveDetail.Add((state, () => $"{DiplomacyText.Clock(DiplomacyText.SecondsUntil(Sim, end))} left"));
            state.Text = _liveDetail[^1].Text();
            c.AddChild(row);
        }
        c.AddChild(FactRow(known ? "map" : "eye", UiTokens.Text2, "Nest", known ? "Known" : "Not found", known ? UiTokens.Text : UiTokens.Text3,
            new TooltipSpec("Pirate nest", "Ships that sail near their waters learn more about them. Once the nest is known you can visit it, pay tribute, hire the crew or buy loot.")));
        c.AddChild(Ui.Gap(0, 12));
        c.AddChild(Ui.Paragraph("Pirates attack ships that do not strike their flag and raid coastal towns. Arm your ships, pay tribute or destroy the nest.",
            TextStyle.Small, UiTokens.Text3));

        var crewId = crew.Id;
        _primary = WindowChrome.NoFocus(Ui.Btn("Open nest", ButtonKind.Primary, () => OpenNest(crewId), "Enter", "pirates",
            new TooltipSpec("Open nest", "Pay tribute, hire the crew against a rival or buy their loot."),
            known ? null : "Find their nest first. Sail near their waters."));
        _primary.CustomMinimumSize = new Vector2(220, _primary.CustomMinimumSize.Y);
        _footer.AddChild(_primary);
        if (!known) _footer.AddChild(Ui.Reason("Find their nest first. Sail near their waters."));
    }

    private void OpenNest(int crewId)
    {
        if (GetParent() is Hud hud) hud.PirateNest.OpenFor(crewId);
    }

    private static Control WrapTop(Control c, int top)
    {
        var col = Ui.VBox(0);
        col.AddChild(Ui.Gap(0, top));
        col.AddChild(c);
        return col;
    }

    // ---------------------------------------------------------------- jumps

    private int MainTradingPost(int owner)
    {
        foreach (var s in Sim.State.Settlements.Values.OrderBy(s => s.FoundedTick).ThenBy(s => s.Id))
            if (s.OwnerId == owner && s.TradingPostBuildingId != 0 && Sim.State.Buildings.ContainsKey(s.TradingPostBuildingId))
                return s.TradingPostBuildingId;
        return 0;
    }

    private void JumpToBuilding(int buildingId)
    {
        if (PirateView.BuildingCenter(Sim, buildingId) is { } c) JumpTo(new Vector3(c.X, 0, c.Y));
    }

    // ---------------------------------------------------------------- dialogs

    internal void CloseDialog()
    {
        _reviewCreated = -1;
        _liveDialog.Clear();
        if (_dialog is not null && IsInstanceValid(_dialog)) _dialog.Close();
        _dialog = null;
    }

    private ModalDialog NewDialog(string title, int width = 560)
    {
        CloseDialog();
        var d = new ModalDialog(title, width);
        d.Closed += () => { if (_dialog == d) { _dialog = null; _reviewCreated = -1; _liveDialog.Clear(); } };
        _dialog = d;
        return d;
    }

    private static Control EffectLine(string icon, Color color, string text)
    {
        var row = Ui.HBox(10);
        var ic = Ui.Icon(icon, 16, color);
        ic.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        row.AddChild(Ui.Pad(ic, 0, 2, 0, 0));
        var t = Ui.Paragraph(text, TextStyle.Body, UiTokens.Text2);
        t.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(t);
        return row;
    }

    /// <summary>Opens the review dialog for the offer <paramref name="fromId"/> sent (Accept, Decline, Later).</summary>
    public void OpenReview(int fromId)
    {
        if (IncomingOffer(fromId) is not { } offer || !Sim.State.Players.TryGetValue(fromId, out var from)) return;
        var d = NewDialog(DiplomacyText.OfferTitle(offer, from.Name));
        _reviewFrom = fromId;
        _reviewCreated = offer.CreatedTick;
        var status = DiplomacyRules.GetStatus(Sim, Player, fromId);
        var body = d.Body;
        switch (offer.Kind)
        {
            case DiplomaticOfferKind.CounterOffer:
                body.AddChild(Ui.Paragraph($"{from.Name} agrees to {DiplomacyText.StatusArticle(offer.ProposedStatus)} if you pay {DiplomacyText.Coins(offer.GoldAmount)} once.", TextStyle.BodyMenu, UiTokens.Text));
                body.AddChild(EffectLine("check", UiTokens.Success, DiplomacyText.StatusEffect(offer.ProposedStatus, from.Name)));
                break;
            case DiplomaticOfferKind.Ultimatum:
                body.AddChild(Ui.Paragraph($"{from.Name} wants {DiplomacyText.Coins(offer.GoldAmount)} from you.", TextStyle.BodyMenu, UiTokens.Text));
                body.AddChild(EffectLine("check", UiTokens.Success, "If you pay, the relation rises by up to 8."));
                var refuse = status is DiplomaticStatus.Alliance or DiplomaticStatus.TradeAgreement
                    ? $"If you refuse, {from.Name} ends your {DiplomacyText.Status(status).ToLowerInvariant()} and the relation drops by 10."
                    : status == DiplomaticStatus.Peace && !Sim.State.Match.PeacefulMode
                        ? $"If you refuse, {from.Name} declares war and the relation drops by 10."
                        : "If you refuse, the relation drops by 10.";
                body.AddChild(EffectLine("warning", UiTokens.Warning, refuse));
                break;
            case DiplomaticOfferKind.ReparationsPeace:
                var minutes = Math.Max(1, (int)Math.Round(SimTime.TicksToSeconds(offer.ReparationsDurationTicks) / 60));
                body.AddChild(Ui.Paragraph($"The war ends if you pay {DiplomacyText.Coins(offer.ReparationsGoldPerMinute)} per minute for {minutes} minutes, {DiplomacyText.Coins(offer.ReparationsGoldPerMinute * minutes)} in total.", TextStyle.BodyMenu, UiTokens.Text));
                body.AddChild(EffectLine("check", UiTokens.Success, DiplomacyText.StatusEffect(DiplomaticStatus.Peace, from.Name)));
                body.AddChild(EffectLine("warning", UiTokens.Warning, "Declaring war again while you pay stops the payments and costs relation."));
                break;
            default:
                body.AddChild(Ui.Paragraph($"{from.Name} offers {DiplomacyText.StatusArticle(offer.ProposedStatus)}.", TextStyle.BodyMenu, UiTokens.Text));
                body.AddChild(EffectLine("check", UiTokens.Success, DiplomacyText.StatusEffect(offer.ProposedStatus, from.Name)));
                if (offer.ProposedStatus == DiplomaticStatus.Alliance)
                    body.AddChild(EffectLine("warning", UiTokens.Warning, $"Wars of {from.Name} can pull you in."));
                break;
        }
        var expiry = Ui.Text("", TextStyle.Small, UiTokens.Text3);
        var expires = offer.ExpiresTick;
        _liveDialog.Add((expiry, () => $"The offer expires in {DiplomacyText.Clock(DiplomacyText.SecondsUntil(Sim, expires))}. Later keeps it open."));
        expiry.Text = _liveDialog[^1].Text();
        body.AddChild(Ui.Gap(0, 4));
        body.AddChild(expiry);

        string? reason = null;
        if (offer.GoldAmount > 0)
        {
            if (Treasury < offer.GoldAmount)
            {
                reason = $"You need {DiplomacyText.Coins(offer.GoldAmount)} and have {DiplomacyText.Coins(Treasury)}.";
                body.AddChild(Ui.Text(reason, TextStyle.Small, UiTokens.DangerText));
            }
            else body.AddChild(Ui.Text($"You have {DiplomacyText.Coins(Treasury)}.", TextStyle.Small, UiTokens.Text2));
        }
        var accept = offer.Kind switch
        {
            DiplomaticOfferKind.Ultimatum => $"Pay {DiplomacyText.Coins(offer.GoldAmount)}",
            DiplomaticOfferKind.CounterOffer => $"Pay {DiplomacyText.N(offer.GoldAmount)} and accept",
            _ => "Accept",
        };
        d.SetCancel("Later");
        d.AddSecondary(offer.Kind == DiplomaticOfferKind.Ultimatum ? "Refuse" : "Decline", () =>
        {
            d.Close();
            Submit(new RespondDiplomacyCommand(fromId, false));
        });
        d.SetPrimary(accept, () =>
        {
            d.Close();
            Submit(new RespondDiplomacyCommand(fromId, true));
        }, reason);
        d.Open();
    }

    /// <summary>Opens the tribute dialog for <paramref name="targetId"/>.</summary>
    public void OpenTribute(int targetId)
    {
        if (!Sim.State.Players.TryGetValue(targetId, out var target)) return;
        var d = NewDialog($"Pay tribute to {target.Name}");
        var body = d.Body;
        body.AddChild(Ui.Paragraph("A gift of coins raises their opinion of you. Larger gifts raise it more, up to +12 per gift and +25 from tribute in total.",
            TextStyle.BodyMenu, UiTokens.Text2));
        body.AddChild(Ui.Gap(0, 4));
        body.AddChild(Ui.Overline("Amount"));
        var treasury = Treasury;
        var labels = TributePresets.Select(a => DiplomacyText.N(a));
        var start = Array.FindLastIndex(TributePresets, a => a <= Math.Min(1000, treasury));
        var amounts = new SegmentedControl(labels, Math.Max(0, start));
        for (var i = 0; i < TributePresets.Length; i++)
            if (TributePresets[i] > treasury) amounts.Segments[i].DisabledReason = $"You have {DiplomacyText.Coins(treasury)}.";
        body.AddChild(amounts);
        body.AddChild(Ui.Gap(0, 4));
        var effect = Ui.Text("", TextStyle.Body, UiTokens.Text);
        var after = Ui.Text("", TextStyle.Small, UiTokens.Text2);
        var limit = Ui.Paragraph("", TextStyle.Small, UiTokens.Warning);
        body.AddChild(effect);
        body.AddChild(after);
        body.AddChild(limit);
        body.AddChild(Ui.Text("You can pay tribute to the same player once per minute.", TextStyle.Small, UiTokens.Text3));

        void Update()
        {
            var amount = TributePresets[Math.Max(0, amounts.Selected)];
            var rel = DiplomacyRules.GetRelation(Sim, Player, targetId);
            var current = DiplomacyRules.GetOpinion(Sim, Player, targetId);
            var gain = Math.Clamp(amount / 150, 2, 12);
            var room = DiplomacyRules.MaxTributeModifier - (rel?.TributeModifier ?? 0);
            var real = Math.Max(0, Math.Min(gain, room));
            var to = Math.Min(100, current + real);
            effect.Text = real > 0 ? $"Relation +{to - current}, from {current} to {to}" : "Relation stays at " + current;
            after.Text = $"You have {DiplomacyText.Coins(Treasury)}. After paying {DiplomacyText.Coins(Treasury - amount)}.";
            limit.Text = real < gain ? "Tribute already counts for almost +25 with this player. The gift adds less or nothing." : "";
            limit.Visible = limit.Text.Length > 0;
            d.SetPrimary($"Pay {DiplomacyText.Coins(amount)}", () =>
            {
                d.Close();
                Submit(new SendTributeCommand(targetId, amount));
            }, Treasury < amount ? $"You have {DiplomacyText.Coins(Treasury)}." : null);
        }
        amounts.SelectionChanged += _ => Update();
        Update();
        d.SetCancel();
        d.Open();
    }

    /// <summary>Opens the war confirmation for <paramref name="targetId"/>, listing what happens.</summary>
    public void ConfirmWar(int targetId)
    {
        if (!Sim.State.Players.TryGetValue(targetId, out var target)) return;
        var status = DiplomacyRules.GetStatus(Sim, Player, targetId);
        var rel = DiplomacyRules.GetRelation(Sim, Player, targetId);
        var d = NewDialog($"Declare war on {target.Name}?");
        var body = d.Body;
        body.AddChild(Ui.Paragraph("The war starts at once.", TextStyle.BodyMenu, UiTokens.Text));
        var danger = UiTokens.DangerText;
        if (status is DiplomaticStatus.TradeAgreement or DiplomaticStatus.Alliance)
            body.AddChild(EffectLine("close", danger, status == DiplomaticStatus.Alliance
                ? "Your alliance and trade agreement end. Trade at their Trading Posts stops."
                : "Your trade agreement ends. Trade at their Trading Posts stops."));
        body.AddChild(EffectLine("attack", danger, "Your ships, soldiers and towers fight theirs, and theirs fight yours."));
        var treaty = rel?.TreatyModifier ?? 0;
        var drop = treaty - Math.Max(-30, treaty - 15);
        if (drop > 0) body.AddChild(EffectLine("trendDown", danger, $"Relation drops by {drop}."));
        var allies = new List<string>();
        foreach (var a in Sim.State.Players.Values.OrderBy(x => x.Id))
        {
            if (a.Id == Player || a.Id == targetId || a.IsDefeated) continue;
            if (DiplomacyRules.GetStatus(Sim, targetId, a.Id) == DiplomaticStatus.Alliance && !DiplomacyRules.AreFixedTeamAllies(Sim, a.Id, Player)
                && DiplomacyRules.GetStatus(Sim, a.Id, Player) != DiplomaticStatus.War)
                allies.Add(a.Name);
        }
        if (allies.Count > 0)
            body.AddChild(EffectLine("warning", danger, $"Their allies join the war against you: {DiplomacyText.Names(allies)}."));
        if (rel?.Reparations is not null) body.AddChild(EffectLine("coin", danger, "Running war reparations stop and the relation drops further."));
        if (rel?.PendingOffer is not null) body.AddChild(EffectLine("close", danger, "The open offer between you is withdrawn."));
        if (rel?.ActiveFavor is not null) body.AddChild(EffectLine("close", danger, "Their request for goods is cancelled."));
        body.AddChild(Ui.Gap(0, 4));
        body.AddChild(Ui.Paragraph("Peace needs their consent later.", TextStyle.Small, UiTokens.Text3));
        d.SetCancel("Keep the peace");
        d.SetPrimary("Declare war", () =>
        {
            d.Close();
            Submit(new DeclareWarCommand(targetId));
        });
        d.Open();
    }

    private void ConfirmCancel(int targetId)
    {
        if (!Sim.State.Players.TryGetValue(targetId, out var target)) return;
        var status = DiplomacyRules.GetStatus(Sim, Player, targetId);
        var alliance = status == DiplomaticStatus.Alliance;
        var d = NewDialog(alliance ? $"End the alliance with {target.Name}?" : $"End the trade agreement with {target.Name}?");
        var body = d.Body;
        if (alliance)
        {
            body.AddChild(EffectLine("close", UiTokens.DangerText, "You no longer join each other's wars."));
            body.AddChild(EffectLine("close", UiTokens.DangerText, "The trade agreement ends too. You return to peace."));
        }
        else body.AddChild(EffectLine("close", UiTokens.DangerText, "Trade at each other's Trading Posts stops. You stay at peace."));
        body.AddChild(EffectLine("trendDown", UiTokens.DangerText, "Relation drops by 5."));
        d.SetCancel("Keep it");
        d.SetPrimary(alliance ? "End alliance" : "End trade agreement", () =>
        {
            d.Close();
            Submit(new CancelTreatyCommand(targetId));
        });
        d.Open();
    }

    private void Submit(IGameCommand cmd)
    {
        Driver.Submit(cmd);
        _detailSig = _listSig = "";
    }
}
