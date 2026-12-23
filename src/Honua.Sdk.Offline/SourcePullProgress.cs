// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

internal sealed class SourcePullProgress(OfflineSourceDescriptor source)
{
    private readonly HashSet<FeatureIdentity> _receivedFeatures = [];
    private FeatureQueryResult? _lastPage;
    private long _receivedRows;
    private long _distinctRows;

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

        _lastPage = page;
        _receivedRows += page.Features.Count;
        _distinctRows += newRows;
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

        if (_receivedRows >= source.MaxFeatureCount)
        {
            return;
        }

        if (_lastPage.NumberMatched is { } matched ? _distinctRows < matched : _lastPage.HasMoreResults)
        {
            throw Incomplete($"the source has more features than the {_distinctRows} it returned");
        }
    }

    private bool IsNew(FeatureRecord feature, string? objectIdField)
    {
        var identities = FeatureIdentity.Of(source, feature, objectIdField);
        var isNew = !_receivedFeatures.Overlaps(identities);
        _receivedFeatures.UnionWith(identities);
        return isNew;
    }

    private HonuaTransportException Incomplete(string reason)
        => new($"The pull of source '{source.SourceId}' is incomplete: {reason}.");
}
