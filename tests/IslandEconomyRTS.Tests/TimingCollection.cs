namespace IslandEconomyRTS.Tests;

/// <summary>Wall-clock budget tests run alone, after the parallel classes, so CPU contention can't fail them.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TimingCollection
{
    public const string Name = "Timing";
}
