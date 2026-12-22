// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Honua.Sdk.Abstractions.Features;

/// <summary>
/// Default <see cref="IHonuaSource"/> implementation over existing query and edit clients.
/// </summary>
public sealed class HonuaSource : IHonuaSource
{
    private readonly IHonuaFeatureQueryClient _queryClient;
    private readonly IHonuaFeatureEditClient? _editClient;
    private readonly IHonuaFeatureDescriptorClient? _descriptorClient;
    private readonly object? _nativeClient;

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaSource"/> class.
    /// </summary>
    public HonuaSource(
        SourceDescriptor descriptor,
        IHonuaFeatureQueryClient queryClient,
        IHonuaFeatureEditClient? editClient = null,
        object? nativeClient = null)
        : this(descriptor, queryClient, editClient, nativeClient, descriptorClient: null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaSource"/> class.
    /// </summary>
    public HonuaSource(
        SourceDescriptor descriptor,
        IHonuaFeatureQueryClient queryClient,
        IHonuaFeatureEditClient? editClient,
        object? nativeClient,
        IHonuaFeatureDescriptorClient? descriptorClient)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(queryClient);

        Descriptor = descriptor;
        _queryClient = queryClient;
        _editClient = editClient;
        _nativeClient = nativeClient ?? queryClient;
        _descriptorClient =
            descriptorClient ??
            queryClient as IHonuaFeatureDescriptorClient ??
            nativeClient as IHonuaFeatureDescriptorClient;
        Capabilities = BuildCapabilities(descriptor, queryClient, editClient);
    }

    /// <inheritdoc />
    public SourceDescriptor Descriptor { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> Capabilities { get; }

    /// <inheritdoc />
    public Task<SourceDescriptor> GetDescriptorAsync(CancellationToken cancellationToken = default)
    {
        if (_descriptorClient is null || !SupportsDescriptorProtocol(Descriptor, _descriptorClient))
        {
            return Task.FromResult(Descriptor);
        }

        return _descriptorClient.GetDescriptorAsync(Descriptor, cancellationToken);
    }

    /// <inheritdoc />
    public Task<FeatureQueryResult> QueryAsync(SourceQuery? query = null, CancellationToken cancellationToken = default)
    {
        EnsureCapability(FeatureCapabilities.Query);
        var request = BuildQueryRequest(query);
        return request.Limit is int limit
            ? QueryBoundedAsync(request, limit, cancellationToken)
            : _queryClient.QueryAsync(request, cancellationToken);
    }

    private async Task<FeatureQueryResult> QueryBoundedAsync(
        FeatureQueryRequest request, int limit, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (limit <= 0)
        {
            return new FeatureQueryResult { ProviderName = _queryClient.ProviderName };
        }

        var page = await _queryClient.QueryAsync(request, cancellationToken).ConfigureAwait(false);
        return TrimPage(page, limit);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<FeatureQueryResult> QueryPagesAsync(
        SourceQuery? query = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        EnsureCapability(FeatureCapabilities.Stream);

        await foreach (var page in ReadPagesAsync(BuildQueryRequest(query), cancellationToken).ConfigureAwait(false))
        {
            yield return page;
        }
    }

    private async IAsyncEnumerable<FeatureQueryResult> ReadPagesAsync(
        FeatureQueryRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var remaining = request.Limit;
        if (remaining is <= 0)
        {
            yield break;
        }

        await foreach (var page in _queryClient.QueryPagesAsync(request, cancellationToken).ConfigureAwait(false))
        {
            yield return remaining is int budget ? TrimPage(page, budget) : page;
            remaining -= Math.Max(page.Features.Count, page.ObjectIds.Count);
            if (remaining is <= 0)
            {
                yield break;
            }
        }
    }

    private static FeatureQueryResult TrimPage(FeatureQueryResult page, int limit)
    {
        if (page.Features.Count <= limit && page.ObjectIds.Count <= limit)
        {
            return page;
        }

        return page with
        {
            Features = page.Features.Take(limit).ToArray(),
            ObjectIds = page.ObjectIds.Take(limit).ToArray(),
            NumberReturned = Math.Min(page.Features.Count, limit),
            HasMoreResults = true
        };
    }

    /// <summary>Collects pages up to the requested total limit, preserving IDs and service metadata.</summary>
    public async Task<FeatureQueryResult> QueryAllAsync(SourceQuery? query = null, CancellationToken cancellationToken = default)
    {
        EnsureCapability(FeatureCapabilities.Query);

        cancellationToken.ThrowIfCancellationRequested();
        var request = BuildQueryRequest(query);
        var features = new List<FeatureRecord>();
        var objectIds = new List<long>();
        var result = new FeatureQueryResult
        {
            ProviderName = _queryClient.ProviderName,
            Features = features,
            ObjectIds = objectIds
        };

        await foreach (var page in ReadPagesAsync(request, cancellationToken).ConfigureAwait(false))
        {
            features.AddRange(page.Features);
            objectIds.AddRange(page.ObjectIds);
            result = result with
            {
                ProviderName = page.ProviderName,
                NumberMatched = result.NumberMatched ?? page.NumberMatched,
                NumberReturned = features.Count,
                ObjectIdFieldName = result.ObjectIdFieldName ?? page.ObjectIdFieldName,
                Extent = result.Extent ?? page.Extent,
                HasMoreResults = page.HasMoreResults
            };
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> QueryObjectIdsAsync(SourceQuery? query = null, CancellationToken cancellationToken = default)
    {
        EnsureCapability(FeatureCapabilities.QueryObjectIds);

        var useGrpc = FeatureProtocolIds.Matches(Descriptor.Protocol, FeatureProtocolIds.Grpc);
        var useIdsOnlyMode = useGrpc ||
            FeatureProtocolIds.Matches(Descriptor.Protocol, FeatureProtocolIds.GeoServicesFeatureService);
        var objectIdQuery = query is null
            ? new SourceQuery { IncludeGeometry = false, ReturnIdsOnly = useIdsOnlyMode ? true : null }
            : query with { IncludeGeometry = false, ReturnIdsOnly = useIdsOnlyMode ? true : query.ReturnIdsOnly };
        var request = BuildQueryRequest(objectIdQuery);
        var limit = query?.Limit;
        if (limit is <= 0)
        {
            return [];
        }

        var idFieldName = Descriptor.Schema?.PrimaryKey;
        var ids = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var maxIds = limit.GetValueOrDefault(int.MaxValue);

        if (useGrpc)
        {
            var result = await _queryClient.QueryAsync(request, cancellationToken).ConfigureAwait(false);
            idFieldName ??= result.ObjectIdFieldName;
            if (AddPageObjectIds(result, ids, seen, maxIds) ||
                AddPageFeatureIds(result, idFieldName, ids, seen, maxIds) ||
                !result.HasMoreResults)
            {
                return ids;
            }

            request = BuildQueryRequest(objectIdQuery with { ReturnIdsOnly = false });
        }

        await foreach (var page in _queryClient.QueryPagesAsync(request, cancellationToken).ConfigureAwait(false))
        {
            idFieldName ??= page.ObjectIdFieldName;
            if (AddPageObjectIds(page, ids, seen, maxIds) ||
                AddPageFeatureIds(page, idFieldName, ids, seen, maxIds))
            {
                return ids;
            }
        }

        return ids;
    }

    /// <inheritdoc />
    public Task<FeatureEditResponse> ApplyEditsAsync(FeatureEditRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureCapability(FeatureCapabilities.ApplyEdits);

        if (_editClient is null || !SupportsEditProtocol(Descriptor, _editClient))
        {
            throw new NotSupportedException(BuildUnsupportedMessage(FeatureCapabilities.ApplyEdits));
        }

        return _editClient.ApplyEditsAsync(request with { Source = Descriptor.ToFeatureSource() }, cancellationToken);
    }

    /// <inheritdoc />
    public object? Protocol(string protocolId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protocolId);
        return MatchesProtocol(protocolId) ? _nativeClient : null;
    }

    /// <inheritdoc />
    public TClient? Protocol<TClient>(string? protocolId = null)
        where TClient : class
    {
        var native = Protocol(protocolId ?? Descriptor.Protocol);
        return native as TClient;
    }

    private static List<string> BuildCapabilities(
        SourceDescriptor descriptor,
        IHonuaFeatureQueryClient queryClient,
        IHonuaFeatureEditClient? editClient)
    {
        var declared = descriptor.Capabilities.Count > 0
            ? descriptor.Capabilities
            : FeatureProtocolCapabilities.DefaultsFor(descriptor.Protocol);
        var normalizedDeclared = declared.Select(FeatureCapabilities.Normalize).ToList();
        var capabilities = new HashSet<string>(normalizedDeclared, StringComparer.Ordinal);

        if (!SupportsQueryProtocol(descriptor, queryClient))
        {
            capabilities.Remove(FeatureCapabilities.Query);
            capabilities.Remove(FeatureCapabilities.QueryObjectIds);
            capabilities.Remove(FeatureCapabilities.Stream);
        }

        if (editClient?.EditCapabilities is { } editCapabilities &&
            SupportsEditProtocol(descriptor, editClient) &&
            (editCapabilities.SupportsAdds ||
             editCapabilities.SupportsUpdates ||
             editCapabilities.SupportsPatches ||
             editCapabilities.SupportsDeletes))
        {
            if (FeatureCapabilities.Contains(normalizedDeclared, FeatureCapabilities.ApplyEdits) || descriptor.Capabilities.Count == 0)
            {
                capabilities.Add(FeatureCapabilities.ApplyEdits);
            }
        }
        else
        {
            capabilities.Remove(FeatureCapabilities.ApplyEdits);
        }

        return FeatureCapabilities.All.Where(capabilities.Contains).ToList();
    }

    private static bool SupportsQueryProtocol(SourceDescriptor descriptor, IHonuaFeatureQueryClient queryClient)
        => FeatureProtocolIds.Matches(descriptor.Protocol, queryClient.ProviderName) ||
           FeatureProtocolIds.Matches(descriptor.CanonicalProtocol, queryClient.ProviderName);

    private static bool SupportsEditProtocol(SourceDescriptor descriptor, IHonuaFeatureEditClient editClient)
        => FeatureProtocolIds.Matches(descriptor.Protocol, editClient.ProviderName) ||
           FeatureProtocolIds.Matches(descriptor.CanonicalProtocol, editClient.ProviderName);

    private static bool SupportsDescriptorProtocol(SourceDescriptor descriptor, IHonuaFeatureDescriptorClient descriptorClient)
        => FeatureProtocolIds.Matches(descriptor.Protocol, descriptorClient.ProviderName) ||
           FeatureProtocolIds.Matches(descriptor.CanonicalProtocol, descriptorClient.ProviderName);

    private FeatureQueryRequest BuildQueryRequest(SourceQuery? query)
        => (query ?? new SourceQuery()).ToFeatureQueryRequest(Descriptor.ToFeatureSource());

    private void EnsureCapability(string capability)
    {
        if (FeatureCapabilities.Contains(Capabilities, capability))
        {
            return;
        }

        throw new NotSupportedException(BuildUnsupportedMessage(capability));
    }

    private string BuildUnsupportedMessage(string capability)
        => $"Source '{Descriptor.Id}' using protocol '{Descriptor.CanonicalProtocol}' does not support '{capability}'.";

    private bool MatchesProtocol(string protocolId)
        => FeatureProtocolIds.Matches(Descriptor.Protocol, protocolId) ||
           FeatureProtocolIds.Matches(_queryClient.ProviderName, protocolId);

    private static bool AddPageObjectIds(
        FeatureQueryResult page,
        List<string> ids,
        HashSet<string> seen,
        int maxIds)
    {
        foreach (var objectId in page.ObjectIds)
        {
            var id = objectId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (seen.Add(id))
            {
                ids.Add(id);
                if (ids.Count >= maxIds)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool AddPageFeatureIds(
        FeatureQueryResult page,
        string? idFieldName,
        List<string> ids,
        HashSet<string> seen,
        int maxIds)
    {
        foreach (var feature in page.Features)
        {
            if (ResolveFeatureId(feature, idFieldName) is { } id && seen.Add(id))
            {
                ids.Add(id);
                if (ids.Count >= maxIds)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static string? ResolveFeatureId(FeatureRecord feature, string? idFieldName)
    {
        if (!string.IsNullOrWhiteSpace(feature.Id))
        {
            return feature.Id;
        }

        if (!string.IsNullOrWhiteSpace(idFieldName) &&
            feature.Attributes.TryGetValue(idFieldName, out var value))
        {
            return JsonElementToString(value);
        }

        return null;
    }

    private static string? JsonElementToString(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.GetRawText(),
            _ => null,
        };
    }
}
