// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Features;

/// <summary>Factory that constructs <see cref="IHonuaSource"/> handles backed by registered protocol clients.</summary>
public interface IHonuaSourceFactory
{
    /// <summary>Creates a feature source for a Honua service layer, preferring gRPC when registered and falling back to GeoServices FeatureServer.</summary>
    IHonuaSource Layer(string serviceId, int layerId, string? protocol = null);

    /// <summary>Creates a feature source for an OGC API Features collection.</summary>
    IHonuaSource Collection(string collectionId);

    /// <summary>Creates a feature source from an explicit <see cref="SourceDescriptor"/>.</summary>
    IHonuaSource FromDescriptor(SourceDescriptor descriptor);
}
