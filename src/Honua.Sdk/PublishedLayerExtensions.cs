// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk;

/// <summary>Opens published layers using the address returned by the admin client.</summary>
public static class PublishedLayerExtensions
{
    /// <summary>Opens a published layer by service name and zero-based service layer index.</summary>
    public static IHonuaSource Layer(this IHonuaClient client, PublishedLayerSummary layer, string? protocol = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        return client.Sources.Layer(layer, protocol);
    }

    /// <summary>Creates a source from the published service address, requiring a resolved service layer index.</summary>
    public static IHonuaSource Layer(this IHonuaSourceFactory sources, PublishedLayerSummary layer, string? protocol = null)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(layer);
        if (string.IsNullOrWhiteSpace(layer.ServiceName) || layer.ServiceLayerIndex is null or < 0)
        {
            throw new ArgumentException(
                "Resolve ServiceName and ServiceLayerIndex from service metadata before opening this layer. " +
                "StorageLayerId is reserved for admin routes.", nameof(layer));
        }

        return sources.Layer(layer.ServiceName, layer.ServiceLayerIndex.Value, protocol);
    }
}
