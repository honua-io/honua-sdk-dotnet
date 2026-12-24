// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Processes;

/// <summary>Execution wait, polling, response-mode, and idempotency settings for fluent geoprocessing calls.</summary>
public sealed record HonuaGeoprocessingExecutionOptions
{
    /// <summary>Elapsed wait timeout for job completion.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Optional polling interval between status requests.</summary>
    public TimeSpan? PollingInterval { get; init; }

    /// <summary>Optional Idempotency-Key HTTP header value.</summary>
    public string? IdempotencyKey { get; init; }

    /// <summary>OGC response mode: <c>document</c>, or <c>raw</c>, which returns a binary result base64-encoded in the <c>output</c> member.</summary>
    public string ResponseMode { get; init; } = "document";
}

/// <summary>Typed options for fluent vector buffer operations.</summary>
public sealed record HonuaBufferOptions
{
    /// <summary>Buffer distance in <see cref="Unit"/>; required unless the call takes the distance itself.</summary>
    public double? Distance { get; init; }

    /// <summary>Distance unit name; defaults to <c>meters</c>.</summary>
    public string Unit { get; init; } = "meters";

    /// <summary>Whether to dissolve overlapping output buffers.</summary>
    public bool Dissolve { get; init; }

    /// <summary>Optional attribute fields to group dissolved outputs by.</summary>
    public IReadOnlyList<string>? GroupByFields { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for fluent vector dissolve operations.</summary>
public sealed record HonuaDissolveOptions
{
    /// <summary>Distance unit name; defaults to <c>meters</c>.</summary>
    public string Unit { get; init; } = "meters";

    /// <summary>Optional attribute fields to group dissolved features by.</summary>
    public IReadOnlyList<string>? GroupByFields { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed request for binary vector overlay operations with optional execution settings.</summary>
public sealed record HonuaOverlayRequest
{
    /// <summary>Secondary overlay, clip, or erase layer reference.</summary>
    public required HonuaLayerReference Overlay { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed request for catalog layer persistence (<c>sink.honua-layer</c>) with optional execution settings.</summary>
public sealed record HonuaPersistLayerRequest
{
    /// <summary>Source layer reference to persist.</summary>
    public required HonuaLayerReference Source { get; init; }

    /// <summary>Governed catalog destination.</summary>
    public required HonuaLayerDestination Destination { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}
