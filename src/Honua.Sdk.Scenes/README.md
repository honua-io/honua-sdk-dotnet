# Honua.Sdk.Scenes

> Requires .NET 11 (`net11.0`) — all Honua .NET SDK packages target `net11.0` only to match the pinned toolchain in `global.json`.

REST client for Honua 3D scene discovery: list scenes, fetch scene metadata,
and resolve render-ready endpoint URLs (3D Tiles, terrain, I3S, elevation
profile) for renderers such as CesiumJS or the `<honua-scene>` web component.

Part of the [Honua .NET SDK](https://github.com/honua-io/honua-sdk-dotnet) — see the
repo README for the full package catalog, browser/WASM support, authentication, and
release policy.

## Install

Stable releases are on [nuget.org](https://www.nuget.org/packages/Honua.Sdk.Scenes/) and install anonymously. An unversioned add resolves to the newest stable release (the current SDK version is in the [repo README](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/README.md#status)). Prereleases stay on the authenticated GitHub Packages feed; see [INSTALL.md](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/INSTALL.md).

```bash
dotnet add package Honua.Sdk.Scenes
```

## Quick usage

```csharp
using Honua.Sdk.Scenes;
using Honua.Sdk.Scenes.Extensions;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddHonuaScenes(o => o.BaseAddress = new Uri("https://your-honua-server"));
var provider = services.BuildServiceProvider();

var client = provider.GetRequiredService<HonuaSceneClient>();

var scenes = await client.ListSceneCatalogAsync(
    new HonuaSceneCatalogListRequest
    {
        ServingFormat = HonuaSceneServingFormats.ThreeDTiles,
    },
    cancellationToken);

var resolution = await client.ResolveSceneCatalogAsync(scenes[0].Id, cancellationToken: cancellationToken);
var endpoint = resolution.SelectEndpoint(
    HonuaSceneEndpointFormats.ThreeDTiles,
    HonuaSceneEndpointFormats.Copc);

if (endpoint is { RequiresAuthentication: true })
{
    // Opaque, non-serializable host session bound to the server's exact origin/path scopes.
    using var session = await client.OpenAssetSessionAsync(resolution, endpoint, cancellationToken: cancellationToken);
    using var assetHttp = new HttpClient(session.CreateMessageHandler());
    using var tileset = await assetHttp.GetAsync(endpoint.Url, cancellationToken);
}
```

## Documentation

- [Quickstart](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/quickstart.md)
- [Authentication](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/authentication.md)
- [Troubleshooting](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/troubleshooting.md)
- [Scenes](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/scenes.md)

## License

[Apache 2.0](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/LICENSE)
