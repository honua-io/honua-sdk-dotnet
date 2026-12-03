using System.Net;
using System.Text;
using Honua.Sdk.Admin;
using Honua.Sdk.AI.Mcp;
using Honua.Sdk.Catalogs.Stac;
using Honua.Sdk.Cog;
using Honua.Sdk.Cog.PmTiles;
using Honua.Sdk.Cog.Zarr;
using Honua.Sdk.Coverages.Terrain;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.MapServer;
using Honua.Sdk.GeoServices.Printing;
using Honua.Sdk.GeoServices.StaticMap;
using Honua.Sdk.GeoServices.VectorTileServer;
using Honua.Sdk.GeoServices.VersionManagement;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Temporal;
using Honua.Sdk.OgcFeatures.Wms;
using Honua.Sdk.OgcFeatures.Wmts;
using Honua.Sdk.Processes;
using Microsoft.Extensions.DependencyInjection;

var baseAddress = new Uri("https://honua.example.test/");

var services = new ServiceCollection();
services.AddHonuaAdmin(baseAddress, o => ConfigureSmoke(o));
services.AddHonuaOgcFeatures(baseAddress, o => ConfigureSmoke(o));
services.AddHonuaFeatureServer(baseAddress, o => ConfigureSmoke(o));
services.AddHonuaMapServer(baseAddress, o => ConfigureSmoke(o));
services.AddHonuaVectorTileServer(baseAddress, o => ConfigureSmoke(o));
services.AddHonuaVersionManagement(baseAddress, o => ConfigureSmoke(o));
services.AddHonuaStaticMap(baseAddress);
services.AddHonuaPrinting(baseAddress);
services.AddHonuaCog(baseAddress, o => ConfigureSmoke(o));
services.AddHonuaZarr(baseAddress, o => ConfigureSmoke(o));
services.AddHonuaPmTiles(baseAddress, o => ConfigureSmoke(o));
services.AddHonuaTerrain(baseAddress, o => ConfigureSmoke(o));
services.AddHonuaStac(baseAddress, o => ConfigureSmoke(o));
services.AddHonuaProcesses(baseAddress, o => ConfigureSmoke(o));
services.AddHonuaTemporal(baseAddress, o => ConfigureSmoke(o));
services.AddHonuaWms(baseAddress, o => ConfigureSmoke(o));
services.AddHonuaWmts(baseAddress, o => ConfigureSmoke(o));
services.AddHonuaMcpClient(baseAddress, o => ConfigureSmoke(o));

await using var provider = services.BuildServiceProvider();

var admin = provider.GetRequiredService<IHonuaAdminClient>();
var ogc = provider.GetRequiredService<IHonuaOgcFeaturesClient>();
var processes = provider.GetRequiredService<IHonuaProcessesClient>();
_ = provider.GetRequiredService<IHonuaFeatureServerClient>();
_ = provider.GetRequiredService<IHonuaMapServerClient>();
_ = provider.GetRequiredService<IHonuaVectorTileServerClient>();
_ = provider.GetRequiredService<IHonuaVersionManagementClient>();
_ = provider.GetRequiredService<IHonuaStaticMapClient>();
_ = provider.GetRequiredService<IHonuaPrintingClient>();
_ = provider.GetRequiredService<IHonuaCogClient>();
_ = provider.GetRequiredService<IHonuaZarrClient>();
_ = provider.GetRequiredService<IHonuaPmTilesClient>();
_ = provider.GetRequiredService<IHonuaTerrainClient>();
_ = provider.GetRequiredService<IHonuaStacClient>();
_ = provider.GetRequiredService<IHonuaTemporalClient>();
_ = provider.GetRequiredService<IHonuaWmsClient>();
_ = provider.GetRequiredService<IHonuaWmtsClient>();
_ = provider.GetRequiredService<IHonuaMcpClient>();

var landing = await ogc.GetLandingPageAsync();
var processLanding = await processes.GetLandingPageAsync();
var servicesResponse = await admin.ListServicesAsync();

var printRequest = PrintMapRequest
    .ForExtent(new PrintMapExtent
    {
        Xmin = -158.3,
        Ymin = 21.2,
        Xmax = -157.6,
        Ymax = 21.7,
        SpatialReference = new PrintSpatialReference { Wkid = 4326 },
    })
    .WithSize(800, 600, dpi: 96);

if (string.IsNullOrEmpty(landing.Title) ||
    processLanding.Links.Count == 0 ||
    servicesResponse.Count != 1 ||
    printRequest.Map?.ExportOptions?.OutputSize is not [800, 600])
{
    await Console.Error.WriteLineAsync("NativeAOT smoke verification failed.");
    return 1;
}

await Console.Out.WriteLineAsync($"NativeAOT smoke passed: ogc='{landing.Title}', processes={processLanding.Links.Count}, services={servicesResponse.Count}");
return 0;

static void ConfigureSmoke(Honua.Sdk.Abstractions.HonuaClientOptionsBase options)
{
    options.EnableRetry = false;
    options.PrimaryHttpMessageHandlerFactory = static () => new SmokeHttpHandler();
}

internal sealed class SmokeHttpHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        => Task.FromResult(CreateResponse(request));

    private static HttpResponseMessage CreateResponse(HttpRequestMessage request)
    {
        var path = request.RequestUri?.AbsolutePath ?? string.Empty;
        var json = path switch
        {
            var p when p.Contains("/admin/services", StringComparison.OrdinalIgnoreCase) =>
                """{"success":true,"data":{"items":[{"serviceName":"parcels","description":"Parcels","enabledProtocols":["GeoServices"]}],"page":1,"pageSize":50,"total":1}}""",
            var p when p.Contains("/processes", StringComparison.OrdinalIgnoreCase) =>
                """{"title":"Honua Processes","links":[{"href":"https://honua.example.test/ogc/processes","rel":"self"}]}""",
            _ =>
                """{"title":"Honua OGC Features","links":[{"href":"https://honua.example.test/ogc/features","rel":"self"}]}""",
        };

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }
}
