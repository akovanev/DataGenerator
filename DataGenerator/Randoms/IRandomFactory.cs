namespace Akov.DataGenerator.Randoms;

/// <summary>
/// Creates the <see cref="Random"/> used by one generation call.
/// </summary>
public interface IRandomFactory
{
    /// <summary>
    /// Creates a random instance for the seed. The same seed must produce the same sequence.
    /// </summary>
    Random Create(int seed);
}

internal sealed class SeededRandomFactory : IRandomFactory
{
    // new Random(seed) keeps the same algorithm across .NET versions, which makes seeded output portable.
    public Random Create(int seed) => new(seed);
}

internal static class SeedMixer
{
    public static int NewSeed() => Guid.NewGuid().GetHashCode() & int.MaxValue;

    /// <summary>
    /// Derives the seed of the n-th generation call from the generator seed (SplitMix64 finalizer).
    /// </summary>
    public static int Derive(int seed, long index)
    {
        unchecked
        {
            ulong z = (ulong)(uint)seed + ((ulong)index + 1) * 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            z ^= z >> 31;
            return (int)(z & int.MaxValue);
        }
    }
}
