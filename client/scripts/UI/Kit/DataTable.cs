using Godot;

namespace IslandEconomyRTS.Client.UI.Kit;

/// <summary>Column of a <see cref="DataTable"/>.</summary>
/// <param name="Header">Header text (shown as overline).</param>
/// <param name="Width">Fixed width in px. 0 = the flexible name column (exactly one per table).</param>
/// <param name="Align">Cell alignment; numbers align right.</param>
/// <param name="Sortable">Header click sorts by this column.</param>
public sealed record DataColumn(string Header, int Width = 0, HorizontalAlignment Align = HorizontalAlignment.Left, bool Sortable = false);

/// <summary>One row of a <see cref="DataTable"/>.</summary>
/// <param name="Key">Stable key: selection survives live updates and re-sorting.</param>
/// <param name="Cells">One entry per column: a string (rendered as label, cut with dots) or a Control.</param>
/// <param name="SortKeys">Optional sort values per column (numbers or strings); falls back to the cell text.</param>
public sealed record DataRow(object Key, object[] Cells, IComparable?[]? SortKeys = null);

/// <summary>Table with a sticky header, sortable columns, one flexible name column, row hover and selection,
/// cut text with full-text tooltips (DS "Dynamic content": rule 3, 4, 5). Rows scroll under the header.
/// Double click or Enter activates the row (rule 7: every row has a jump).</summary>
public sealed partial class DataTable : VBoxContainer
{
    private readonly DataColumn[] _columns;
    private readonly HBoxContainer _header;
    private readonly ScrollRegion _scroll;
    private readonly int _rowHeight;
    private readonly List<KitLabel> _headerLabels = new();
    private readonly List<TextureRect> _sortMarks = new();
    private List<DataRow> _rows = new();
    private object? _selected;
    private int _sortColumn = -1;
    private bool _sortAscending = true;

    /// <summary>Raised when the selection changes (row key).</summary>
    public event Action<object>? RowSelected;

    /// <summary>Raised on double click or Enter on a row (row key).</summary>
    public event Action<object>? RowActivated;

    /// <summary>Raised when the player sorts by a column (index, ascending).</summary>
    public event Action<int, bool>? SortChanged;

    /// <summary>Creates a table. <paramref name="rowHeight"/> 48 (lobby, dialogs) or 52 to 60 (economy, menus).</summary>
    public DataTable(IEnumerable<DataColumn> columns, int rowHeight = UiTokens.RowHeightCompact)
    {
        _columns = columns.ToArray();
        _rowHeight = rowHeight;
        AddThemeConstantOverride("separation", 0);
        SizeFlagsVertical = SizeFlags.ExpandFill;
        _header = Ui.HBox(16);
        _header.CustomMinimumSize = new Vector2(0, 32);
        for (var i = 0; i < _columns.Length; i++)
        {
            var col = _columns[i];
            var index = i;
            var label = Ui.Overline(col.Header, small: true);
            label.HorizontalAlignment = col.Align;
            label.VerticalAlignment = VerticalAlignment.Center;
            var mark = Ui.Icon("chevronDown", 12, UiTokens.Text2);
            mark.Visible = false;
            var cell = Ui.HBox(4);
            cell.Alignment = col.Align == HorizontalAlignment.Right ? BoxContainer.AlignmentMode.End : BoxContainer.AlignmentMode.Begin;
            if (col.Align == HorizontalAlignment.Right) { cell.AddChild(mark); cell.AddChild(label); }
            else { cell.AddChild(label); cell.AddChild(mark); }
            FitColumn(cell, col);
            if (col.Sortable)
            {
                cell.MouseFilter = MouseFilterEnum.Stop;
                cell.MouseDefaultCursorShape = CursorShape.PointingHand;
                cell.TooltipText = "Sort by " + col.Header.ToLowerInvariant();
                cell.GuiInput += e =>
                {
                    if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
                    Core.SoundFx.ControlClick();
                    SortBy(index, _sortColumn == index ? !_sortAscending : col.Align != HorizontalAlignment.Right);
                };
            }
            _headerLabels.Add(label);
            _sortMarks.Add(mark);
            _header.AddChild(cell);
        }
        AddChild(Ui.Pad(_header, 16, 0, 16, 0));
        AddChild(Ui.Divider());
        _scroll = new ScrollRegion(4);
        AddChild(Ui.Pad(_scroll, 0, 8, 0, 0));
        _scroll.GetParent<Control>().SizeFlagsVertical = SizeFlags.ExpandFill;
    }

    /// <summary>Selected row key (null = none). Setting it does not raise <see cref="RowSelected"/>.</summary>
    public object? Selected
    {
        get => _selected;
        set { _selected = value; Repaint(); }
    }

    /// <summary>Replaces all rows (live update). Keeps the selection and the current sort.</summary>
    public void SetRows(IEnumerable<DataRow> rows)
    {
        _rows = rows.ToList();
        if (_sortColumn >= 0) ApplySort();
        Rebuild();
    }

    /// <summary>Sorts by <paramref name="column"/> (also called by header clicks).</summary>
    public void SortBy(int column, bool ascending)
    {
        _sortColumn = column;
        _sortAscending = ascending;
        for (var i = 0; i < _headerLabels.Count; i++)
        {
            Ui.Tint(_headerLabels[i], i == column ? UiTokens.Text2 : UiTokens.Text3);
            _sortMarks[i].Visible = i == column;
            _sortMarks[i].FlipV = ascending;
        }
        ApplySort();
        Rebuild();
        SortChanged?.Invoke(column, ascending);
    }

    private void ApplySort()
    {
        var c = _sortColumn;
        IComparable? KeyOf(DataRow r) => r.SortKeys is { } k && c < k.Length && k[c] is { } v ? v : r.Cells[c] as string ?? "";
        var sorted = _rows.OrderBy(KeyOf, Comparer<IComparable?>.Create(Compare));
        _rows = (_sortAscending ? sorted : sorted.Reverse()).ToList();
    }

    private static int Compare(IComparable? a, IComparable? b)
    {
        if (a is null) return b is null ? 0 : -1;
        if (b is null) return 1;
        if (a.GetType() != b.GetType()) return string.CompareOrdinal(a.ToString(), b.ToString());
        return a.CompareTo(b);
    }

    private void Rebuild()
    {
        _scroll.Clear();
        foreach (var row in _rows) _scroll.Content.AddChild(new TableRow(this, row));
    }

    private void Repaint()
    {
        foreach (var c in _scroll.Content.GetChildren())
            if (c is TableRow r) r.Paint();
    }

    private static void FitColumn(Control c, DataColumn col)
    {
        if (col.Width > 0)
        {
            c.CustomMinimumSize = new Vector2(col.Width, c.CustomMinimumSize.Y);
            c.SizeFlagsHorizontal = SizeFlags.Fill;
        }
        else
        {
            c.CustomMinimumSize = new Vector2(80, c.CustomMinimumSize.Y);
            c.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        }
    }

    private sealed partial class TableRow : PanelContainer
    {
        private readonly DataTable _table;
        private readonly DataRow _row;
        private bool _hover;

        public TableRow(DataTable table, DataRow row)
        {
            _table = table;
            _row = row;
            CustomMinimumSize = new Vector2(0, table._rowHeight);
            MouseFilter = MouseFilterEnum.Stop;
            FocusMode = FocusModeEnum.All;
            var h = Ui.HBox(16);
            h.MouseFilter = MouseFilterEnum.Ignore;
            for (var i = 0; i < table._columns.Length; i++)
            {
                var col = table._columns[i];
                var cell = i < row.Cells.Length ? row.Cells[i] : "";
                Control c;
                if (cell is Control ctrl) { ctrl.GetParent()?.RemoveChild(ctrl); c = ctrl; }
                else
                {
                    var l = Ui.Text(cell?.ToString() ?? "", i == 0 || col.Width == 0 ? TextStyle.BodyStrong : TextStyle.Secondary, ellipsis: true);
                    if (col.Align == HorizontalAlignment.Right) l.AddThemeFontOverride("font", UiFonts.RegularTabular);
                    l.HorizontalAlignment = col.Align;
                    c = l;
                }
                FitColumn(c, col);
                c.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                h.AddChild(c);
            }
            AddChild(h);
            MouseEntered += () => { _hover = true; Paint(); };
            MouseExited += () => { _hover = false; Paint(); };
            FocusEntered += Paint;
            FocusExited += Paint;
            Paint();
        }

        public void Paint()
        {
            var selected = Equals(_table._selected, _row.Key);
            var fill = selected ? UiTokens.Raised : _hover ? new Color(UiTokens.Raised, 0.55f) : Colors.Transparent;
            var border = HasFocus() ? UiTokens.Focus : selected ? UiTokens.LineStrong : (Color?)null;
            var box = UiStyles.Box(fill, border, 1, UiTokens.RadiusInput, 16, 0);
            AddThemeStyleboxOverride("panel", box);
        }

        public override void _GuiInput(InputEvent e)
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mb)
            {
                AcceptEvent();
                Core.SoundFx.ControlClick();
                Select();
                if (mb.DoubleClick) _table.RowActivated?.Invoke(_row.Key);
            }
            else if (e is InputEventKey { Pressed: true } k && k.Keycode is Key.Enter or Key.KpEnter or Key.Space)
            {
                AcceptEvent();
                Core.SoundFx.ControlClick();
                Select();
                _table.RowActivated?.Invoke(_row.Key);
            }
        }

        private void Select()
        {
            if (Equals(_table._selected, _row.Key)) return;
            _table._selected = _row.Key;
            _table.Repaint();
            _table.RowSelected?.Invoke(_row.Key);
        }
    }
}
