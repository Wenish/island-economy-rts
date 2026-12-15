namespace IslandEconomyRTS.Client.Sim;

/// <summary>Client-side selection (presentation state only; never part of the simulation).</summary>
public sealed class Selection
{
    public int ShipId { get; private set; }

    public event Action? Changed;

    public void SelectShip(int shipId)
    {
        if (ShipId == shipId) return;
        ShipId = shipId;
        Changed?.Invoke();
    }

    public void Clear() => SelectShip(0);
}
