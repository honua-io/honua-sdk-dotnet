// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.UtilityNetworks;

/// <summary>Provider-neutral contract-only utility-network trace interface; no built-in Honua Server transport client is shipped yet.</summary>
public interface IHonuaUtilityNetworkTraceClient
{
    /// <summary>Stable provider name for diagnostics and adapter selection.</summary>
    string ProviderName { get; }

    /// <summary>Provider capabilities for utility-network trace operations.</summary>
    UtilityNetworkTraceCapabilities TraceCapabilities { get; }

    /// <summary>
    /// Lists named trace configurations advertised by the provider.
    /// </summary>
    Task<IReadOnlyList<UtilityNetworkNamedTraceConfiguration>> GetTraceConfigurationsAsync(
        UtilityNetworkTraceConfigurationQuery request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Traces all elements connected to the request's starting points.
    /// </summary>
    Task<UtilityNetworkTraceResult> TraceConnectedAsync(
        UtilityNetworkTraceRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Traces upstream from the request's starting points.
    /// </summary>
    Task<UtilityNetworkTraceResult> TraceUpstreamAsync(
        UtilityNetworkTraceRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Traces downstream from the request's starting points.
    /// </summary>
    Task<UtilityNetworkTraceResult> TraceDownstreamAsync(
        UtilityNetworkTraceRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Traces the subnetwork reachable from the request's starting points.
    /// </summary>
    Task<UtilityNetworkTraceResult> TraceSubnetworkAsync(
        UtilityNetworkTraceRequest request,
        CancellationToken cancellationToken = default);
}
