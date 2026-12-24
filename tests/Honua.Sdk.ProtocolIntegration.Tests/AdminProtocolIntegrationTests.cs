using Honua.Sdk.Admin;

namespace Honua.Sdk.ProtocolIntegration.Tests;

[Collection(ProtocolIntegrationCollection.Name)]
[Trait("Category", "ProtocolIntegration")]
public sealed class AdminProtocolIntegrationTests(ProtocolIntegrationFixture fixture)
{
    private readonly ProtocolIntegrationFixture _fixture = fixture;

    [ProtocolIntegrationFact]
    public async Task AdminCompatibility_AndServiceSettings_AreReachable()
    {
        using var timeout = _fixture.CreateTimeoutScope();

        var compatibility = await _fixture.AdminClient.CheckCompatibilityAsync(timeout.Token).ConfigureAwait(false);
        Assert.True(
            compatibility.IsSupported,
            compatibility.UnsupportedReason ?? "Containerized server did not meet the SDK compatibility baseline.");

        var settings = await _fixture.AdminClient.GetServiceSettingsAsync(
            _fixture.Options.ServiceName,
            timeout.Token).ConfigureAwait(false);

        Assert.Equal(_fixture.Options.ServiceName, settings.ServiceName);
        Assert.Contains(settings.EnabledProtocols, protocol => string.Equals(protocol, "Grpc", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(settings.EnabledProtocols, protocol => string.Equals(protocol, "FeatureServer", StringComparison.OrdinalIgnoreCase));
    }

    [ProtocolIntegrationFact]
    public async Task Catalog_SearchAndServiceLookup_AreReachable()
    {
        using var timeout = _fixture.CreateTimeoutScope();

        var services = await _fixture.CatalogClient.ListServicesAsync(cancellationToken: timeout.Token).ConfigureAwait(false);
        Assert.Contains(services, service => string.Equals(service.Name, _fixture.Options.ServiceName, StringComparison.OrdinalIgnoreCase));

        var service = await _fixture.CatalogClient.GetServiceAsync(_fixture.Options.ServiceName, timeout.Token).ConfigureAwait(false);
        Assert.NotNull(service);
        Assert.Equal(_fixture.Options.ServiceName, service.Name);
        Assert.NotEmpty(service.GeometryTypes);

        var points = await _fixture.CatalogClient.SearchAsync(new() { GeometryTypes = ["Point"] }, timeout.Token).ConfigureAwait(false);
        Assert.Contains(points.Items, item => string.Equals(item.ServiceName, _fixture.Options.ServiceName, StringComparison.OrdinalIgnoreCase));
    }

    [ProtocolIntegrationFact(ProtocolIntegrationRequiredFixture.Geocoding)]
    public async Task GeocodingForward_IsReachable()
    {
        using var timeout = _fixture.CreateTimeoutScope();

        var forward = await _fixture.GeocodingClient.ForwardGeocodeAsync(
            _fixture.Options.GeocodeText!,
            cancellationToken: timeout.Token).ConfigureAwait(false);
        Assert.NotEmpty(forward);
    }

    [ProtocolIntegrationFact(ProtocolIntegrationRequiredFixture.Geocoding)]
    public async Task GeocodingReverse_IsReachable()
    {
        using var timeout = _fixture.CreateTimeoutScope();
        var reverse = await _fixture.GeocodingClient.ReverseGeocodeAsync(
            _fixture.Options.ReverseGeocodeLatitude!.Value,
            _fixture.Options.ReverseGeocodeLongitude!.Value,
            cancellationToken: timeout.Token).ConfigureAwait(false);
        Assert.NotNull(reverse);
    }

    [ProtocolIntegrationFact(ProtocolIntegrationRequiredFixture.Geocoding)]
    public async Task GeocodingSuggest_IsReachable()
    {
        using var timeout = _fixture.CreateTimeoutScope();
        var suggestions = await _fixture.GeocodingClient.SuggestAsync(
            _fixture.Options.GeocodeText!,
            cancellationToken: timeout.Token).ConfigureAwait(false);
        Assert.NotEmpty(suggestions);
    }

    [ProtocolIntegrationFact(ProtocolIntegrationRequiredFixture.Geocoding)]
    public async Task GeocodingBatch_IsReachable()
    {
        using var timeout = _fixture.CreateTimeoutScope();
        var batch = await _fixture.GeocodingClient.BatchGeocodeAsync(
            [_fixture.Options.GeocodeText!],
            cancellationToken: timeout.Token).ConfigureAwait(false);
        if (batch is [null] && _fixture.GeocodingClient is Honua.Sdk.Admin.Geocoding.IHonuaBatchGeocodingClient detailedClient)
        {
            var detailed = await detailedClient.BatchGeocodeDetailedAsync(
                [_fixture.Options.GeocodeText!],
                cancellationToken: timeout.Token).ConfigureAwait(false);
            Assert.Fail("Batch geocode returned no candidate: " + string.Join("; ", detailed.Select(row =>
                $"input={row.InputId} status={row.Status ?? "none"} error={row.ErrorMessage ?? "none"} " +
                string.Join(",", row.Attributes.Select(attribute => $"{attribute.Key}={attribute.Value}")))));
        }

        Assert.NotNull(Assert.Single(batch));
    }

    [ProtocolIntegrationFact(ProtocolIntegrationRequiredFixture.Geocoding)]
    public async Task GeocodingBatch_ReturnsOneResultPerAddressInOrder()
    {
        using var timeout = _fixture.CreateTimeoutScope();

        var batch = await _fixture.GeocodingClient.BatchGeocodeAsync(
            [_fixture.Options.GeocodeText!, "zzqx no such place 000", _fixture.Options.GeocodeText!],
            cancellationToken: timeout.Token).ConfigureAwait(false);

        Assert.Equal([true, false, true], batch.Select(result => result is not null));
    }

    [ProtocolIntegrationFact(ProtocolIntegrationRequiredFixture.Geocoding)]
    public async Task GeocodingForward_AcceptsACountryFilter()
    {
        using var timeout = _fixture.CreateTimeoutScope();

        var forward = await _fixture.GeocodingClient.ForwardGeocodeAsync(
            _fixture.Options.GeocodeText!,
            new Honua.Sdk.Admin.Geocoding.ForwardGeocodeOptions { CountryCodes = ["US"] },
            timeout.Token).ConfigureAwait(false);

        Assert.NotEmpty(forward);
    }

    [ProtocolIntegrationFact(ProtocolIntegrationRequiredFixture.Geocoding)]
    public async Task GeocodingReverse_WhereNoAddressIsKnown_ReturnsNull()
    {
        using var timeout = _fixture.CreateTimeoutScope();

        Assert.Null(await _fixture.GeocodingClient.ReverseGeocodeAsync(-48.5, -123.4, cancellationToken: timeout.Token).ConfigureAwait(false));
    }

    [ProtocolIntegrationFact]
    public async Task McpSession_ListsAndCallsATool()
    {
        using var timeout = _fixture.CreateTimeoutScope();

        await _fixture.McpClient.InitializeAsync(cancellationToken: timeout.Token).ConfigureAwait(false);
        await _fixture.McpClient.InitializeAsync(cancellationToken: timeout.Token).ConfigureAwait(false);
        var tools = await _fixture.McpClient.ListToolsAsync(cancellationToken: timeout.Token).ConfigureAwait(false);
        Assert.NotEmpty(tools.Tools);

        var answer = await _fixture.McpClient.CallToolAsync(tools.Tools[0].Name, cancellationToken: timeout.Token).ConfigureAwait(false);
        Assert.NotEmpty(answer.Content);
    }

    [ProtocolIntegrationFact]
    public async Task OperateEvents_AreStreamedOnceEach()
    {
        using var timeout = _fixture.CreateTimeoutScope();

        var events = await ((IHonuaAdminOpsClient)_fixture.AdminClient).StreamOperateEventsAsync(cancellationToken: timeout.Token).ToListAsync(timeout.Token).ConfigureAwait(false);

        Assert.Equal(events.Count, events.Select(item => item.EventId).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(events.OrderByDescending(item => item.OccurredAt).Select(item => item.OccurredAt), events.Select(item => item.OccurredAt));
    }
}
