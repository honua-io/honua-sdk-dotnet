using System.Net;
using System.Net.Sockets;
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
    public void W10_IsRegistered()
        => Assert.Equal(
            (RunScenario)StreamScenarios.FollowLiveUpdatesAsync,
            ScenarioIndex.Find("W10"));

    [Fact]
    public void MeasureReconnects_CountsAttemptsAndDelaysAfterSecondCut()
    {
        ProxyLogEntry[] entries =
        [
            new(1, 10.0, "response", "GET", "/api/v1/streaming/features", "stream-cut"),
            new(2, 10.5, "response", "GET", "/api/v1/streaming/features", "stream-cut"),
            new(3, 10.75, "response", "GET", "/api/v1/streaming/features", "connection-refused"),
            new(4, 11.25, "response", "GET", "/api/v1/streaming/features", "connection-refused"),
            new(5, 12.25, "response", "GET", "/api/v1/streaming/features", "connection-refused"),
            new(6, 14.25, "response", "GET", "/api/v1/streaming/features", "connection-refused"),
            new(7, 18.25, "response", "GET", "/api/v1/streaming/features", "connection-refused"),
            new(8, 26.25, "response", "GET", "/api/v1/streaming/features", "forwarded"),
            new(9, 27.0, "response", "POST", "/rest/services/test/FeatureServer/0/applyEdits", "forwarded")
        ];

        var (count, delays) = StreamScenarios.MeasureReconnects(entries, secondCutSequence: 2, secondCutAt: 10.5);

        Assert.Equal(6, count);
        Assert.Equal([0.25, 0.5, 1.0, 2.0, 4.0, 8.0], delays);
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

    [Fact]
    public void ReaderLoad_FailsOnlyWhenACauseIsAMissingPart()
    {
        Assert.True(ReaderLoad.Failed(new InvalidOperationException("read", new DllNotFoundException("native"))));
        Assert.False(ReaderLoad.Failed(new InvalidOperationException("read", new FormatException("file"))));
        Assert.False(ReaderLoad.Failed(error: null));
    }

    [Fact]
    public async Task ConnectionMeter_CountsAConnectionWhileItsRequestRuns()
    {
        using var listener = new TcpListener(IPAddress.Loopback, port: 0);
        listener.Start();
        var origin = new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}");
        using var connections = new ConnectionMeter(origin);
        using var http = new HttpClient();

        var request = http.GetAsync(origin);
        using var connection = await listener.AcceptTcpClientAsync();
        await connection.GetStream().ReadExactlyAsync(new byte[1]);
        var whileItRuns = connections.Read();
        await connection.GetStream().WriteAsync("HTTP/1.1 204 No Content\r\n\r\n"u8.ToArray());
        using var response = await request;

        Assert.Equal(new ConnectionCount(InUse: 1, Idle: 0), whileItRuns);
        Assert.Equal(new ConnectionCount(InUse: 0, Idle: 1), await connections.ReadAfterReleaseAsync(expectedInUse: 0, CancellationToken.None));
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
