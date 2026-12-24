// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml.Linq;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Geometry;
using Honua.Sdk.Geometry.Vector;
using Honua.Sdk.OgcFeatures.Internal;
using Honua.Sdk.OgcFeatures.Wfs.Formats;
using Honua.Sdk.OgcFeatures.Wfs.Models;
using Honua.Sdk.OgcFeatures.Wfs.Parsing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.OgcFeatures.Wfs;

/// <summary>WFS 2.0 read, query, and WFS-T transaction client for Honua Server.</summary>
public sealed partial class HonuaWfsClient :
    IHonuaWfsTransactionClient,
    IHonuaFeatureQueryClient,
    IHonuaFeatureEditClient,
    IHonuaFeatureDescriptorClient,
    IHonuaFeatureAttachmentClient
{
    private static readonly GeoJsonFeatureCollectionHandler DefaultGeoJsonHandler = new();
    private const string UnsupportedAttachmentReason = "WFS does not expose attachment operations.";
    private static readonly FeatureEditCapabilities WfsEditCapabilities = new()
    {
        SupportsAdds = true,
        SupportsUpdates = true,
        SupportsDeletes = true,
        SupportsRollbackOnFailure = true,
        NativeSurface = "WFS-T Transaction",
    };
    private static readonly FeatureEditCapabilities UndeclaredEditCapabilities = new()
    {
        NativeSurface = "WFS-T Transaction",
        UnsupportedReason = "The WFS service does not declare the Transaction operation.",
    };
    private static readonly FeatureAttachmentCapabilities UnsupportedAttachmentCapabilities = new()
    {
        NativeSurface = "WFS attachments",
        UnsupportedReason = UnsupportedAttachmentReason
    };
    private static readonly FeatureQueryCapabilities WfsQueryCapabilities = new()
    {
        SupportsTimeFilter = false,
        SupportsStatistics = false,
        SupportsGroupBy = false,
        SupportsHaving = false,
        NativeSurface = "WFS GetFeature",
        UnsupportedReason = "WFS 2.0 GetFeature does not expose time-filter, statistics, group-by, or having facets.",
    };

    private readonly HonuaRestTransport _rest;
    private readonly long _maxResponseBytes;

    /// <summary>Initializes a new instance of the <see cref="HonuaWfsClient"/> class.</summary>
    public HonuaWfsClient(HttpClient httpClient)
        : this(httpClient, Options.Create(new HonuaWfsClientOptions()))
    {
    }

    /// <summary>Initializes the client with the size limits in <paramref name="options"/>.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaWfsClient(HttpClient httpClient, IOptions<HonuaWfsClientOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        HonuaWfsClientOptions.ValidateSizeLimits(options.Value);
        _rest = new HonuaRestTransport(httpClient, EnsureSuccess);
        _maxResponseBytes = options.Value.MaxResponseBytes;
    }

    /// <inheritdoc />
    public string ProviderName => "wfs";

    /// <inheritdoc />
    public FeatureEditCapabilities EditCapabilities => WfsEditCapabilities;

    /// <inheritdoc />
    public FeatureAttachmentCapabilities AttachmentCapabilities => UnsupportedAttachmentCapabilities;

    /// <inheritdoc />
    public FeatureQueryCapabilities QueryCapabilities => WfsQueryCapabilities;

    /// <inheritdoc />
    public async Task<WfsCapabilities> GetCapabilitiesAsync(CancellationToken cancellationToken = default)
    {
        var url = BuildWfsUrl("GetCapabilities");
        var body = await _rest.GetStringAsync(url, cancellationToken).ConfigureAwait(false);

        return OwsFailures.Reader.Interpret(body, "WFS capabilities response", () => WfsCapabilitiesParser.Parse(body));
    }

    /// <inheritdoc />
    public async Task<WfsFeatureTypeSchema> DescribeFeatureTypeAsync(string typeName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(typeName);

        var url = BuildWfsUrl("DescribeFeatureType", ("TYPENAMES", typeName));
        var body = await _rest.GetStringAsync(url, cancellationToken).ConfigureAwait(false);

        return OwsFailures.Reader.Interpret(body, "WFS DescribeFeatureType response", () => WfsDescribeFeatureTypeParser.Parse(body));
    }

    /// <inheritdoc />
    public async Task<WfsFeatureCollection> GetFeaturesAsync(GetFeaturesRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var url = BuildGetFeatureUrl(request, DefaultGeoJsonHandler.MediaType);
        using var response = await _rest.GetAsync(url, cancellationToken).ConfigureAwait(false);

        using var page = await EnsureGetFeatureSuccessAndGetStreamAsync(response, DefaultGeoJsonHandler.MediaType, cancellationToken).ConfigureAwait(false);
        using var stream = await BufferPageAsync(response, page, cancellationToken).ConfigureAwait(false);
        var result = await ReadPageAsync(DefaultGeoJsonHandler, stream, cancellationToken).ConfigureAwait(false);
        result.StartIndex = request.StartIndex ?? 0;
        result.Crs ??= StatedCrs.FromUnnamedGeoJson(request.SrsName);
        return result;
    }

    /// <inheritdoc />
    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Response ownership is transferred to ResponseOwningStream when the handler owns the response stream.")]
    public async Task<TResult> GetFeaturesAsync<TResult>(
        GetFeaturesRequest request,
        IWfsOutputFormatHandler<TResult> handler,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(handler);

        var url = BuildGetFeatureUrl(request, handler.MediaType);
        var response = await _rest.GetAsync(url, cancellationToken).ConfigureAwait(false);
        try
        {
            Stream stream = await EnsureGetFeatureSuccessAndGetStreamAsync(response, handler.MediaType, cancellationToken).ConfigureAwait(false);

            if (handler is VectorPayloadFeatureSetHandler or GeoJsonFeatureCollectionHandler)
            {
                await using var page = stream.ConfigureAwait(false);
                stream = await BufferPageAsync(response, stream, cancellationToken).ConfigureAwait(false);
            }

            if (handler.OwnsResponseStream)
            {
                stream = new ResponseOwningStream(stream, response);
            }

            var result = stream is MemoryStream buffered && handler is VectorPayloadFeatureSetHandler or GeoJsonFeatureCollectionHandler
                ? await ReadPageAsync(handler, buffered, cancellationToken).ConfigureAwait(false)
                : await handler.ReadAsync(stream, cancellationToken).ConfigureAwait(false);

            if (!handler.OwnsResponseStream)
            {
                await stream.DisposeAsync().ConfigureAwait(false);
                response.Dispose();
            }

            return result;
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public Task<VectorPayloadFeatureSet> GetFeaturesVectorAsync(
        GetFeaturesRequest request,
        VectorPayloadFormat format = VectorPayloadFormat.GeoJson,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return GetFeaturesAsync(request, new VectorPayloadFeatureSetHandler(format) { StartIndex = request.StartIndex }, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<long?> GetFeatureCountAsync(string typeName, string? filter = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(typeName);

        var parameters = new List<(string, string)>
        {
            ("TYPENAMES", typeName),
            ("RESULTTYPE", "hits"),
        };

        if (!string.IsNullOrEmpty(filter))
        {
            parameters.Add(("FILTER", filter));
        }

        var url = BuildWfsUrl("GetFeature", parameters.ToArray());
        var body = await _rest.GetStringAsync(url, cancellationToken).ConfigureAwait(false);

        var root = OwsFailures.Reader.Interpret(
            body, "WFS feature count response", () => OgcClassicClientHelpers.ParseXmlRoot(body, "WFS GetFeature"));
        return ReadNumberMatched(root);
    }

    /// <inheritdoc />
    public IAsyncEnumerable<WfsFeature> GetFeaturesAsyncEnumerable(
        GetFeaturesRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.MaxPages.HasValue)
        {
            throw new ArgumentException(
                "A stream of features cannot report that it stopped early. Use GetFeaturePagesAsync with MaxPages.",
                nameof(request));
        }

        return ReadFeaturesAsync(request, cancellationToken);
    }

    private async IAsyncEnumerable<WfsFeature> ReadFeaturesAsync(
        GetFeaturesRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var page in GetFeaturePagesAsync(request, cancellationToken).ConfigureAwait(false))
        {
            foreach (var feature in page.Features)
            {
                yield return feature;
            }
        }
    }

    /// <summary>Reads every page of matching features, up to <see cref="GetFeaturesRequest.MaxPages"/>.</summary>
    public IAsyncEnumerable<WfsFeatureCollection> GetFeaturePagesAsync(
        GetFeaturesRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ReadFeaturePagesAsync(request, cancellationToken);
    }

    private async IAsyncEnumerable<WfsFeatureCollection> ReadFeaturePagesAsync(
        GetFeaturesRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        HashSet<string> returnedIds = new(StringComparer.Ordinal);
        var pages = LinkPager.ReadPagesAsync<WfsFeatureCollection, GetFeaturesRequest>(
            request with { StartIndex = request.StartIndex ?? 0 }, ReadPageAsync, request.MaxPages, cancellationToken);
        await foreach (var page in pages.ConfigureAwait(false))
        {
            yield return page;
        }

        async Task<LinkedPage<WfsFeatureCollection, GetFeaturesRequest>> ReadPageAsync(
            GetFeaturesRequest pageRequest, CancellationToken token)
        {
            var page = await GetFeaturesAsync(pageRequest, token).ConfigureAwait(false);
            EnsureServerAdvanced(page, returnedIds);
            return new(page, page.Features.Count, NextPageRequest(pageRequest, page));
        }
    }

    private static Func<GetFeaturesRequest>? NextPageRequest(GetFeaturesRequest request, WfsFeatureCollection page)
    {
        var nextIndex = checked((request.StartIndex ?? 0) + page.Features.Count);
        var isLast = page.NumberMatched is { } matched ? nextIndex >= matched : page.Features.Count == 0;
        return isLast ? null : () => request with { StartIndex = nextIndex };
    }

    private static void EnsureServerAdvanced(WfsFeatureCollection page, HashSet<string> returnedIds)
    {
        var newFeatureCount = page.Features.Count(feature => string.IsNullOrWhiteSpace(feature.Id) || returnedIds.Add(feature.Id));
        if (page.Features.Count > 0 && newFeatureCount == 0)
        {
            throw OwsFailures.Reader.Invalid(
                "The server returned a page that contains only features it already returned, so it ignores STARTINDEX. The result is incomplete.");
        }
    }

    private static string BuildWfsUrl(string requestType, params (string Key, string Value)[] extra)
    {
        var sb = new StringBuilder("/wfs?SERVICE=WFS&VERSION=2.0.0&REQUEST=");
        sb.Append(Uri.EscapeDataString(requestType));

        foreach (var (key, value) in extra)
        {
            sb.Append('&');
            sb.Append(Uri.EscapeDataString(key));
            sb.Append('=');
            sb.Append(Uri.EscapeDataString(value));
        }

        return sb.ToString();
    }

    private static string BuildGetFeatureUrl(GetFeaturesRequest request, string mediaType)
    {
        var parameters = new List<(string, string)>
        {
            ("TYPENAMES", request.TypeNames),
            ("OUTPUTFORMAT", mediaType),
        };

        if (request.Count.HasValue)
            parameters.Add(("COUNT", request.Count.Value.ToString(CultureInfo.InvariantCulture)));

        if (request.StartIndex.HasValue)
            parameters.Add(("STARTINDEX", request.StartIndex.Value.ToString(CultureInfo.InvariantCulture)));

        if (!string.IsNullOrEmpty(request.SortBy))
            parameters.Add(("SORTBY", request.SortBy));

        if (!string.IsNullOrEmpty(request.Filter))
            parameters.Add(("FILTER", request.Filter));

        if (request.Bbox is not null)
            parameters.Add(("BBOX", request.Bbox.ToQueryValue()));

        if (!string.IsNullOrEmpty(request.ResourceId))
            parameters.Add(("RESOURCEID", request.ResourceId));

        if (!string.IsNullOrEmpty(request.PropertyName))
            parameters.Add(("PROPERTYNAME", request.PropertyName));

        if (CrsRequestText.ToOgcUri(request.SrsName) is { } srsName)
            parameters.Add(("SRSNAME", srsName));

        return BuildWfsUrl("GetFeature", parameters.ToArray());
    }

    private static long? ReadNumberMatched(XElement root)
    {
        var attr = root.Attribute("numberMatched")?.Value;
        if (attr is null || string.Equals(attr, "unknown", StringComparison.OrdinalIgnoreCase))
            return null;

        return long.TryParse(attr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count)
            ? count
            : null;
    }
}
