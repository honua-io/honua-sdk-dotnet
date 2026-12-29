using System.Diagnostics;
using System.Text.Json.Serialization;

namespace Honua.Sdk.SharedScenarios.Tests.Suite;

internal sealed record ScenarioResult
{
    public required string Scenario { get; init; }

    public required string Transport { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, JsonElement>? Parameters { get; init; }

    public required string Status { get; init; }

    public required IReadOnlyDictionary<string, object?> Observations { get; init; }

    public required double DurationSeconds { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Message { get; init; }

    public static ScenarioResult From(ScenarioRun run, Stopwatch elapsed) => new()
    {
        Scenario = run.Case.Scenario,
        Transport = run.Case.Transport,
        Parameters = run.Case.Parameters.Count == 0 ? null : run.Case.Parameters,
        Status = run.Problems.Count == 0 ? "passed" : "failed",
        Observations = run.Observations,
        DurationSeconds = Math.Round(elapsed.Elapsed.TotalSeconds, 3),
        Message = run.Problems.Count == 0 ? null : string.Join("; ", run.Problems)
    };
}

/// <summary>The results file. The verify action of the suite decides from the observations what passes.</summary>
internal sealed record ScenarioResults(string Sdk, string SuiteVersion, IReadOnlyList<ScenarioResult> Results)
{
    private static readonly JsonSerializerOptions Format = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PackageVersion { get; init; }

    public void Write(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, Format));
    }
}
