using Honua.Sdk.Abstractions.Features;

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
        Assert.DoesNotContain(FeatureCapabilities.Attachments, descriptor.Capabilities);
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
        Assert.Contains(FeatureCapabilities.Query, descriptor.Capabilities);
        Assert.DoesNotContain(FeatureCapabilities.ApplyEdits, descriptor.Capabilities);
        Assert.DoesNotContain(FeatureCapabilities.QueryRelated, descriptor.Capabilities);
        Assert.False(descriptor.Schema!.EditCapabilities!.SupportsAdds);
        Assert.False(descriptor.Schema.EditCapabilities.SupportsUpdates);
        Assert.False(descriptor.Schema.EditCapabilities.SupportsDeletes);
    }
}
