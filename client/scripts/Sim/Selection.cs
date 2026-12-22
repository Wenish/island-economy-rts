namespace IslandEconomyRTS.Client.Sim;

/// <summary>Client-side selection (presentation state only; never part of the simulation). Either a set of own
/// ships and land units (mixed, DD-071), one building, one trader or one market cart (DD-062) is selected. Control
/// groups 1–9 remember ship and unit sets.</summary>
public sealed class Selection
{
    public const int GroupCount = 10;

    private readonly List<int> _ships = new();
    private readonly List<int> _units = new();
    private readonly List<int>[] _groups = Enumerable.Range(0, GroupCount).Select(_ => new List<int>()).ToArray();
    private readonly List<int>[] _unitGroups = Enumerable.Range(0, GroupCount).Select(_ => new List<int>()).ToArray();

    /// <summary>Selected ships in ascending id order.</summary>
    public IReadOnlyList<int> Ships => _ships;

    /// <summary>Selected land units in ascending id order.</summary>
    public IReadOnlyList<int> Units => _units;

    /// <summary>Primary selected ship (lowest id) or 0.</summary>
    public int ShipId => _ships.Count > 0 ? _ships[0] : 0;

    public int BuildingId { get; private set; }

    /// <summary>Ctrl+click on a house selects all own houses of that tier on screen (design S02, "Upgrade
    /// automatically" applies to all). Holds every selected building, <see cref="BuildingId"/> first, or is empty for a
    /// single building.</summary>
    public IReadOnlyList<int> Buildings => _buildings;
    private readonly List<int> _buildings = new();

    /// <summary>Building the pointer rests on in a panel list (supplier rows). The selection renderer outlines it.
    /// Presentation only, raises no <see cref="Changed"/>.</summary>
    public int HoverBuildingId { get; set; }

    public int TraderId { get; private set; }
    public int MarketCartId { get; private set; }

    public bool IsEmpty => _ships.Count == 0 && _units.Count == 0 && BuildingId == 0 && TraderId == 0 && MarketCartId == 0;

    public event Action? Changed;

    public void SelectShip(int shipId)
    {
        if (_ships.Count == (shipId == 0 ? 0 : 1) && ShipId == shipId && _units.Count == 0 && BuildingId == 0 && TraderId == 0 && MarketCartId == 0) return;
        ClearInternal();
        if (shipId != 0) _ships.Add(shipId);
        Changed?.Invoke();
    }

    /// <summary>Replaces (or with <paramref name="add"/> extends) the ship selection.</summary>
    public void SelectShips(IEnumerable<int> shipIds, bool add) => SelectGroup(shipIds, [], add);

    /// <summary>Replaces (or with <paramref name="add"/> extends) the land unit selection.</summary>
    public void SelectUnits(IEnumerable<int> unitIds, bool add) => SelectGroup([], unitIds, add);

    /// <summary>Replaces (or with <paramref name="add"/> extends) the selection with ships and land units.</summary>
    public void SelectGroup(IEnumerable<int> shipIds, IEnumerable<int> unitIds, bool add)
    {
        if (!add) ClearInternal();
        BuildingId = 0;
        _buildings.Clear();
        TraderId = 0;
        MarketCartId = 0;
        foreach (var id in shipIds)
            if (id != 0 && !_ships.Contains(id)) _ships.Add(id);
        foreach (var id in unitIds)
            if (id != 0 && !_units.Contains(id)) _units.Add(id);
        _ships.Sort();
        _units.Sort();
        Changed?.Invoke();
    }

    /// <summary>Shift-click: adds the ship or removes it if it is already selected.</summary>
    public void ToggleShip(int shipId) => Toggle(_ships, shipId);

    /// <summary>Shift-click: adds the land unit or removes it if it is already selected.</summary>
    public void ToggleUnit(int unitId) => Toggle(_units, unitId);

    private void Toggle(List<int> list, int id)
    {
        if (id == 0) return;
        BuildingId = 0;
        _buildings.Clear();
        TraderId = 0;
        MarketCartId = 0;
        if (!list.Remove(id)) list.Add(id);
        list.Sort();
        Changed?.Invoke();
    }

    public bool IsShipSelected(int shipId) => _ships.Contains(shipId);
    public bool IsUnitSelected(int unitId) => _units.Contains(unitId);

    public void SelectBuilding(int buildingId)
    {
        if (BuildingId == buildingId && _buildings.Count == 0 && _ships.Count == 0 && _units.Count == 0 && TraderId == 0 && MarketCartId == 0) return;
        ClearInternal();
        BuildingId = buildingId;
        Changed?.Invoke();
    }

    /// <summary>Selects several buildings (houses of one tier); the first one is shown in the panel.</summary>
    public void SelectBuildings(IReadOnlyList<int> buildingIds)
    {
        if (buildingIds.Count <= 1)
        {
            SelectBuilding(buildingIds.Count == 1 ? buildingIds[0] : 0);
            return;
        }
        ClearInternal();
        BuildingId = buildingIds[0];
        _buildings.AddRange(buildingIds);
        Changed?.Invoke();
    }

    public void SelectTrader(int traderId)
    {
        if (TraderId == traderId && _ships.Count == 0 && _units.Count == 0 && BuildingId == 0 && MarketCartId == 0) return;
        ClearInternal();
        TraderId = traderId;
        Changed?.Invoke();
    }

    public void SelectMarketCart(int cartId)
    {
        if (MarketCartId == cartId && _ships.Count == 0 && _units.Count == 0 && BuildingId == 0 && TraderId == 0) return;
        ClearInternal();
        MarketCartId = cartId;
        Changed?.Invoke();
    }

    public void Clear()
    {
        if (IsEmpty) return;
        ClearInternal();
        Changed?.Invoke();
    }

    private void ClearInternal()
    {
        _ships.Clear();
        _units.Clear();
        _buildings.Clear();
        BuildingId = 0;
        TraderId = 0;
        MarketCartId = 0;
        HoverBuildingId = 0;
    }

    /// <summary>Drops entities that no longer exist (ships sunk/sold, units killed/dismissed, buildings demolished,
    /// market carts lost).</summary>
    public void Prune(Func<int, bool> shipExists, Func<int, bool> buildingExists, Func<int, bool> traderExists,
        Func<int, bool>? marketCartExists = null, Func<int, bool>? unitExists = null)
    {
        var changed = _ships.RemoveAll(id => !shipExists(id)) > 0;
        if (unitExists is not null && _units.RemoveAll(id => !unitExists(id)) > 0) changed = true;
        if (_buildings.RemoveAll(id => !buildingExists(id)) > 0)
        {
            changed = true;
            BuildingId = _buildings.Count > 0 ? _buildings[0] : 0;
            if (_buildings.Count == 1) _buildings.Clear();
        }
        if (BuildingId != 0 && !buildingExists(BuildingId)) { BuildingId = 0; changed = true; }
        if (HoverBuildingId != 0 && !buildingExists(HoverBuildingId)) HoverBuildingId = 0;
        if (TraderId != 0 && !traderExists(TraderId)) { TraderId = 0; changed = true; }
        if (MarketCartId != 0 && marketCartExists is not null && !marketCartExists(MarketCartId)) { MarketCartId = 0; changed = true; }
        foreach (var g in _groups) g.RemoveAll(id => !shipExists(id));
        if (unitExists is not null)
            foreach (var g in _unitGroups) g.RemoveAll(id => !unitExists(id));
        if (changed) Changed?.Invoke();
    }

    // ---- control groups ----

    /// <summary>Ships of group <paramref name="index"/>.</summary>
    public IReadOnlyList<int> Group(int index) => _groups[index];

    /// <summary>Land units of group <paramref name="index"/>.</summary>
    public IReadOnlyList<int> UnitGroup(int index) => _unitGroups[index];

    /// <summary>Stores the current ship and unit selection in group <paramref name="index"/> (1–9). Returns the count.</summary>
    public int AssignGroup(int index)
    {
        _groups[index].Clear();
        _groups[index].AddRange(_ships);
        _unitGroups[index].Clear();
        _unitGroups[index].AddRange(_units);
        return _groups[index].Count + _unitGroups[index].Count;
    }

    /// <summary>Selects group <paramref name="index"/>. False if the group is empty.</summary>
    public bool RecallGroup(int index)
    {
        if (_groups[index].Count == 0 && _unitGroups[index].Count == 0) return false;
        SelectGroup(_groups[index], _unitGroups[index], add: false);
        return true;
    }
}
