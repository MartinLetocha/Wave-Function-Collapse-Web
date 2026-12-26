using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using WaveFunctionCollapseWeb.Algorithm;

if (args.Length is < 3 or > 4)
    throw new ArgumentException("Supply archived pilot inputs JSON, archived study plan JSON, and a fresh output directory. Optional fourth argument: --figures-only. Run from the repository root.");
string pilotPath = Path.GetFullPath(args[0]);
string studyPath = Path.GetFullPath(args[1]);
string output = Path.GetFullPath(args[2]);
bool figuresOnly = args.Length == 4 && args[3] == "--figures-only";
if (args.Length == 4 && !figuresOnly) throw new ArgumentException("Unknown option.");
Directory.CreateDirectory(output);
var json = new JsonSerializerOptions { WriteIndented = true };
using var pilotDocument = JsonDocument.Parse(File.ReadAllText(pilotPath));
var pilotRoot = pilotDocument.RootElement;
var fixtures = pilotRoot.GetProperty("Fixtures").Deserialize<ExperimentFixture[]>()!;
var pilotPlan = pilotRoot.GetProperty("Plan").Deserialize<ExperimentPlan>()!;
var studyPlan = JsonSerializer.Deserialize<StudyPlan>(File.ReadAllText(studyPath))!;
var tileNames = pilotRoot.GetProperty("TileNames").Deserialize<Dictionary<Guid, string>>()!;

if (Directory.EnumerateFileSystemEntries(output).Any())
    throw new InvalidOperationException("Choose an empty directory to preserve existing evidence.");
WriteFigure();
if (figuresOnly) return;

var sources = new[] {
    "tests/WaveFunctionCollapseWeb.ThesisRerun/Program.cs",
    "tests/WaveFunctionCollapseWeb.ThesisRerun/VersionAlias.cs",
    "tests/WaveFunctionCollapseWeb.ThesisRerun/WaveFunctionCollapseWeb.ThesisRerun.csproj",
    "WaveFunctionCollapseWeb/Algorithm/Experiments.cs",
    "WaveFunctionCollapseWeb/Algorithm/Studies.cs",
    "WaveFunctionCollapseWeb/Algorithm/InfiniteMapGenerator.cs",
    "WaveFunctionCollapseWeb/Algorithm/GenerationOptions.cs",
    "WaveFunctionCollapseWeb/Algorithm/GenerationDiagnostics.cs",
    "WaveFunctionCollapseWeb/Models/BiomeDefinition.cs",
    "WaveFunctionCollapseWeb/Models/RuleTile.cs"
};
var sourceHashes = sources.ToDictionary(p => p, HashFile);
DateTimeOffset started = DateTimeOffset.UtcNow;
var env = new {
    AlgorithmVersion = InfiniteMapGenerator.AlgorithmVersion,
    StartedUtc = started,
    Runtime = Environment.Version.ToString(),
    Framework = RuntimeInformation.FrameworkDescription,
    OS = RuntimeInformation.OSDescription,
    Kernel = Environment.OSVersion.ToString(),
    ProcessArchitecture = RuntimeInformation.ProcessArchitecture.ToString(),
    LogicalProcessors = Environment.ProcessorCount,
    Build = Experiments.BuildConfiguration,
    OriginalPilotInputSHA256 = HashFile(pilotPath),
    OriginalStudyPlanSHA256 = HashFile(studyPath),
    SolverSourceSHA256 = sourceHashes,
    Caveats = new[] {
        $"Rerun with algorithm {InfiniteMapGenerator.AlgorithmVersion}. Keep measurements separate by version and environment.",
        "CPU scheduling, just-in-time compilation and garbage collection are not experimentally controlled.",
        "Allocated bytes are cumulative managed allocations on the solver thread, not peak memory.",
        "Recovery repeats repeat the same problem; they are timing repetitions, not independent problem instances.",
        "Bounded recovery is incomplete; failure under a budget does not prove unsatisfiability.",
        "Supplementary map-hash and failure-location replays are outside the timed studies."
    }
};
Write("rerun-environment.json", env);
File.Copy(studyPath, Path.Combine(output, "extended-study-plan.json"));
var revisedPilot = JsonNode.Parse(File.ReadAllText(pilotPath))!;
revisedPilot["AlgorithmVersion"] = InfiniteMapGenerator.AlgorithmVersion;
revisedPilot["Runtime"] = Environment.Version.ToString();
revisedPilot["Purpose"] = $"Archived pilot matrix rerun with algorithm {InfiniteMapGenerator.AlgorithmVersion} on {started:yyyy-MM-dd}.";
File.WriteAllText(Path.Combine(output, "pilot-inputs.json"), revisedPilot.ToJsonString(json));

Studies.VerifyMetrics();
var pilot = await Experiments.RunAsync(fixtures, pilotPlan, new ProgressPrinter("pilot"));
File.WriteAllText(Path.Combine(output, "pilot-results.csv"), Experiments.Csv(pilot), new UTF8Encoding(false));
Write("pilot-results.json", pilot);
var recovery = await Studies.RunAsync(studyPlan, StudyPreset.Backtracking, new ProgressPrinter("recovery"));
File.WriteAllText(Path.Combine(output, "recovery-results.csv"), Studies.Csv(recovery), new UTF8Encoding(false));
Write("recovery-bundle.json", new { AlgorithmVersion = InfiniteMapGenerator.AlgorithmVersion, Runtime = Environment.Version.ToString(), Preset = "Backtracking", Plan = studyPlan, Results = recovery });
var boundary = await Studies.RunAsync(studyPlan, StudyPreset.ChunkBoundaries, new ProgressPrinter("boundary"));
File.WriteAllText(Path.Combine(output, "boundary-results.csv"), Studies.Csv(boundary), new UTF8Encoding(false));
Write("boundary-bundle.json", new { AlgorithmVersion = InfiniteMapGenerator.AlgorithmVersion, Runtime = Environment.Version.ToString(), Preset = "ChunkBoundaries", Plan = studyPlan, Results = boundary });

// Supplemental deterministic replays produce evidence unavailable in the pilot CSV.
var fingerprints = new List<object>();
var gridPalette = fixtures.SelectMany(f => f.Input).Select(c => c.Tile).Distinct().OrderBy(id => id).ToArray();
const string gridSymbols = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz+/";
if (gridPalette.Length > gridSymbols.Length) throw new InvalidOperationException("Compact grid palette exceeds 64 tiles.");
var gridCodes = gridPalette.Select((id, i) => (id, symbol: gridSymbols[i])).ToDictionary(p => p.id, p => p.symbol);
var grids = new List<object>();
foreach (var r in pilot.Where(r => r.Instructions != "Independent random"))
{
    var fixture = fixtures.Single(f => f.Name == r.Fixture);
    var input = fixture.Input.ToDictionary(c => (c.X, c.Y), c => c.Tile);
    var options = new GenerationOptions(Enum.Parse<TileInstructionMode>(r.Instructions), Enum.Parse<CollapseStrategy>(r.Collapse),
        Enum.Parse<RecoveryStrategy>(r.Recovery), 100, false);
    var map = new InfiniteMapGenerator(input, r.Seed, options, fixture.Biomes);
    string? error = null;
    for (int y = 0; y < r.Size; y += 20)
    for (int x = 0; x < r.Size; x += 20)
    {
        var request = map.EnsureViewport(x, y, 20, 20);
        error ??= request.Error;
    }
    var quality = Experiments.Measure(map.Tiles, map.DescribeRules(), options.Instructions);
    bool complete = error == null && map.Tiles.Count == r.Size * r.Size;
    if (complete != r.Success || quality.Regions != r.Regions || quality.Largest != r.LargestRegionFraction || quality.Proportions != r.TileProportions)
        throw new InvalidOperationException("Pilot supplementary replay changed a recorded non-timing result.");
    fingerprints.Add(new { r.Fixture, r.Seed, r.Size, r.Instructions, r.Collapse, r.Recovery, Complete = complete, OutputHash = Studies.MapHash(map.Tiles) });
    grids.Add(new { r.Fixture, r.Seed, r.Size, r.Instructions, r.Collapse, r.Recovery, Complete = complete,
        Rows = Enumerable.Range(0, r.Size).Select(y => new string(Enumerable.Range(0, r.Size)
            .Select(x => map.Tiles.TryGetValue((x, y), out var tile) ? gridCodes[tile] : '.').ToArray())).ToArray() });
}
Write("pilot-output-hashes.json", fingerprints);
Write("pilot-grids.json", new { AlgorithmVersion = InfiniteMapGenerator.AlgorithmVersion,
    Encoding = "Rows are top-to-bottom, symbols left-to-right; '.' denotes an unpublished cell.",
    Palette = gridPalette.Select((id, i) => new { Symbol = gridSymbols[i].ToString(), Tile = id, Name = tileNames.GetValueOrDefault(id, id.ToString()) }).ToArray(), Maps = grids });

var failureReplays = new List<object>();
var borders = new List<object>();
foreach (var r in boundary.Where(r => !r.Complete))
{
    var fixture = studyPlan.Fixtures.Single(f => f.Name == r.Case.Fixture && f.Study == "boundary");
    var input = fixture.Cells.ToDictionary(c => (c.X, c.Y), c => c.Tile);
    var map = new InfiniteMapGenerator(input, $"experiment-{r.Case.Seed:D6}", new(r.Case.Mode, CollapseStrategy.Entropy, r.Case.Recovery, r.Case.Limit, false));
    var requests = new List<object>();
    foreach (var request in r.Case.Requests)
    {
        string[] fixedSides = new[] {
            ("left", (request.X - 1, request.Y)), ("right", (request.X + 20, request.Y)),
            ("top", (request.X, request.Y - 1)), ("bottom", (request.X, request.Y + 20))
        }.Where(p => map.Tiles.ContainsKey(p.Item2)).Select(p => p.Item1).ToArray();
        int decisions = map.Statistics.Decisions;
        int attempts = map.Statistics.Attempts;
        var result = map.EnsureViewport(request.X, request.Y, 20, 20);
        if (result.Error != null)
        {
            // Express the border relative to the missing chunk, as in the thesis supplement.
            var border = map.Tiles.Select(p => new { x = p.Key.X - request.X, y = p.Key.Y - request.Y, tile = p.Value })
                .Where(p => (p.x is -1 or 20 && p.y is >= 0 and < 20) ||
                            (p.y is -1 or 20 && p.x is >= 0 and < 20))
                .ToArray();
            borders.Add(new
            {
                fixture = r.Case.Fixture, seed = r.Case.Seed, x = request.X, y = request.Y, border,
                decisions = map.Statistics.Decisions - decisions,
                attempts = map.Statistics.Attempts - attempts
            });
        }
        requests.Add(new { TileX = request.X, TileY = request.Y, ChunkX = request.X / 20, ChunkY = request.Y / 20, FixedSides = fixedSides, Failed = result.Error != null, result.Error });
    }
    string hash = Studies.MapHash(map.Tiles);
    if (hash != r.OutputHash) throw new InvalidOperationException("Failure replay output hash mismatch.");
    failureReplays.Add(new { r.Case.Fixture, Mode = r.Case.Mode.ToString(), r.Case.Size, r.Case.Route, r.Case.Seed, OutputHash = hash, Requests = requests });
}
Write("boundary-failure-replays.json", failureReplays);
Write("borders.json", borders);
foreach (var source in sourceHashes)
    if (HashFile(source.Key) != source.Value) throw new InvalidOperationException("A measured source file changed during the rerun.");
Write("completion.json", new { AlgorithmVersion = InfiniteMapGenerator.AlgorithmVersion, StartedUtc = started, CompletedUtc = DateTimeOffset.UtcNow,
    PilotExecutions = pilot.Count, RecoveryExecutions = recovery.Count, BoundaryExecutions = boundary.Count,
    SupplementaryPilotReplays = fingerprints.Count, SupplementaryBoundaryFailureReplays = failureReplays.Count,
    AllMeasuredSourcesUnchanged = true });
Console.WriteLine("Completed corrected pilot, recovery, boundary and supplementary replays; measured sources unchanged.");

void Write(string name, object value) => File.WriteAllText(Path.Combine(output, name), JsonSerializer.Serialize(value, json), new UTF8Encoding(false));
void WriteFigure()
{
    var fixture = fixtures.Single(f => f.Name == "River");
    var input = fixture.Input.ToDictionary(c => (c.X, c.Y), c => c.Tile);
    var maps = new List<object>();
    foreach (var mode in Enum.GetValues<TileInstructionMode>())
    {
        var map = new InfiniteMapGenerator(input, "experiment-000000", new(mode, CollapseStrategy.Entropy, RecoveryStrategy.Restart, 100, false));
        var result = map.EnsureViewport(0, 0, 20, 20);
        var quality = Experiments.Measure(map.Tiles, map.DescribeRules(), mode);
        if (result.Error != null || map.Tiles.Count != 400 || quality.Violations != 0) throw new InvalidOperationException("Figure generation failed.");
        maps.Add(new { Mode = mode.ToString(), Width = 20, Height = 20, quality.Regions, LargestRegionFraction = quality.Largest,
            TileProportions = JsonSerializer.Deserialize<Dictionary<Guid, double>>(quality.Proportions),
            Cells = map.Tiles.OrderBy(p => p.Key.Y).ThenBy(p => p.Key.X).Select(p => new MapCell(p.Key.X, p.Key.Y, p.Value)).ToArray(),
            OutputHash = Studies.MapHash(map.Tiles) });
    }
    Write("figure1-tiles.json", new { AlgorithmVersion = InfiniteMapGenerator.AlgorithmVersion, Runtime = Environment.Version.ToString(),
        Seed = "experiment-000000", Collapse = "Entropy", Recovery = "Restart", Biomes = false, Fixture = fixture, TileNames = tileNames, Maps = maps });
    Console.WriteLine("Wrote Figure 1 tiles from the corrected solver.");
}
static string HashFile(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

sealed class ProgressPrinter(string name) : IProgress<(int Done, int Total)>
{
    public void Report((int Done, int Total) p)
    {
        if (p.Done > 0 && (p.Done % 90 == 0 || p.Done == p.Total)) Console.WriteLine($"{name}: {p.Done}/{p.Total}");
    }
}
