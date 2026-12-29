// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.Offline.Tests.Histories;

/// <summary>A server in memory that applies an edit once per key and changes only the fields that an update names.</summary>
internal sealed class InMemoryHistoryServer : IHistoryServer, IHonuaFeatureQueryClient, IHonuaIdempotentFeatureEditClient
{
    private const int PageSize = 2;

    private readonly SortedDictionary<long, HistoryRow> _rows = new()
    {
        [1] = new HistoryRow("one", "open"),
        [2] = new HistoryRow("two", "open"),
        [3] = new HistoryRow("three", "open"),
    };

    private readonly Dictionary<string, FeatureEditResponse> _receipts = [];
    private long _lastId = 3;

    public string ProviderName => FeatureProtocolIds.Grpc;

    public FeatureEditCapabilities EditCapabilities { get; } = new() { SupportsAdds = true, SupportsUpdates = true, SupportsDeletes = true };

    public IHonuaFeatureQueryClient QueryClient => this;

    public IHonuaIdempotentFeatureEditClient EditClient => this;

    public SourceDescriptor Source { get; } = new()
    {
        Id = "parks",
        Protocol = FeatureProtocolIds.Grpc,
        Locator = new SourceLocator { ServiceId = "parks", LayerId = 0 },
    };

    public Task<IReadOnlyDictionary<string, HistoryRow>> ReadAsync(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyDictionary<string, HistoryRow>>(_rows.ToDictionary(row => Format(row.Key), row => row.Value));

    public Task UpdateAsync(string id, string field, string value, CancellationToken cancellationToken)
    {
        _rows[Parse(id)] = _rows[Parse(id)].With(field, value);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string id, CancellationToken cancellationToken)
    {
        _rows.Remove(Parse(id));
        return Task.CompletedTask;
    }

    public Task<FeatureQueryResult> QueryAsync(FeatureQueryRequest request, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("The engine reads pages.");

    public async IAsyncEnumerable<FeatureQueryResult> QueryPagesAsync(
        FeatureQueryRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        var ids = request.FeatureIds?.Select(Parse).ToHashSet();
        var features = _rows.Where(row => ids is null || ids.Contains(row.Key)).Select(row => ToFeature(row.Key, row.Value)).ToArray();
        var pages = features.Chunk(PageSize).DefaultIfEmpty([]).ToArray();
        for (var page = 0; page < pages.Length; page++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return new FeatureQueryResult
            {
                Features = pages[page],
                NumberMatched = features.Length,
                NumberReturned = pages[page].Length,
                HasMoreResults = page < pages.Length - 1,
            };
        }
    }

    public Task<FeatureEditResponse> ApplyEditsAsync(FeatureEditRequest request, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("A history sends every edit with a key.");

    public Task<FeatureEditResponse> ApplyIdempotentEditsAsync(
        FeatureEditRequest request, string idempotencyKey, CancellationToken cancellationToken = default)
    {
        if (!_receipts.TryGetValue(idempotencyKey, out var receipt))
        {
            receipt = new FeatureEditResponse
            {
                AddResults = request.Adds.Select(Add).ToArray(),
                UpdateResults = request.Updates.Select(Update).ToArray(),
                DeleteResults = request.DeleteIds.Select(id => _rows.Remove(Parse(id)) ? Success(Parse(id)) : Missing(id)).ToArray(),
            };
            _receipts.Add(idempotencyKey, receipt);
        }

        return Task.FromResult(receipt);
    }

    private FeatureEditResult Add(FeatureEditFeature feature)
    {
        _rows.Add(++_lastId, Change(default, feature));
        return Success(_lastId);
    }

    private FeatureEditResult Update(FeatureEditFeature feature)
    {
        if (!_rows.TryGetValue(Parse(feature.Id!), out var row))
        {
            return Missing(feature.Id!);
        }

        _rows[Parse(feature.Id!)] = Change(row, feature);
        return Success(Parse(feature.Id!));
    }

    private static HistoryRow Change(HistoryRow row, FeatureEditFeature edit)
        => edit.Attributes.Aggregate(row, (changed, field) => changed.With(field.Key, field.Value.GetString()));

    private static FeatureEditResult Success(long id) => new() { Succeeded = true, ObjectId = id, Id = Format(id) };

    private static FeatureEditResult Missing(string id)
        => new() { Id = id, Error = new FeatureEditError { Code = 404, Message = $"Feature {id} does not exist." } };

    private static FeatureRecord ToFeature(long id, HistoryRow row) => new()
    {
        Id = Format(id),
        Attributes = new Dictionary<string, JsonElement>
        {
            [HistoryRow.NameField] = JsonSerializer.SerializeToElement(row.Name),
            [HistoryRow.StatusField] = JsonSerializer.SerializeToElement(row.Status),
        },
    };

    private static long Parse(string id) => long.Parse(id, CultureInfo.InvariantCulture);

    private static string Format(long id) => id.ToString(CultureInfo.InvariantCulture);
}
