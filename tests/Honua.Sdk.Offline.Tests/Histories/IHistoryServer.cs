// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.Offline.Tests.Histories;

/// <summary>The server of a history: the SDK clients of one layer, and edits by another user.</summary>
internal interface IHistoryServer
{
    IHonuaFeatureQueryClient QueryClient { get; }

    IHonuaIdempotentFeatureEditClient EditClient { get; }

    /// <summary>The source with three features that have the string fields <c>name</c> and <c>status</c>.</summary>
    SourceDescriptor Source { get; }

    Task<IReadOnlyDictionary<string, HistoryRow>> ReadAsync(CancellationToken cancellationToken);

    Task UpdateAsync(string id, string field, string value, CancellationToken cancellationToken);

    Task DeleteAsync(string id, CancellationToken cancellationToken);
}

internal readonly record struct HistoryRow(string? Name, string? Status)
{
    public const string NameField = "name";
    public const string StatusField = "status";

    public HistoryRow With(string field, string? value) => field == NameField ? this with { Name = value } : this with { Status = value };

    public static HistoryRow From(FeatureRecord feature)
        => new(feature.Attributes[NameField].GetString(), feature.Attributes[StatusField].GetString());
}
