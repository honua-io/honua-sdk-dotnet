// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Cog.PmTiles.Internal;

internal sealed class PmTilesArchiveCache(int capacity)
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, LinkedListNode<Entry>> _entries = new(StringComparer.Ordinal);
    private readonly LinkedList<Entry> _mostRecentlyUsedFirst = new();

    internal PmTilesArchiveStart? Find(string url)
    {
        lock (_lock)
        {
            if (!_entries.TryGetValue(url, out var node))
            {
                return null;
            }

            _mostRecentlyUsedFirst.Remove(node);
            _mostRecentlyUsedFirst.AddFirst(node);
            return node.Value.Archive;
        }
    }

    internal void Store(string url, PmTilesArchiveStart archive)
    {
        lock (_lock)
        {
            RemoveEntry(url);
            _entries[url] = _mostRecentlyUsedFirst.AddFirst(new Entry(url, archive));
            if (_entries.Count > capacity)
            {
                RemoveEntry(_mostRecentlyUsedFirst.Last!.Value.Url);
            }
        }
    }

    // Another caller may already have stored the replacement, which must stay.
    internal void RemoveOutdated(string url, PmTilesArchiveStart outdated)
    {
        lock (_lock)
        {
            if (_entries.TryGetValue(url, out var node) && ReferenceEquals(node.Value.Archive, outdated))
            {
                RemoveEntry(url);
            }
        }
    }

    private void RemoveEntry(string url)
    {
        if (_entries.Remove(url, out var node))
        {
            _mostRecentlyUsedFirst.Remove(node);
        }
    }

    private sealed record Entry(string Url, PmTilesArchiveStart Archive);
}
