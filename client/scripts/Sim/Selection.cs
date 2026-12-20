namespace IslandEconomyRTS.Client.Sim;

/// <summary>Client-side selection (presentation state only; never part of the simulation). Either a set of own
/// ships, one building, one trader or one market cart (DD-062) is selected. Control groups 1–9 remember ship sets.</summary>
public sealed class Selection
{
    public const int GroupCount = 10;

    private readonly List<int> _ships = new();
    private readonly List<int>[] _groups = Enumerable.Range(0, GroupCount).Select(_ => new List<int>()).ToArray();

    /// <summary>Selected ships in ascending id order.</summary>
    public IReadOnlyList<int> Ships => _ships;

    /// <summary>Primary selected ship (lowest id) or 0.</summary>
    public int ShipId => _ships.Count > 0 ? _ships[0] : 0;

    public int BuildingId { get; private set; }
    public int TraderId { get; private set; }
    public int MarketCartId { get; private set; }

    public bool IsEmpty => _ships.Count == 0 && BuildingId == 0 && TraderId == 0 && MarketCartId == 0;

    public event Action? Changed;

    public void SelectShip(int shipId)
    {
        if (_ships.Count == (shipId == 0 ? 0 : 1) && ShipId == shipId && BuildingId == 0 && TraderId == 0 && MarketCartId == 0) return;
        ClearInternal();
        if (shipId != 0) _ships.Add(shipId);
        Changed?.Invoke();
    }

    /// <summary>Replaces (or with <paramref name="add"/> extends) the ship selection.</summary>
    public void SelectShips(IEnumerable<int> shipIds, bool add)
    {
        if (!add) ClearInternal();
        BuildingId = 0;
        TraderId = 0;
        MarketCartId = 0;
        foreach (var id in shipIds)
            if (id != 0 && !_ships.Contains(id)) _ships.Add(id);
        _ships.Sort();
        Changed?.Invoke();
    }

    /// <summary>Shift-click: adds the ship or removes it if it is already selected.</summary>
    public void ToggleShip(int shipId)
    {
        if (shipId == 0) return;
        BuildingId = 0;
        TraderId = 0;
        MarketCartId = 0;
        if (!_ships.Remove(shipId)) _ships.Add(shipId);
        _ships.Sort();
        Changed?.Invoke();
    }

    public bool IsShipSelected(int shipId) => _ships.Contains(shipId);

    public void SelectBuilding(int buildingId)
    {
        if (BuildingId == buildingId && _ships.Count == 0 && TraderId == 0 && MarketCartId == 0) return;
        ClearInternal();
        BuildingId = buildingId;
        Changed?.Invoke();
    }

    public void SelectTrader(int traderId)
    {
        if (TraderId == traderId && _ships.Count == 0 && BuildingId == 0 && MarketCartId == 0) return;
        ClearInternal();
        TraderId = traderId;
        Changed?.Invoke();
    }

    public void SelectMarketCart(int cartId)
    {
        if (MarketCartId == cartId && _ships.Count == 0 && BuildingId == 0 && TraderId == 0) return;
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
        BuildingId = 0;
        TraderId = 0;
        MarketCartId = 0;
    }

    /// <summary>Drops entities that no longer exist (ships sunk/sold, buildings demolished, market carts lost).</summary>
    public void Prune(Func<int, bool> shipExists, Func<int, bool> buildingExists, Func<int, bool> traderExists, Func<int, bool>? marketCartExists = null)
    {
        var changed = _ships.RemoveAll(id => !shipExists(id)) > 0;
        if (BuildingId != 0 && !buildingExists(BuildingId)) { BuildingId = 0; changed = true; }
        if (TraderId != 0 && !traderExists(TraderId)) { TraderId = 0; changed = true; }
        if (MarketCartId != 0 && marketCartExists is not null && !marketCartExists(MarketCartId)) { MarketCartId = 0; changed = true; }
        foreach (var g in _groups) g.RemoveAll(id => !shipExists(id));
        if (changed) Changed?.Invoke();
    }

    // ---- control groups ----

    public IReadOnlyList<int> Group(int index) => _groups[index];

    /// <summary>Stores the current ship selection in group <paramref name="index"/> (1–9). Returns the count.</summary>
    public int AssignGroup(int index)
    {
        var g = _groups[index];
        g.Clear();
        g.AddRange(_ships);
        return g.Count;
    }

    /// <summary>Selects group <paramref name="index"/>. False if the group is empty.</summary>
    public bool RecallGroup(int index)
    {
        var g = _groups[index];
        if (g.Count == 0) return false;
        SelectShips(g, add: false);
        return true;
    }
}
