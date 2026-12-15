namespace IslandEconomyRTS.Simulation.Core;

/// <summary>Deterministic PCG32 random generator. Its full state (<see cref="State"/>, <see cref="Increment"/>)
/// is serialized with the game state, so a loaded save continues the exact same sequence.</summary>
public sealed class SimRandom
{
    private const ulong Multiplier = 6364136223846793005UL;

    /// <summary>Internal generator state (serialized).</summary>
    public ulong State { get; set; }

    /// <summary>Stream selector, always odd (serialized).</summary>
    public ulong Increment { get; set; } = 1442695040888963407UL;

    /// <summary>For serialization only.</summary>
    public SimRandom()
    {
    }

    public SimRandom(ulong seed, ulong stream = 54)
    {
        Seed(seed, stream);
    }

    public void Seed(ulong seed, ulong stream = 54)
    {
        State = 0;
        Increment = (stream << 1) | 1UL;
        NextUInt();
        State += seed;
        NextUInt();
    }

    public uint NextUInt()
    {
        var old = State;
        State = unchecked(old * Multiplier + Increment);
        var xorShifted = (uint)(((old >> 18) ^ old) >> 27);
        var rot = (int)(old >> 59);
        return (xorShifted >> rot) | (xorShifted << ((-rot) & 31));
    }

    /// <summary>Uniform integer in [0, maxExclusive). Unbiased (rejection sampling).</summary>
    public int Next(int maxExclusive)
    {
        if (maxExclusive <= 0) throw new ArgumentOutOfRangeException(nameof(maxExclusive));
        var bound = (uint)maxExclusive;
        var threshold = unchecked(0u - bound) % bound;
        while (true)
        {
            var r = NextUInt();
            if (r >= threshold) return (int)(r % bound);
        }
    }

    /// <summary>Uniform integer in [minInclusive, maxExclusive).</summary>
    public int Next(int minInclusive, int maxExclusive)
    {
        if (maxExclusive <= minInclusive) throw new ArgumentOutOfRangeException(nameof(maxExclusive));
        return minInclusive + Next(maxExclusive - minInclusive);
    }

    /// <summary>Uniform double in [0, 1) with 32 bits of precision.</summary>
    public double NextDouble() => NextUInt() * (1.0 / 4294967296.0);

    public bool Chance(double probability) => NextDouble() < probability;

    public SimRandom Clone() => new() { State = State, Increment = Increment };
}
