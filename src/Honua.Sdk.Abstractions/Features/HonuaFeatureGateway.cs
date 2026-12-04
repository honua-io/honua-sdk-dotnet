// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Features;

/// <summary>Default <see cref="IHonuaFeatureGateway"/> routing query and attachment operations to the first registered provider advertising each capability.</summary>
public sealed class HonuaFeatureGateway : IHonuaFeatureGateway
{
    private readonly List<IHonuaFeatureQueryClient> _queryClients;
    private readonly List<IHonuaFeatureAttachmentClient> _attachmentClients;
    private readonly IHonuaFeatureQueryClient _primaryQueryClient;

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaFeatureGateway"/> class.
    /// </summary>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="queryClients"/> or <paramref name="attachmentClients"/> is <c>null</c>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when no query providers are supplied.
    /// </exception>
    public HonuaFeatureGateway(
        IEnumerable<IHonuaFeatureQueryClient> queryClients,
        IEnumerable<IHonuaFeatureAttachmentClient> attachmentClients)
    {
        ArgumentNullException.ThrowIfNull(queryClients);
        ArgumentNullException.ThrowIfNull(attachmentClients);

        _queryClients = queryClients.Where(static c => c is not IHonuaFeatureGateway).ToList();
        _attachmentClients = attachmentClients.Where(static c => c is not IHonuaFeatureGateway).ToList();

        if (_queryClients.Count == 0)
        {
            throw new ArgumentException(
                "The feature gateway requires at least one feature query provider.",
                nameof(queryClients));
        }

        _primaryQueryClient = _queryClients[0];
    }

    /// <inheritdoc />
    public string ProviderName => "gateway";

    /// <inheritdoc cref="IHonuaFeatureQueryClient.QueryCapabilities" />
    public FeatureQueryCapabilities QueryCapabilities => new()
    {
        SupportsTimeFilter = _queryClients.Any(static c => c.QueryCapabilities.SupportsTimeFilter),
        SupportsStatistics = _queryClients.Any(static c => c.QueryCapabilities.SupportsStatistics),
        SupportsGroupBy = _queryClients.Any(static c => c.QueryCapabilities.SupportsGroupBy),
        SupportsHaving = _queryClients.Any(static c => c.QueryCapabilities.SupportsHaving),
        NativeSurface = "feature gateway (capability-routed)",
    };

    /// <inheritdoc />
    public FeatureAttachmentCapabilities AttachmentCapabilities => new()
    {
        SupportsList = _attachmentClients.Any(static c => c.AttachmentCapabilities.SupportsList),
        SupportsDownload = _attachmentClients.Any(static c => c.AttachmentCapabilities.SupportsDownload),
        SupportsAdd = _attachmentClients.Any(static c => c.AttachmentCapabilities.SupportsAdd),
        SupportsUpdate = _attachmentClients.Any(static c => c.AttachmentCapabilities.SupportsUpdate),
        SupportsDelete = _attachmentClients.Any(static c => c.AttachmentCapabilities.SupportsDelete),
        NativeSurface = "feature gateway (capability-routed)",
        UnsupportedReason = _attachmentClients.Count == 0
            ? "No attachment-capable feature provider is registered. Enable the GeoServices FeatureServer client (UseGeoServices) or another attachment provider."
            : null,
    };

    /// <inheritdoc />
    public Task<FeatureQueryResult> QueryAsync(FeatureQueryRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ResolveQueryClient(request).QueryAsync(request, cancellationToken);
    }

    /// <inheritdoc />
    public IAsyncEnumerable<FeatureQueryResult> QueryPagesAsync(FeatureQueryRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ResolveQueryClient(request).QueryPagesAsync(request, cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<FeatureAttachmentInfo>> ListAttachmentsAsync(
        FeatureAttachmentListRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ResolveAttachmentClient(static c => c.SupportsList, "list")
            .ListAttachmentsAsync(request, cancellationToken);
    }

    /// <inheritdoc />
    public Task<FeatureAttachmentContent> DownloadAttachmentAsync(
        FeatureAttachmentDownloadRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ResolveAttachmentClient(static c => c.SupportsDownload, "download")
            .DownloadAttachmentAsync(request, cancellationToken);
    }

    /// <inheritdoc />
    public Task<FeatureAttachmentResult> AddAttachmentAsync(
        FeatureAttachmentAddRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ResolveAttachmentClient(static c => c.SupportsAdd, "add")
            .AddAttachmentAsync(request, cancellationToken);
    }

    /// <inheritdoc />
    public Task<FeatureAttachmentResult> UpdateAttachmentAsync(
        FeatureAttachmentUpdateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ResolveAttachmentClient(static c => c.SupportsUpdate, "update")
            .UpdateAttachmentAsync(request, cancellationToken);
    }

    /// <inheritdoc />
    public Task<FeatureAttachmentResult> DeleteAttachmentAsync(
        FeatureAttachmentDeleteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ResolveAttachmentClient(static c => c.SupportsDelete, "delete")
            .DeleteAttachmentAsync(request, cancellationToken);
    }

    private IHonuaFeatureQueryClient ResolveQueryClient(FeatureQueryRequest request)
    {
        var facets = RequiredQueryFacets.For(request);
        if (facets.None || facets.SupportedBy(_primaryQueryClient.QueryCapabilities))
        {
            return _primaryQueryClient;
        }

        foreach (var client in _queryClients)
        {
            if (facets.SupportedBy(client.QueryCapabilities))
            {
                return client;
            }
        }

        throw new NotSupportedException(
            $"No registered feature query provider supports {facets.Describe()}. " +
            "Enable the GeoServices FeatureServer client (UseGeoServices) or another provider whose " +
            "QueryCapabilities advertise the required facet.");
    }

    private readonly record struct RequiredQueryFacets
    {
        public bool TimeFilter { get; init; }

        public bool Statistics { get; init; }

        public bool GroupBy { get; init; }

        public bool Having { get; init; }

        public bool None => !TimeFilter && !Statistics && !GroupBy && !Having;

        public static RequiredQueryFacets For(FeatureQueryRequest request) => new()
        {
            TimeFilter = request.TimeFilter is not null,
            Statistics = request.OutStatistics is { Count: > 0 },
            GroupBy = request.GroupBy is { Count: > 0 },
            Having = !string.IsNullOrWhiteSpace(request.Having),
        };

        public bool SupportedBy(FeatureQueryCapabilities capabilities)
            => FilterFacetsSupportedBy(capabilities) && AggregateFacetsSupportedBy(capabilities);

        private bool FilterFacetsSupportedBy(FeatureQueryCapabilities capabilities)
            => (!TimeFilter || capabilities.SupportsTimeFilter) && (!Having || capabilities.SupportsHaving);

        private bool AggregateFacetsSupportedBy(FeatureQueryCapabilities capabilities)
            => (!Statistics || capabilities.SupportsStatistics) && (!GroupBy || capabilities.SupportsGroupBy);

        public string Describe()
        {
            (bool Required, string Name)[] facets =
            [
                (TimeFilter, "a time filter"),
                (Statistics, "statistics"),
                (GroupBy, "group-by"),
                (Having, "a grouped-statistics having clause"),
            ];
            return string.Join(" and ", facets.Where(facet => facet.Required).Select(facet => facet.Name));
        }
    }

    private IHonuaFeatureAttachmentClient ResolveAttachmentClient(
        Func<FeatureAttachmentCapabilities, bool> supports,
        string operation)
    {
        foreach (var client in _attachmentClients)
        {
            if (supports(client.AttachmentCapabilities))
            {
                return client;
            }
        }

        throw new NotSupportedException(
            $"No registered feature provider supports attachment {operation}. " +
            "Enable the GeoServices FeatureServer client (UseGeoServices) or another attachment-capable provider.");
    }
}
