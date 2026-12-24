using Honua.Sdk.SharedScenarios.Tests.Reading;
using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests.Scenarios;

/// <summary>Where a configured credential goes when a response or a caller leads to another origin.</summary>
internal static class CredentialScenarios
{
    private const int Layer = ConformanceLayers.Points50K;

    public static async Task KeepCredentialsAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        await run.StepAsync("first origin", () => ReadOneRowAsync(run, cancellationToken)).ConfigureAwait(false);
        var refusal = await Record.ExceptionAsync(() => LeadAwayAsync(run, cancellationToken)).ConfigureAwait(false);
        run.Observations["refusedWithTypedError"] = refusal is HonuaException;
        await run.StepAsync("route", () => refusal is null or HonuaException ? Task.CompletedTask : Task.FromException(refusal))
            .ConfigureAwait(false);
        await run.StepAsync("request logs", async () =>
        {
            var first = await run.Traffic.FirstOriginAsync(cancellationToken).ConfigureAwait(false);
            var second = await run.Traffic.SecondOriginAsync(cancellationToken).ConfigureAwait(false);
            run.Observations["firstOriginCredentialCount"] = first.Count(request => request.HasCredential);
            run.Observations["secondOriginRequestCount"] = second.Count;
            run.Observations["credentialCount"] = second.Count(request => request.HasCredential);
        }).ConfigureAwait(false);
    }

    private static Task ReadOneRowAsync(ScenarioRun run, CancellationToken cancellationToken)
        => run.Reader.CollectAsync(Layer, new SourceQuery { Limit = 1 }, cancellationToken);

    private static async Task LeadAwayAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        switch (run.Case.Text("route"))
        {
            case "next-link":
                await run.Traffic.ArmAsync(new { kind = "next-link" }, cancellationToken).ConfigureAwait(false);
                await ReadTwoPagesAsync(run, cancellationToken).ConfigureAwait(false);
                break;
            case "redirect":
                await run.Traffic.ArmAsync(new { kind = "redirect" }, cancellationToken).ConfigureAwait(false);
                await ReadOneRowAsync(run, cancellationToken).ConfigureAwait(false);
                break;
            default:
                await OpenAddressAsync(run, cancellationToken).ConfigureAwait(false);
                break;
        }
    }

    private static async Task ReadTwoPagesAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        var pageCount = 0;
        await foreach (var _ in run.Reader.StreamAsync(Layer, new SourceQuery(), cancellationToken).ConfigureAwait(false))
        {
            if (++pageCount == 2)
            {
                return;
            }
        }
    }

    private static Task OpenAddressAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        var origin = run.Environment.SecondOrigin;
        if (run.Case.Transport == "odata")
        {
            return run.Clients.OData.QueryNextPageAsync(new Uri(origin, $"/odata/Features?$filter=LayerId eq {Layer}"), cancellationToken: cancellationToken);
        }

        var isCollection = run.Case.Transport == "ogc-features";
        var source = run.Clients.Sources.FromDescriptor(new SourceDescriptor
        {
            Id = "another-origin",
            Protocol = run.Case.Transport switch
            {
                "ogc-features" => FeatureProtocolIds.OgcFeatures,
                "grpc" => FeatureProtocolIds.Grpc,
                _ => FeatureProtocolIds.GeoServicesFeatureService
            },
            Locator = new SourceLocator
            {
                Url = new Uri(origin, isCollection
                    ? $"/ogc/features/collections/{Layer}"
                    : $"/rest/services/{ConformanceLayers.Service}/FeatureServer/{Layer}").AbsoluteUri,
                ServiceId = ConformanceLayers.Service,
                LayerId = Layer,
                CollectionId = Layer.ToString(CultureInfo.InvariantCulture)
            }
        });
        return source.QueryAsync(new SourceQuery { Limit = 1 }, cancellationToken);
    }
}
