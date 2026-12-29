// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Processes.Enrichment;

/// <summary>AOT-safe client contract for Honua data enrichment discovery and execution endpoints.</summary>
public interface IHonuaEnrichmentClient
{
    /// <summary>Lists operator-curated enrichment catalog datasets (<c>GET /api/enrich/catalog</c>).</summary>
    Task<EnrichmentCatalogResponse> ListCatalogAsync(CancellationToken cancellationToken = default);

    /// <summary>Lists managed enrichment datasets visible to the caller (<c>GET /api/enrich/datasets</c>).</summary>
    Task<EnrichmentDatasetsResponse> ListDatasetsAsync(CancellationToken cancellationToken = default);

    /// <summary>Retrieves metadata for a single managed enrichment dataset (<c>GET /api/enrich/datasets/{id}</c>).</summary>
    Task<EnrichmentDatasetMetadata> GetDatasetAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>Enriches a source layer with attributes from a registered enrichment dataset (<c>POST /api/enrich</c>).</summary>
    Task<EnrichmentResult> EnrichAsync(EnrichmentRequest request, CancellationToken cancellationToken = default);
}
