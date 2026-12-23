using Honua.Sdk.SharedScenarios.Tests.Scenarios;
using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests;

public sealed class SuiteRunnerTests
{
    private const string Scenarios = """
        {
          "version": "1.0.0",
          "scenarios": [
            {
              "id": "A01", "tier": "pr", "layers": ["editable"], "requires": ["fault-proxy"],
              "appliesTo": { "sdks": ["dotnet"], "transports": ["grpc", "pmtiles"] },
              "parameters": { "path": ["read", "unsupported"], "size": [5, 7, 100] },
              "tierOverrides": [{ "when": { "transport": "grpc", "size": 100 }, "tier": "nightly" }],
              "exceptions": [{ "when": { "transport": "grpc", "size": 7 }, "reason": "It cannot occur" }]
            },
            { "id": "A02", "tier": "candidate", "appliesTo": { "sdks": ["dotnet"], "transports": ["grpc"] } },
            { "id": "A03", "tier": "pr", "appliesTo": { "sdks": ["js"], "transports": ["grpc"] } }
          ]
        }
        """;

    private const string Sdks = """{ "sdks": { "dotnet": { "readPaths": { "grpc": ["read"] } } } }""";

    [Theory]
    [InlineData("pr", "A01 on grpc, path=read, size=5")]
    [InlineData("nightly", "A01 on grpc, path=read, size=5|A01 on grpc, path=read, size=100")]
    [InlineData("candidate", "A01 on grpc, path=read, size=5|A01 on grpc, path=read, size=100|A02 on grpc")]
    public void Catalog_ListsEveryCaseThatAppliesAtTheTier(string tier, string expected)
    {
        var catalog = new ScenarioCatalog(Parse(Scenarios), Parse(Sdks));

        Assert.Equal(expected.Split('|'), catalog.CasesFor(tier).Select(scenarioCase => scenarioCase.ToString()));
    }

    [Fact]
    public void Catalog_StatesWhatACaseNeeds()
    {
        var scenarioCase = Assert.Single(new ScenarioCatalog(Parse(Scenarios), Parse(Sdks)).CasesFor("pr"));

        Assert.True(scenarioCase.NeedsProxy);
        Assert.True(scenarioCase.MayChangeData);
    }

    [Fact]
    public async Task Run_RecordsAFailedStepAndContinues()
    {
        await using var run = new ScenarioRun(new ScenarioCase("A01", "grpc", new Dictionary<string, JsonElement>()), environment: null!);

        await run.StepAsync("first", () => throw new InvalidOperationException("not possible\nsecond line"));
        await run.StepAsync("second", () =>
        {
            run.Observations["rowCount"] = 3;
            return Task.CompletedTask;
        });

        var result = ScenarioResult.From(run, System.Diagnostics.Stopwatch.StartNew());
        Assert.Equal("failed", result.Status);
        Assert.Equal("first: InvalidOperationException: not possible", result.Message);
        Assert.Equal(3, result.Observations["rowCount"]);
    }

    [Fact]
    public async Task UnknownScenario_Fails()
    {
        await using var run = new ScenarioRun(new ScenarioCase("A99", "grpc", new Dictionary<string, JsonElement>()), environment: null!);

        await Assert.ThrowsAsync<NotSupportedException>(() => ScenarioIndex.Find("A99")(run, CancellationToken.None));
    }

    [Fact]
    public void IdHash_SortsNumbersAndJoinsThemWithCommas()
        => Assert.Equal(IdHash.OfText(["2", "10"]), IdHash.OfNumbers([10L, 2L]));

    [Fact]
    public void Results_NameThePublishedPackageThatRan()
    {
        var path = Path.Join(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        try
        {
            new ScenarioResults("dotnet", "1.1.0", []) { PackageVersion = "8.0.0" }.Write(path);

            Assert.Equal("8.0.0", ConformanceEnvironment.ReadJson(path).GetProperty("packageVersion").GetString());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void CandidateTier_NeedsThePublishedPackage()
    {
        Assert.Null(SdkUnderTest.PackageVersionFor("pr", publishedVersion: null));
        Assert.Equal("8.0.0", SdkUnderTest.PackageVersionFor("candidate", "8.0.0"));
        Assert.Throws<InvalidOperationException>(() => SdkUnderTest.PackageVersionFor("candidate", publishedVersion: null));
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
