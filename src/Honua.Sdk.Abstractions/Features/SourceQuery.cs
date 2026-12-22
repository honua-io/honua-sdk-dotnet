// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Features;

/// <summary>Source-oriented feature query shape that maps to <see cref="FeatureQueryRequest"/>.</summary>
public sealed record SourceQuery : FeatureQueryBase
{
    /// <summary>Logical filter expression in the language specified by <see cref="FeatureQueryBase.FilterLanguage"/>.</summary>
    public string? Where { get; init; }

    internal FeatureQueryRequest ToFeatureQueryRequest(FeatureSource source)
        => new(this, source);
}
