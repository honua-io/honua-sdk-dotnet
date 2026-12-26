// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline.Storage;

internal sealed class PersistedOfflineStoreState
{
    public int SchemaVersion { get; set; } = 1;

    public List<PersistedOfflineFeature> Features { get; set; } = [];

    public List<PersistedJournalRecord> Journal { get; set; } = [];

    public List<OfflineSyncCheckpoint> Checkpoints { get; set; } = [];

    public List<OfflineSyncState> States { get; set; } = [];

    public List<OfflineConflictEnvelope> Conflicts { get; set; } = [];
}

internal sealed class PersistedOfflineFeature
{
    public required string PackageId { get; set; }

    public required string SourceId { get; set; }

    public required string RefreshId { get; set; }

    public required string Key { get; set; }

    public long? ObjectId { get; set; }

    public required FeatureRecord Feature { get; set; }
}

internal enum PersistedJournalStatus
{
    Pending,
    Claimed,
    Retry,
    Failed,
    Conflict,
    Succeeded,
}

internal sealed class PersistedJournalRecord
{
    public required OfflineChangeJournalEntry Entry { get; set; }

    public PersistedJournalStatus Status { get; set; }

    public DateTimeOffset? RetryAfterUtc { get; set; }

    public string? FailureReason { get; set; }
}

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    Converters = [typeof(JsonStringEnumConverter<PersistedJournalStatus>), typeof(JsonStringEnumConverter<OfflineEditOperationKind>), typeof(JsonStringEnumConverter<OfflineSyncPhase>)])]
[JsonSerializable(typeof(PersistedOfflineStoreState))]
internal sealed partial class OfflineStoreJsonContext : JsonSerializerContext
{
}
