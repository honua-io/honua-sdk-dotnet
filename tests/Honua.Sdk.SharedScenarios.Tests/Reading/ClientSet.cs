using Honua.Sdk.Admin;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.Grpc;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.OData;
using Honua.Sdk.OgcFeatures.OData.Extensions;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.Processes;
using Honua.Sdk.SharedScenarios.Tests.Suite;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.SharedScenarios.Tests.Reading;

internal sealed record ClientSettings
{
    public Uri? Address { get; init; }

    public string? ApiKey { get; init; }

    public string? BearerToken { get; init; }

    public TimeSpan? Timeout { get; init; }

    public Func<HttpMessageHandler>? PrimaryHandler { get; init; }
}

/// <summary>The SDK's clients, registered the way an application registers them.</summary>
internal sealed class ClientSet : IAsyncDisposable
{
    private readonly ServiceProvider _services;

    public ClientSet(ConformanceEnvironment environment, ClientSettings settings)
    {
        var address = settings.Address ?? environment.Proxy;
        var services = new ServiceCollection();
        services.AddHonua(options =>
        {
            options.BaseAddress = address;
            options.GrpcBaseAddress = address;
            options.ApiKey = settings.ApiKey;
            options.BearerToken = settings.BearerToken;
            options.Timeout = settings.Timeout ?? options.Timeout;
            options.PrimaryHttpMessageHandlerFactory = settings.PrimaryHandler;
            options.UseGeoServices = true;
            options.UseWfs = true;
            options.UseProcesses = true;
            options.UseFeatureStream = true;
        });
        services.AddHonuaOData(options =>
        {
            options.BaseAddress = address;
            options.ApiKey = settings.ApiKey;
            options.BearerToken = settings.BearerToken;
            options.Timeout = settings.Timeout ?? options.Timeout;
            options.PrimaryHttpMessageHandlerFactory = settings.PrimaryHandler;
        });
        _services = services.BuildServiceProvider();
    }

    public IHonuaSourceFactory Sources => Get<IHonuaSourceFactory>();

    public HonuaFeatureServerClient FeatureServer => Get<HonuaFeatureServerClient>();

    public IHonuaOgcFeaturesClient OgcFeatures => Get<IHonuaOgcFeaturesClient>();

    public IHonuaODataClient OData => Get<IHonuaODataClient>();

    public HonuaGrpcClient Grpc => Get<HonuaGrpcClient>();

    public IHonuaWfsClient Wfs => Get<IHonuaWfsClient>();

    public IHonuaProcessesClient Processes => Get<IHonuaProcessesClient>();

    public IHonuaFeatureStreamClient FeatureStream => Get<IHonuaFeatureStreamClient>();

    public IHonuaAdminClient Admin => Get<IHonuaAdminClient>();

    /// <summary>The client that reads and edits features over the protocol.</summary>
    public object ClientFor(string protocol) => protocol switch
    {
        FeatureProtocolIds.Grpc => Grpc,
        FeatureProtocolIds.GeoServicesFeatureService => FeatureServer,
        FeatureProtocolIds.OgcFeatures => OgcFeatures,
        FeatureProtocolIds.Wfs => Wfs,
        _ => throw new ArgumentOutOfRangeException(nameof(protocol), protocol, "The protocol has no feature client.")
    };

    public LayerReader ReaderFor(string transport) => transport switch
    {
        "geoservices-rest" => new GeoServicesReader(this),
        "ogc-features" => new OgcFeaturesReader(this),
        "odata" => new ODataReader(this),
        "grpc" => new GrpcReader(this),
        _ => throw new ArgumentOutOfRangeException(nameof(transport), transport, "The transport has no layer reader.")
    };

    public ValueTask DisposeAsync() => _services.DisposeAsync();

    private T Get<T>() where T : notnull => _services.GetRequiredService<T>();
}
