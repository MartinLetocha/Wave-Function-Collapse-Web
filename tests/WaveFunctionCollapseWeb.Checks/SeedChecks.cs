using System.Reflection;
using WaveFunctionCollapseWeb.Algorithm;

internal static class SeedChecks
{
    private static readonly Func<string, int, int, int, int> Derive = typeof(InfiniteMapGenerator)
        .GetMethod("DeriveChunkSeed", BindingFlags.NonPublic | BindingFlags.Static)!
        .CreateDelegate<Func<string, int, int, int, int>>();

    public static int Run()
    {
        Assert(InfiniteMapGenerator.AlgorithmVersion == "2.1.2", "Verify seed compatibility when the algorithm version changes.");
        // These vectors were independently calculated from the specified tuple
        // bytes using Python's hashlib SHA-256, not copied from the C# function.
        (string Seed, int X, int Y, int Attempt, int Expected)[] vectors =
        [
            ("", 0, 0, 0, 460364727),
            ("experiment-000000", 0, -1, 0, 989575367),
            ("experiment-000000", 0, 1, 0, 169876676),
            ("Příliš žluťoučký 🗺️", int.MinValue, int.MaxValue, 7, 71344080),
            ("a\0b", -1, 2, 3, 264882227)
        ];
        foreach (var v in vectors)
            Assert(Derive(v.Seed, v.X, v.Y, v.Attempt) == v.Expected, "The versioned seed encoding changed.");
        Assert(Derive("\uD800", 0, 0, 0) != Derive("\uD801", 0, 0, 0), "UTF-16 seed code units were replaced or discarded.");
        Console.WriteLine("PASS compatibility with 2.1 seed vectors, signed extremes, and exact UTF-16 encoding");

        const int worldCount = 100_000;
        int legacyAliases = 0, comparisons = 0;
        (int X1, int Y1, int X2, int Y2)[] pairs = [(0, -1, 0, 1), (-1, 0, 1, 0)];
        for (int i = 0; i < worldCount; i++)
        {
            string world = $"experiment-{i:D6}";
            if (Stream(Legacy(world, 0, -1, 0)) == Stream(Legacy(world, 0, 1, 0)))
                legacyAliases++;
            foreach (var pair in pairs)
            {
                var attemptsA = new HashSet<int>();
                var attemptsB = new HashSet<int>();
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    int a = Derive(world, pair.X1, pair.Y1, attempt);
                    int b = Derive(world, pair.X2, pair.Y2, attempt);
                    Assert(a >= 0 && a < int.MaxValue && b >= 0 && b < int.MaxValue, "Seed outside the canonical constructor range.");
                    Assert(Stream(a) != Stream(b), $"Mirrored streams coincide for {world}, attempt {attempt}, pair {pair}.");
                    Assert(attemptsA.Add(a) && attemptsB.Add(b), $"An attempt reused a stream for {world}, pair {pair}.");
                    comparisons++;
                }
            }
        }
        // The old implementation must reproduce the observed systematic alias.
        // New uniqueness is asserted only for this fixed regression matrix, not
        // for the finite 31-bit seed space as a whole or as an independence proof.
        Assert(legacyAliases == 50_000, "The legacy control no longer demonstrates the sign-folding defect.");
        Assert(comparisons == 1_600_000, "The mirrored-coordinate matrix was not fully tested.");
        Console.WriteLine($"PASS {comparisons:N0} mirrored stream comparisons across {worldCount:N0} seeds and eight attempts; legacy initial y-axis aliases: {legacyAliases:N0}");
        return 2;
    }

    private static (int, int, int, int) Stream(int seed)
    {
        var r = new Random(seed);
        return (r.Next(), r.Next(), r.Next(), r.Next());
    }

    private static int Legacy(string seed, int x, int y, int attempt)
    {
        unchecked
        {
            uint hash = 2166136261;
            foreach (char character in seed) hash = (hash ^ character) * 16777619;
            hash = (hash ^ (uint)x) * 16777619;
            hash = (hash ^ (uint)y) * 16777619;
            return (int)((hash ^ (uint)attempt) * 16777619);
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
