using System.Text.Json;
using System.Text.Json.Nodes;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer.Models;

namespace Honua.Sdk.ProtocolIntegration.Tests;

[Collection(ProtocolIntegrationCollection.Name)]
[Trait("Category", "ProtocolIntegration")]
public sealed class ReadOnlyServiceProtocolIntegrationTests(ProtocolIntegrationFixture fixture)
{
    private readonly ProtocolIntegrationFixture _fixture = fixture;

    [ProtocolIntegrationFact]
    public async Task GrpcDiscovery_OfAQueryOnlyLayer_ReportsNoEditsAndNoRelatedRecords()
        => AssertQueryOnly(await DiscoverAsync(_fixture.GrpcClient, FeatureProtocolIds.Grpc).ConfigureAwait(false));

    [ProtocolIntegrationFact]
    public async Task FeatureServerDiscovery_OfAQueryOnlyLayer_ReportsNoEditsAndNoRelatedRecords()
    {
        var descriptor = await DiscoverAsync(_fixture.FeatureServerClient, FeatureProtocolIds.GeoServicesFeatureService).ConfigureAwait(false);

        AssertQueryOnly(descriptor);
        Assert.DoesNotContain(FeatureCapabilities.Attachments, descriptor.Capabilities!);
    }

    [ProtocolIntegrationFact]
    public async Task GeoJsonQuery_ReturnsTheAttributesTheDatabaseHolds()
    {
        using var timeout = _fixture.CreateTimeoutScope();
        var pages = _fixture.FeatureServerClient.QueryPagesAsync(
            _fixture.Options.ReadOnlyServiceName,
            _fixture.Options.ReadOnlyLayerId,
            new FeatureServerQueryParams
            {
                Where = "1=1",
                OutFields = "*",
                OrderByFields = "objectid",
                ResultRecordCount = 2,
                Format = FeatureServerFormat.GeoJson,
            },
            timeout.Token);

        var rows = await pages.SelectMany(page => page.Features!).ToListAsync(timeout.Token).ConfigureAwait(false);

        var expected = JsonNode.Parse(_fixture.Options.ReadOnlyRowsJson ?? throw new InvalidOperationException("The start script did not publish the read-only rows."));
        var actual = JsonSerializer.SerializeToNode(rows.Select(row => row.Attributes));
        Assert.True(JsonNode.DeepEquals(expected, actual), $"Expected {expected?.ToJsonString()} but read {actual?.ToJsonString()}.");
        Assert.All(rows, row => Assert.Equal("Point", row.Geometry!.Value.GetProperty("type").GetString()));
    }

    private async Task<SourceDescriptor> DiscoverAsync(object client, string protocol)
    {
        using var timeout = _fixture.CreateTimeoutScope();
        return await ((IHonuaFeatureDescriptorClient)client).GetDescriptorAsync(
            new SourceDescriptor
            {
                Id = "read-only",
                Protocol = protocol,
                Locator = new SourceLocator
                {
                    ServiceId = _fixture.Options.ReadOnlyServiceName,
                    LayerId = _fixture.Options.ReadOnlyLayerId,
                },
            },
            timeout.Token).ConfigureAwait(false);
    }

    private static void AssertQueryOnly(SourceDescriptor descriptor)
    {
        Assert.Contains(FeatureCapabilities.Query, descriptor.Capabilities!);
        Assert.DoesNotContain(FeatureCapabilities.ApplyEdits, descriptor.Capabilities!);
        Assert.DoesNotContain(FeatureCapabilities.QueryRelated, descriptor.Capabilities!);
        Assert.False(descriptor.Schema!.EditCapabilities!.SupportsAdds);
        Assert.False(descriptor.Schema.EditCapabilities.SupportsUpdates);
        Assert.False(descriptor.Schema.EditCapabilities.SupportsDeletes);
    }
}
