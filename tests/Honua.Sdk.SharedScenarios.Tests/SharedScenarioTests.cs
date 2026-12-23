using System.Diagnostics;
using Honua.Sdk.SharedScenarios.Tests.Scenarios;
using Honua.Sdk.SharedScenarios.Tests.Suite;
using Xunit.Abstractions;

namespace Honua.Sdk.SharedScenarios.Tests;

/// <summary>
/// Runs every scenario of the cross-SDK suite that applies to this SDK and writes what it observed.
/// The suite's checker decides from those observations which scenarios pass.
/// </summary>
public sealed class SharedScenarioTests(ITestOutputHelper output)
{
    private const string ResultsVariable = "SDK_CONFORMANCE_RESULTS";
    private static readonly TimeSpan LongestScenario = TimeSpan.FromMinutes(15);

    [ConformanceEnvironmentFact]
    public async Task EveryScenario_IsRunAndRecorded()
    {
        using var environment = ConformanceEnvironment.Load(Variable(ConformanceEnvironment.PathVariable));
        var catalog = ScenarioCatalog.Load(environment.ScenariosPath);
        var cases = catalog.CasesFor(environment.Tier);
        var results = new List<ScenarioResult>(cases.Count);
        foreach (var scenarioCase in cases)
        {
            var result = await RunAsync(scenarioCase, environment);
            output.WriteLine($"{scenarioCase}: {result.Status} {result.Message}");
            results.Add(result);
        }

        new ScenarioResults("dotnet", catalog.Version, results).Write(Variable(ResultsVariable));
        Assert.NotEmpty(results);
    }

    private static async Task<ScenarioResult> RunAsync(ScenarioCase scenarioCase, ConformanceEnvironment environment)
    {
        using var timeout = new CancellationTokenSource(LongestScenario);
        await using var run = new ScenarioRun(scenarioCase, environment);
        var elapsed = Stopwatch.StartNew();
        await run.StepAsync("prepare", async () =>
        {
            await environment.Traffic.StartAfreshAsync(timeout.Token);
            if (scenarioCase.MayChangeData)
            {
                await environment.ResetDataAsync(timeout.Token);
            }
        });
        if (run.Problems.Count == 0)
        {
            await run.StepAsync("scenario", () => ScenarioIndex.Find(scenarioCase.Scenario)(run, timeout.Token));
        }

        await run.StepAsync("clear faults", () => environment.Traffic.ClearFaultsAsync(CancellationToken.None));
        return ScenarioResult.From(run, elapsed);
    }

    private static string Variable(string name)
        => Environment.GetEnvironmentVariable(name)
            ?? throw new InvalidOperationException($"Set {name} to run the shared scenarios.");
}

/// <summary>A test that needs a running conformance environment.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class ConformanceEnvironmentFactAttribute : FactAttribute
{
    public ConformanceEnvironmentFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(ConformanceEnvironment.PathVariable)))
        {
            Skip = $"{ConformanceEnvironment.PathVariable} names no running conformance environment.";
        }
    }
}
