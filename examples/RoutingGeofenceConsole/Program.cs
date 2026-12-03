using Honua.Sdk.Abstractions.Routing;
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Microsoft.Extensions.DependencyInjection;
using RoutingGeofenceConsole;

var options = RoutingGeofenceOptions.FromEnvironment();
if (options.UseServer && HasCredentials(options.ApiKey, options.BearerToken) && RequiresHttpsForAuthentication(options.ServerUri))
{
    Console.Error.WriteLine("Authenticated routing requests require HTTPS, except loopback HTTP for local development.");
    return 2;
}

using var owner = options.UseServer ? CreateServerRoutingClient(options) : null;
var client = owner?.Client ?? new SimulatedRoutingClient();

try
{
    var summary = await RoutingGeofenceDemo.RunAsync(
        Console.Out,
        client,
        options.UseServer ? "server" : "simulated",
        options.ServiceId,
        options.RouteLayerName);
    return summary.GeofenceTransitions.Count >= 4 ? 0 : 1;
}
catch (HonuaFeatureServerException ex)
{
    Console.Error.WriteLine($"Routing request failed: {(int)ex.StatusCode} {ex.Message}");
    return 3;
}

static ServerRoutingClientOwner CreateServerRoutingClient(RoutingGeofenceOptions options)
{
    var services = new ServiceCollection();
    services.AddHonuaRouting(clientOptions =>
    {
        clientOptions.BaseAddress = options.ServerUri;
        clientOptions.ApiKey = options.ApiKey;
        clientOptions.BearerToken = options.BearerToken;
        clientOptions.RoutingServiceId = options.ServiceId;
        clientOptions.RoutingRouteLayerName = options.RouteLayerName;
    });

    var provider = services.BuildServiceProvider();
    return new ServerRoutingClientOwner(provider.GetRequiredService<IHonuaRoutingClient>(), provider);
}

static bool HasCredentials(string? apiKey, string? bearerToken) =>
    !string.IsNullOrWhiteSpace(apiKey) || !string.IsNullOrWhiteSpace(bearerToken);

static bool RequiresHttpsForAuthentication(Uri uri)
{
    if (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
    {
        return false;
    }

    return !string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
        (!uri.IsLoopback && !string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase));
}

internal sealed record ServerRoutingClientOwner(IHonuaRoutingClient Client, ServiceProvider Provider) : IDisposable
{
    public void Dispose() => Provider.Dispose();
}
