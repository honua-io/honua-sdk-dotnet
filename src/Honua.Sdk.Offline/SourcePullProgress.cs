// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

internal sealed class SourcePullProgress(OfflineSourceDescriptor source)
{
    private readonly HashSet<string> _receivedIds = new(StringComparer.Ordinal);
    private readonly HashSet<FeatureIdentity> _receivedFeatures = [];
    private readonly HashSet<FeatureIdentity> _protectedFeatures = [];
    private readonly Dictionary<string, OfflineChangeJournalEntry> _unidentifiedEdits = new(StringComparer.Ordinal);
    private FeatureQueryResult? _lastPage;
    private long _distinctRows;

    public string RefreshId { get; } = Guid.NewGuid().ToString("N");

    public int StoredPageCount { get; private set; }

    public int StoredFeatureCount { get; private set; }

    public void Receive(FeatureQueryResult page)
    {
        if (page.NumberMatched < _lastPage?.NumberMatched)
        {
            throw Incomplete("features were removed from the source while it was read");
        }

        var newRows = page.Features.Count(feature => IsNew(feature, page.ObjectIdFieldName));
        if (newRows == 0 && page.Features.Count > 0)
        {
            throw Incomplete("the source returned a page that contains only features it already returned");
        }

        if (page.HasMoreResults && ProvesNothing(page) && _lastPage is { } previous && Repeats(page, previous))
        {
            throw Incomplete("the source returned the same page twice, without identifiers or a total that show progress, so it may ignore the requested offset");
        }

        _lastPage = page;
        _distinctRows += newRows;
    }

    public void Protect(IEnumerable<OfflineChangeJournalEntry> localEdits)
    {
        foreach (var edit in localEdits.Where(edit => edit.SourceId == source.SourceId))
        {
            if (!TryProtect(edit))
            {
                _unidentifiedEdits[edit.OperationId] = edit;
            }
        }
    }

    private bool TryProtect(OfflineChangeJournalEntry edit)
    {
        var identities = FeatureIdentity.Of(edit, _lastPage?.ObjectIdFieldName);
        _protectedFeatures.UnionWith(identities);
        return identities.Count > 0;
    }

    public bool IsProtected(HashSet<FeatureIdentity> identities) => _protectedFeatures.Overlaps(identities);

    // Without an identifier the engine cannot tell which stored feature an edit belongs to, so it removes none.
    // An edit that was read before the first page can be identified now, because the page names the object ID field.
    public IReadOnlyList<OfflineFeatureKey> SelectDeletedOnServer(IReadOnlyList<OfflineFeatureKey> notRefreshed)
    {
        var unidentified = _unidentifiedEdits.Values.Where(edit => !TryProtect(edit)).ToArray();
        return unidentified.Length > 0 ? [] : notRefreshed.Where(IsDeletedOnServer).ToArray();
    }

    private bool IsDeletedOnServer(OfflineFeatureKey stored)
    {
        var identities = FeatureIdentity.Of(source, stored);
        return !IsProtected(identities) && !_receivedFeatures.Overlaps(identities);
    }

    public void Store(FeatureQueryResult page)
    {
        StoredPageCount++;
        StoredFeatureCount += page.Features.Count;
    }

    public void EnsureComplete()
    {
        if (_lastPage is null)
        {
            throw Incomplete("the source returned no page");
        }

        if (_distinctRows >= source.MaxFeatureCount)
        {
            return;
        }

        if (_lastPage.NumberMatched is { } matched ? _distinctRows < matched : _lastPage.HasMoreResults)
        {
            throw Incomplete($"the source has more features than the {_distinctRows} it returned");
        }
    }

    private bool ProvesNothing(FeatureQueryResult page)
        => page.NumberMatched is null &&
            page.Features.Count > 0 &&
            page.Features.All(feature => FeatureIdentity.Of(source, feature, page.ObjectIdFieldName).Count == 0);

    private bool Repeats(FeatureQueryResult page, FeatureQueryResult previous)
        => (page.Features.Count == previous.Features.Count || IsCutShortByTheLimit(page, previous)) &&
            page.Features.Zip(previous.Features).All(pair => HasSameContent(pair.First, pair.Second));

    private bool IsCutShortByTheLimit(FeatureQueryResult page, FeatureQueryResult previous)
        => page.Features.Count < previous.Features.Count && _distinctRows + page.Features.Count >= source.MaxFeatureCount;

    private static bool HasSameContent(FeatureRecord feature, FeatureRecord other)
        => feature.Attributes.Count == other.Attributes.Count &&
            feature.Attributes.All(attribute =>
                other.Attributes.TryGetValue(attribute.Key, out var value) && JsonElement.DeepEquals(attribute.Value, value)) &&
            (feature.Geometry is { } geometry
                ? other.Geometry is { } otherGeometry && JsonElement.DeepEquals(geometry, otherGeometry)
                : other.Geometry is null);

    private bool IsNew(FeatureRecord feature, string? objectIdField)
    {
        var identities = FeatureIdentity.Of(source, feature, objectIdField);
        _receivedFeatures.UnionWith(identities);
        return identities.Count == 0 ||
            _receivedIds.Add(string.IsNullOrWhiteSpace(feature.Id) ? identities.First().Value : feature.Id);
    }

    private HonuaHttpException Incomplete(string reason)
        => new($"The pull of source '{source.SourceId}' is incomplete: {reason}.", HonuaHttpFailure.InvalidResponse());
}
