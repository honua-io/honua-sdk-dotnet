namespace Honua.Sdk.ProtocolIntegration.Tests;

// Kept under AheadOfPackage because the published packages read the missing layer as layer 0.
[Collection(ProtocolIntegrationCollection.Name)]
[Trait("Category", "ProtocolIntegration")]
public sealed class CatalogProtocolIntegrationTests(ProtocolIntegrationFixture fixture)
{
    [ProtocolIntegrationFact]
    public async Task MissingLayer_IsNotReadAsALayer()
    {
        using var timeout = fixture.CreateTimeoutScope();

        var present = await fixture.CatalogClient.GetLayerAsync(fixture.Options.ServiceName, fixture.Options.LayerId, timeout.Token);
        var missing = await fixture.CatalogClient.GetLayerAsync(fixture.Options.ServiceName, 987654, timeout.Token);

        Assert.Equal(fixture.Options.LayerId, present?.LayerId);
        Assert.Null(missing);
    }
}
