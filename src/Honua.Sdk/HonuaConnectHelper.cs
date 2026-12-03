// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Studio.Capabilities;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk;

internal static class HonuaConnectHelper
{
    private static readonly string[] ServicePathMarkers =
    [
        "/rest/services/",
        "/rest/services",
        "/ogc/features/",
        "/ogc/features",
        "/ogc/",
        "/api/v1/",
        "/sharing/rest/",
        "/sharing/rest",
        "/wfs/",
        "/wfs",
        "/wms/",
        "/wms",
        "/wmts/",
        "/wmts",
        "/wcs/",
        "/wcs",
        "/stac/",
        "/stac",
        "/odata/",
        "/odata",
    ];

    internal static Uri NormalizeServerBaseAddress(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (!address.IsAbsoluteUri ||
            (!string.Equals(address.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
             !string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
        {
            throw new HonuaConfigurationException(
                $"Honua server address '{address}' must be an absolute HTTP or HTTPS URI.");
        }

        var path = address.AbsolutePath;
        var cutIndex = FindServiceMarkerIndex(path);
        var rootPath = cutIndex >= 0 ? path[..cutIndex] : path.TrimEnd('/');
        var builder = new UriBuilder(address)
        {
            Path = string.IsNullOrEmpty(rootPath) ? "/" : rootPath + "/",
            Query = string.Empty,
            Fragment = string.Empty,
        };
        return builder.Uri;
    }

    internal static async Task ProbeServerAsync(
        HonuaClient client,
        IServiceProvider serviceProvider,
        CancellationToken cancellationToken)
    {
        if (await TryProbeCapabilityManifestAsync(serviceProvider, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        if (await TryProbeAdminCapabilitiesAsync(client, serviceProvider, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        if (serviceProvider.GetService<Honua.Sdk.OgcFeatures.IHonuaOgcFeaturesClient>() is not null)
        {
            _ = await client.OgcFeatures.GetLandingPageAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        throw new HonuaConfigurationException(
            "No discovery-capable Honua client is enabled to probe server connectivity.");
    }

    private static async Task<bool> TryProbeCapabilityManifestAsync(
        IServiceProvider serviceProvider,
        CancellationToken cancellationToken)
    {
        var manifestClient = serviceProvider.GetService<IHonuaCapabilityManifestClient>();
        if (manifestClient is null)
        {
            return false;
        }

        try
        {
            _ = await manifestClient.GetManifestAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (HonuaException ex) when (ex.HttpStatus == 404)
        {
            return false;
        }
    }

    private static async Task<bool> TryProbeAdminCapabilitiesAsync(
        HonuaClient client,
        IServiceProvider serviceProvider,
        CancellationToken cancellationToken)
    {
        if (serviceProvider.GetService<Honua.Sdk.Admin.IHonuaAdminClient>() is null)
        {
            return false;
        }

        try
        {
            _ = await client.Admin.GetCapabilitiesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (HonuaException ex) when (ex.HttpStatus == 404)
        {
            return false;
        }
    }

    private static int FindServiceMarkerIndex(string path)
    {
        var best = -1;
        foreach (var marker in ServicePathMarkers)
        {
            var idx = path.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
            {
                continue;
            }

            if (marker[^1] != '/' && idx + marker.Length < path.Length)
            {
                continue;
            }

            if (best < 0 || idx < best)
            {
                best = idx;
            }
        }

        return best;
    }
}
