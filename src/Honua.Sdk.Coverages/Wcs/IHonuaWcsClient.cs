// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Coverages.Wcs.Models;

namespace Honua.Sdk.Coverages.Wcs;

/// <summary>Client interface for the Honua OGC WCS 2.0.1 KVP surface.</summary>
public interface IHonuaWcsClient
{
    /// <summary>Executes a WCS 2.0 <c>GetCapabilities</c> request.</summary>
    Task<WcsCapabilities> GetCapabilitiesAsync(
        string? serviceId = null,
        WcsCapabilitiesRequest? request = null,
        CancellationToken cancellationToken = default);

    /// <summary>Executes a WCS 2.0 <c>DescribeCoverage</c> request for a single coverage.</summary>
    Task<WcsCoverageDescription> DescribeCoverageAsync(
        string coverageId,
        string? serviceId = null,
        CancellationToken cancellationToken = default);

    /// <summary>Executes a WCS 2.0 <c>DescribeCoverage</c> request for one or more coverages.</summary>
    Task<IReadOnlyList<WcsCoverageDescription>> DescribeCoverageAsync(
        IReadOnlyList<string> coverageIds,
        string? serviceId = null,
        CancellationToken cancellationToken = default);

    /// <summary>Executes a WCS 2.0 <c>GetCoverage</c> request returning a streaming coverage response.</summary>
    Task<WcsCoverageResponse> GetCoverageAsync(
        WcsGetCoverageRequest request,
        CancellationToken cancellationToken = default);
}
