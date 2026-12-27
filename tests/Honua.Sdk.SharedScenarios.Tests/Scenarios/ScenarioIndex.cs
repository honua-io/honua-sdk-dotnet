using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests.Scenarios;

internal delegate Task RunScenario(ScenarioRun run, CancellationToken cancellationToken);

/// <summary>The code for each scenario of the suite that this runner can run.</summary>
internal static class ScenarioIndex
{
    private static readonly Dictionary<string, RunScenario> Scenarios = new()
    {
        ["R01"] = ReadScenarios.ReadEverythingAsync,
        ["R02"] = ReadScenarios.ChangePageSizeAsync,
        ["R03"] = ReadScenarios.ReadPastOneHundredPagesAsync,
        ["R04"] = QueryScenarios.CountAndAggregateAsync,
        ["R05"] = QueryScenarios.ReadWindowsAndEmptySelectionsAsync,
        ["R06"] = ValueScenarios.KeepLargeNumbersAsync,
        ["R07"] = ValueScenarios.KeepNullsAndPartsAsync,
        ["R08"] = ValueScenarios.NameCoordinateSystemsAsync,
        ["R09"] = QueryScenarios.KeepFiltersAsync,
        ["R10"] = QueryScenarios.ReadWithLargeFiltersAsync,
        ["R11"] = ErrorScenarios.ReportFailuresAsync,
        ["R12"] = QueryScenarios.DiscoverWithoutCredentialsAsync,
        ["R13"] = CredentialScenarios.KeepCredentialsAsync,
        ["R14"] = ReadScenarios.ReadUnderPathPrefixAsync,
        ["R15"] = ValueScenarios.HonourCombinedQueryAsync,
        ["R16"] = LoadScenarios.ShareOneClientAsync,
        ["R17"] = AgentScenarios.KeepColumnsAsync,
        ["R18"] = ReadScenarios.ReadPastCappedReplyAsync,
        ["R19"] = ProcessScenarios.HonourLayerFilterAsync,
        ["R20"] = ProcessScenarios.RefuseUnnamedLayerAsync,
        ["W01"] = EditScenarios.ReportEveryEditAsync,
        ["W02"] = EditScenarios.SurviveLostReplyAsync,
        ["W03"] = OfflineScenarios.KeepOrderAfterRetryAsync,
        ["W04"] = OfflineScenarios.IsolateBadEditAsync,
        ["W05"] = OfflineScenarios.FollowServerDeletesAsync,
        ["W06"] = OfflineScenarios.KeepUnsentEditsVisibleAsync,
        ["W07"] = OfflineScenarios.RecoverFromOutageAsync,
        ["W08"] = OfflineScenarios.ResolveConflictAsync,
        ["W09"] = EditScenarios.KeepAttachmentAsync,
        ["W10"] = StreamScenarios.FollowLiveUpdatesAsync
    };

    public static RunScenario Find(string scenario)
        => Scenarios.TryGetValue(scenario, out var run)
            ? run
            : (_, _) => throw new NotSupportedException($"No code runs scenario {scenario}.");
}
