using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WaveFunctionCollapseWeb.Algorithm;

if (args.Length != 2)
    throw new ArgumentException("Supply the study plan JSON and output directory. Run from the repository root.");
var planPath = Path.GetFullPath(args[0]);
var output = Path.GetFullPath(args[1]);
Directory.CreateDirectory(output);
if (Directory.EnumerateFileSystemEntries(output).Any())
    throw new InvalidOperationException("Choose an empty directory to preserve existing evidence.");
var json = new JsonSerializerOptions { WriteIndented = true };
var plan = JsonSerializer.Deserialize<StudyPlan>(File.ReadAllText(planPath))!;
Studies.VerifyMetrics();
var sources = new[] {
    "tests/WaveFunctionCollapseWeb.Studies/Program.cs",
    "tests/WaveFunctionCollapseWeb.Studies/WaveFunctionCollapseWeb.Studies.csproj",
    "WaveFunctionCollapseWeb/Algorithm/Studies.cs",
    "WaveFunctionCollapseWeb/Algorithm/InfiniteMapGenerator.cs",
    "WaveFunctionCollapseWeb/Algorithm/GenerationOptions.cs",
    "WaveFunctionCollapseWeb/Algorithm/GenerationDiagnostics.cs",
    "WaveFunctionCollapseWeb/Models/BiomeDefinition.cs",
    "WaveFunctionCollapseWeb/Models/RuleTile.cs"
};
var sourceHashes = sources.ToDictionary(p => p, HashFile);
File.WriteAllText(Path.Combine(output, "extended-environment.json"), JsonSerializer.Serialize(new {
    StartedUtc = DateTimeOffset.UtcNow, Runtime = Environment.Version.ToString(),
    OS = Environment.OSVersion.ToString(), LogicalProcessors = Environment.ProcessorCount,
#if DEBUG
    Build = "Debug",
#else
    Build = "Release",
#endif
    PlanSHA256 = HashFile(planPath), SolverSourceSHA256 = sourceHashes,
    Caveats = new[] { "Ordinary desktop workload; no CPU affinity or thermal control.",
        "Allocated bytes are managed allocations on the solver thread, not peak memory.",
        "Recovery repeats repeat the same seed; they are timing repetitions, not independent problem instances.",
        "A timeout is retained as a failure, not removed from summaries.",
        "Bounded recovery is incomplete; an exhausted budget does not prove unsatisfiability." }
}, json));

foreach (var preset in Enum.GetValues<StudyPreset>())
{
    string name = Studies.Name(preset);
    var results = await Studies.RunAsync(plan, preset, new StudyProgress(name));
    File.WriteAllText(Path.Combine(output, name + "-results.csv"), Studies.Csv(results), new UTF8Encoding(false));
}
foreach (var source in sourceHashes)
    if (HashFile(source.Key) != source.Value) throw new InvalidOperationException("A measured source file changed during the study.");
Console.WriteLine("Completed both studies; source hashes unchanged.");

static string HashFile(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
sealed class StudyProgress(string name) : IProgress<(int Done, int Total)>
{
    public void Report((int Done, int Total) progress)
    {
        if (progress.Done > 0 && (progress.Done % 30 == 0 || progress.Done == progress.Total))
            Console.WriteLine($"{name}: {progress.Done}/{progress.Total}");
    }
}
