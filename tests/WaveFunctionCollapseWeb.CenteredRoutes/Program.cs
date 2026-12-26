using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WaveFunctionCollapseWeb.Algorithm;

if (args.Length != 3)
    throw new ArgumentException("Supply the study plan, primary boundary bundle and a fresh output directory.");

var plan = JsonSerializer.Deserialize<StudyPlan>(File.ReadAllText(args[0]))!;
Studies.Validate(plan, StudyPreset.ChunkBoundaries);
var fixtures = plan.Fixtures.Where(f => f.Study == "boundary").ToDictionary(f => f.Name);
if (plan.Seeds != 30 || fixtures.Count != 3)
    throw new ArgumentException("The centered comparison needs three boundary fixtures and thirty seeds.");
var samples = fixtures.ToDictionary(p => p.Key, p => p.Value.Cells.ToDictionary(c => (c.X, c.Y), c => c.Tile));
var rules = samples.ToDictionary(p => p.Key, p => Studies.ExtractPairs(p.Value));
var inputHashes = fixtures.ToDictionary(p => p.Key,
    p => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(p.Value.Cells))));

using var bundle = JsonDocument.Parse(File.ReadAllText(args[1]));
if (bundle.RootElement.GetProperty("AlgorithmVersion").GetString() != InfiniteMapGenerator.AlgorithmVersion)
    throw new InvalidOperationException("Primary and supplement algorithm versions differ.");
var primary = bundle.RootElement.GetProperty("Results").Deserialize<StudyResult[]>()!;
var originLast = primary.Where(r => r.Case.Route == "origin-last").ToArray();
var byProblem = originLast.ToDictionary(r => Problem(r.Case));

var cases = (from fixture in fixtures.Values
             from mode in Enum.GetValues<TileInstructionMode>()
             from size in new[] { 40, 60 }
             from route in new[] { "centered-row-major", "centered-reverse-row-major" }
             from seed in Enumerable.Range(0, plan.Seeds)
             select new StudyCase("boundary-centered-control", fixture.Name, mode, RecoveryStrategy.Restart,
                 0, seed, 1, size, route, Studies.Route(size, route))).ToList();

// Check every pairing before writing files or starting the extra 1,080 runs.
if (byProblem.Count != cases.Count / 2)
    throw new InvalidOperationException("Expected 540 primary origin-last rows.");
foreach (var c in cases.DistinctBy(Problem))
{
    if (!byProblem.TryGetValue(Problem(c), out var original) || original.InputHash != inputHashes[c.Fixture] ||
        original.Case.Study != "boundary" || original.Case.Recovery != c.Recovery || original.Case.Limit != c.Limit ||
        !original.Case.Requests.SequenceEqual(Studies.Route(c.Size, "origin-last")))
        throw new InvalidOperationException($"Primary inputs or route differ for {Problem(c)}.");
}

string output = Path.GetFullPath(args[2]);
Directory.CreateDirectory(output);
if (Directory.EnumerateFileSystemEntries(output).Any())
    throw new InvalidOperationException("Choose an empty directory to preserve existing evidence.");

string[] sources =
[
    "tests/WaveFunctionCollapseWeb.CenteredRoutes/Program.cs",
    "tests/WaveFunctionCollapseWeb.CenteredRoutes/WaveFunctionCollapseWeb.CenteredRoutes.csproj",
    "WaveFunctionCollapseWeb/Algorithm/Studies.cs",
    "WaveFunctionCollapseWeb/Algorithm/InfiniteMapGenerator.cs",
    "WaveFunctionCollapseWeb/Algorithm/GenerationOptions.cs",
    "WaveFunctionCollapseWeb/Algorithm/GenerationDiagnostics.cs",
    "WaveFunctionCollapseWeb/Models/BiomeDefinition.cs",
    "WaveFunctionCollapseWeb/Models/RuleTile.cs"
];
var sourceHashes = sources.ToDictionary(p => p, HashFile);
const int executionOrderSeed = 20261203;
Studies.Shuffle(cases, executionOrderSeed);
var started = DateTimeOffset.UtcNow;
var json = new JsonSerializerOptions { WriteIndented = true };
Write("centered-environment.json", new
{
    AlgorithmVersion = InfiniteMapGenerator.AlgorithmVersion,
    Runtime = Environment.Version.ToString(),
    OS = Environment.OSVersion.ToString(),
    LogicalProcessors = Environment.ProcessorCount,
    StartedUtc = started,
    ExecutionOrderSeed = executionOrderSeed,
    NewExecutions = cases.Count,
    ReusedPrimaryOriginLastExecutions = originLast.Length,
    PlanSHA256 = HashFile(args[0]),
    PrimaryBoundaryBundleSHA256 = HashFile(args[1]),
    SourceHashes = sourceHashes,
    Purpose = "Compare request orders on the same coordinates. Keep the 1,620 primary runs separate.",
    Caveats = new[]
    {
        "This exploratory comparison followed inspection of the original failures.",
        "Only completion, fixed-tile preservation, edge validity and output hashes are interpreted.",
        "At 40 × 40, centered row-major and origin-last use the same request list."
    }
});

var results = new List<StudyResult>(cases.Count);
foreach (var c in cases)
{
    results.Add(Studies.Execute(c, results.Count + 1, inputHashes[c.Fixture], samples[c.Fixture],
        rules[c.Fixture], plan.SecondsPerRun, CancellationToken.None));
    if (results.Count % 90 == 0) Console.WriteLine($"centered control: {results.Count}/{cases.Count}");
}
foreach (var (path, hash) in sourceHashes)
    if (HashFile(path) != hash) throw new InvalidOperationException($"Source changed during the study: {path}");

var paired = results.Select(r => (Run: r, Original: byProblem[Problem(r.Case)])).ToArray();
var identical = paired.Where(p => p.Run.Case.Size == 40 && p.Run.Case.Route == "centered-row-major").ToArray();
foreach (var (run, original) in identical)
{
    if (!run.Case.Requests.SequenceEqual(original.Case.Requests) ||
        run.OutputHash != original.OutputHash || run.Complete != original.Complete)
        throw new InvalidOperationException($"Identical 40 × 40 routes diverged for {Problem(run.Case)}.");
}

var summary = paired.GroupBy(p => (p.Run.Case.Fixture, p.Run.Case.Mode, p.Run.Case.Size, p.Run.Case.Route))
    .OrderBy(g => g.Key.Fixture).ThenBy(g => g.Key.Mode).ThenBy(g => g.Key.Size).ThenBy(g => g.Key.Route)
    .Select(g => new
    {
        g.Key.Fixture, Mode = g.Key.Mode.ToString(), g.Key.Size, g.Key.Route,
        Runs = g.Count(),
        Completed = g.Count(p => p.Run.Complete),
        OriginLastCompleted = g.Count(p => p.Original.Complete),
        ControlOnly = g.Count(p => p.Run.Complete && !p.Original.Complete),
        OriginLastOnly = g.Count(p => !p.Run.Complete && p.Original.Complete),
        SameOutputHash = g.Count(p => p.Run.OutputHash == p.Original.OutputHash),
        InvalidEdges = g.Sum(p => p.Run.Edges.InternalInvalid + p.Run.Edges.BoundaryInvalid),
        ChangedTiles = g.Sum(p => p.Run.Changed),
        Timeouts = g.Count(p => p.Run.TimedOut)
    });

File.WriteAllText(Path.Combine(output, "centered-results.csv"), Studies.Csv(results), new UTF8Encoding(false));
Write("centered-bundle.json", new
{
    AlgorithmVersion = InfiniteMapGenerator.AlgorithmVersion,
    Runtime = Environment.Version.ToString(),
    Plan = plan, Results = results, PrimaryOriginLastResults = originLast
});
Write("centered-findings.json", new
{
    AlgorithmVersion = InfiniteMapGenerator.AlgorithmVersion,
    StartedUtc = started, CompletedUtc = DateTimeOffset.UtcNow,
    NewExecutions = results.Count, ReusedPrimaryOriginLastExecutions = originLast.Length,
    Completed = results.Count(r => r.Complete),
    InvalidEdges = results.Sum(r => r.Edges.InternalInvalid + r.Edges.BoundaryInvalid),
    ChangedTiles = results.Sum(r => r.Changed),
    Timeouts = results.Count(r => r.TimedOut),
    Identical40x40RouteChecks = identical.Length,
    Summary = summary
});
Console.WriteLine("Centered-route outcome control complete. Sources unchanged.");

static (string Fixture, TileInstructionMode Mode, int Size, int Seed) Problem(StudyCase c) =>
    (c.Fixture, c.Mode, c.Size, c.Seed);

void Write(string name, object value) =>
    File.WriteAllText(Path.Combine(output, name), JsonSerializer.Serialize(value, json));

static string HashFile(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
