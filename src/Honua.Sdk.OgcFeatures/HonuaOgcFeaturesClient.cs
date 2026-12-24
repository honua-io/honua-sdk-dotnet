// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.OgcFeatures;

/// <summary>HTTP client implementation for the Honua OGC API Features read, query, and edit API.</summary>
public sealed partial class HonuaOgcFeaturesClient :
    IHonuaOgcFeaturesClient,
    IHonuaOgcFeaturesEditClient,
    IHonuaOgcFeaturesPatchClient,
    IHonuaFeatureQueryClient,
    IHonuaFeatureEditClient,
    IHonuaFeatureDescriptorClient,
    IHonuaFeatureAttachmentClient
{
    private const string BasePath = "ogc/features";
    private const string RollbackUnsupportedReason =
        "OGC API Features create, update, and delete endpoints do not support rollback-on-failure edit batches.";
    private const string UnsupportedAttachmentReason =
        "OGC API Features does not define provider-neutral attachment operations in this SDK.";

    private static readonly FeatureEditCapabilities OgcEditCapabilities = new()
    {
        SupportsAdds = true,
        SupportsUpdates = true,
        SupportsDeletes = true,
        NativeSurface = "OGC API Features create/merge-patch/delete"
    };

    private static readonly FeatureEditCapabilities UndeclaredEditCapabilities = new()
    {
        NativeSurface = "OGC API Features create/merge-patch/delete",
        UnsupportedReason = "The service does not declare the OGC API Features create, replace and delete conformance class.",
    };

    private static readonly FeatureAttachmentCapabilities OgcAttachmentCapabilities = new()
    {
        NativeSurface = "OGC API Features attachments",
        UnsupportedReason = UnsupportedAttachmentReason
    };

    private static readonly FeatureQueryCapabilities OgcQueryCapabilities = new()
    {
        SupportsTimeFilter = true,
        SupportsStatistics = false,
        SupportsGroupBy = false,
        SupportsHaving = false,
        NativeSurface = "OGC API Features items query",
        UnsupportedReason = "OGC API Features does not expose server-side statistics, group-by, or having facets.",
    };

    private readonly HttpClient _http;

    /// <summary>Initializes a new instance of the OGC API Features client with the given HTTP client.</summary>
    public HonuaOgcFeaturesClient(HttpClient httpClient)
        : this(httpClient, Options.Create(new HonuaOgcFeaturesClientOptions()))
    {
    }

    /// <summary>Initializes the client with the size limits in <paramref name="options"/>.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaOgcFeaturesClient(HttpClient httpClient, IOptions<HonuaOgcFeaturesClientOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        HonuaOgcFeaturesClientOptions.ValidateSizeLimits(options.Value);
        _http = httpClient;
        MaxResponseBytes = options.Value.MaxResponseBytes;
    }

    /// <summary>Largest answer to a read, such as a page of features, that the client keeps in memory, in bytes.</summary>
    public long MaxResponseBytes { get; }

    /// <summary>Gets the provider identifier for this OGC API Features client.</summary>
    public string ProviderName => "ogc-features";

    /// <summary>Gets the provider-level edit capabilities.</summary>
    public FeatureEditCapabilities EditCapabilities => OgcEditCapabilities;

    /// <summary>Gets the provider-level attachment capabilities.</summary>
    public FeatureAttachmentCapabilities AttachmentCapabilities => OgcAttachmentCapabilities;

    /// <summary>Gets the provider-level query capabilities.</summary>
    public FeatureQueryCapabilities QueryCapabilities => OgcQueryCapabilities;

    /// <summary>Throws because OGC API Features does not define provider-neutral attachment listing.</summary>
    public Task<IReadOnlyList<FeatureAttachmentInfo>> ListAttachmentsAsync(
        FeatureAttachmentListRequest request,
        CancellationToken cancellationToken = default)
        => ThrowUnsupportedAttachmentAsync<IReadOnlyList<FeatureAttachmentInfo>>(request, cancellationToken);

    /// <summary>Throws because OGC API Features does not define provider-neutral attachment downloads.</summary>
    public Task<FeatureAttachmentContent> DownloadAttachmentAsync(
        FeatureAttachmentDownloadRequest request,
        CancellationToken cancellationToken = default)
        => ThrowUnsupportedAttachmentAsync<FeatureAttachmentContent>(request, cancellationToken);

    /// <summary>Throws because OGC API Features does not define provider-neutral attachment uploads.</summary>
    public Task<FeatureAttachmentResult> AddAttachmentAsync(
        FeatureAttachmentAddRequest request,
        CancellationToken cancellationToken = default)
        => ThrowUnsupportedAttachmentAsync<FeatureAttachmentResult>(request, cancellationToken);

    /// <summary>Throws because OGC API Features does not define provider-neutral attachment updates.</summary>
    public Task<FeatureAttachmentResult> UpdateAttachmentAsync(
        FeatureAttachmentUpdateRequest request,
        CancellationToken cancellationToken = default)
        => ThrowUnsupportedAttachmentAsync<FeatureAttachmentResult>(request, cancellationToken);

    /// <summary>Throws because OGC API Features does not define provider-neutral attachment deletion.</summary>
    public Task<FeatureAttachmentResult> DeleteAttachmentAsync(
        FeatureAttachmentDeleteRequest request,
        CancellationToken cancellationToken = default)
        => ThrowUnsupportedAttachmentAsync<FeatureAttachmentResult>(request, cancellationToken);

    private static Task<TResult> ThrowUnsupportedAttachmentAsync<TResult>(object request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        throw new NotSupportedException(UnsupportedAttachmentReason);
    }
}
