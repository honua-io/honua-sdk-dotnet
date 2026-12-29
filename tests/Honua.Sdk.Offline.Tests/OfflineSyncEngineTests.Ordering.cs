// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline.Tests;

public sealed partial class OfflineSyncEngineTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(50)]
    public async Task PushAsync_EarlierEditHeldForRetry_ServerEndsWithTheNewestValue(int batchSize)
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 42, "first"), UpdateName("op-b", 42, "second")]);
        var server = new RecordingFeatureServer();
        server.FailOnce("op-a", new HttpRequestException("connection dropped"));

        await PushAsync(server, journal, batchSize);
        Assert.Empty(server.Names);

        await PushAsync(server, journal, batchSize);
        Assert.Empty(server.Names);

        journal.ReleaseHeldEdits();
        await PushAsync(server, journal, batchSize);
        await PushAsync(server, journal, batchSize);

        Assert.Equal("second", server.Names["42"]);
        Assert.Empty(await journal.GetUnsentAsync(PackageId));
    }

    [Fact]
    public async Task PushAsync_EarlierEditHeldForRetry_ReturnsWaitingEditToPendingAndSendsOtherFeatures()
    {
        var journal = new ClaimingChangeJournal([
            UpdateName("op-a", 42, "first"),
            UpdateName("op-b", 42, "second"),
            UpdateName("op-c", 43, "other"),
        ]);
        var server = new RecordingFeatureServer();
        server.FailOnce("op-a", new HttpRequestException("connection dropped"));

        var result = await PushAsync(server, journal);

        Assert.Equal(1, result.Succeeded);
        Assert.Equal(1, result.RetryableFailures);
        Assert.Equal("other", server.Names["43"]);
        Assert.Equal(ClaimingChangeJournal.Status.Held, journal.StatusOf("op-a"));
        Assert.Equal(ClaimingChangeJournal.Status.Pending, journal.StatusOf("op-b"));
    }

    [Fact]
    public async Task PushAsync_EarlierEditRejected_SendsTheNextEdit()
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 42, "first"), UpdateName("op-b", 42, "second")]);
        var server = new RecordingFeatureServer();
        server.Reject("op-a", new FeatureEditError { Code = 1006, Message = "value out of range" });

        await PushAsync(server, journal);

        Assert.Equal(ClaimingChangeJournal.Status.Failed, journal.StatusOf("op-a"));
        Assert.Equal("second", server.Names["42"]);
    }

    [Fact]
    public async Task PushAsync_UnresolvedConflict_HoldsLaterEditsUntilTheHostResolvesIt()
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 42, "first"), UpdateName("op-b", 42, "second")]);
        var server = new RecordingFeatureServer();
        server.Reject("op-a", new FeatureEditError { Code = 409, Message = "version changed" });

        await PushAsync(server, journal);
        await PushAsync(server, journal);
        Assert.Empty(server.Names);

        await journal.DiscardAsync("op-a");
        await PushAsync(server, journal);

        Assert.Equal("second", server.Names["42"]);
    }

    [Fact]
    public async Task PushAsync_AnotherRunClaimsAnEarlierEditMidway_DoesNotOvertakeIt()
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-other", 1, "unrelated")]);
        var server = new RecordingFeatureServer();
        journal.AfterFirstUpload = async () =>
        {
            await journal.EnqueueAsync(UpdateName("op-a", 42, "first"));
            await journal.GetPendingAsync(PackageId, 1);
            await journal.EnqueueAsync(UpdateName("op-b", 42, "second"));
        };

        var result = await PushAsync(server, journal, batchSize: 1);

        Assert.DoesNotContain("42", server.Names.Keys);
        Assert.Equal(ClaimingChangeJournal.Status.Pending, journal.StatusOf("op-b"));
        Assert.Equal(2, result.PendingChangeCount);
    }

    [Fact]
    public async Task PushAsync_HostReturnsAConflictToPendingMidway_LeavesTheEditPending()
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 42, "first"), UpdateName("op-b", 43, "second")]);
        var server = new RecordingFeatureServer();
        server.Reject("op-a", new FeatureEditError { Code = 409, Message = "version changed" });
        journal.AfterFirstUpload = () => journal.MarkPendingAsync("op-a");

        await PushAsync(server, journal, batchSize: 1);

        Assert.Equal(ClaimingChangeJournal.Status.Pending, journal.StatusOf("op-a"));
    }

    [Fact]
    public async Task PushAsync_CallerCancelsWhileEditsWait_ThrowsAndReleasesEveryClaim()
    {
        using var cancellation = new CancellationTokenSource();
        var journal = new ClaimingChangeJournal([
            UpdateName("op-a", 42, "first"),
            UpdateName("op-b", 42, "second"),
            UpdateName("op-c", 42, "third"),
        ]);
        journal.AfterHold = cancellation.Cancel;
        var server = new RecordingFeatureServer();
        server.FailOnce("op-a", new HttpRequestException("connection dropped"));
        var engine = CreateEngine(new FakeQueryClient(), server, new FakeOfflineStore(), journal);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => engine.PushAsync(PackageId, cancellation.Token));

        Assert.Equal(ClaimingChangeJournal.Status.Pending, journal.StatusOf("op-b"));
        Assert.Equal(ClaimingChangeJournal.Status.Pending, journal.StatusOf("op-c"));
    }

    [Theory]
    [InlineData(true, typeof(OperationCanceledException))]
    [InlineData(false, typeof(IOException))]
    public async Task PushAsync_OneClaimCannotBeReleased_ReleasesTheOthersAndReportsWhatEndedThePush(
        bool callerCancels, Type expectedError)
    {
        using var cancellation = new CancellationTokenSource();
        var journal = new ClaimingChangeJournal([
            UpdateName("op-a", 42, "first"),
            UpdateName("op-b", 42, "second"),
            UpdateName("op-c", 42, "third"),
        ])
        {
            UnreleasableEdit = "op-b",
            AfterHold = callerCancels ? cancellation.Cancel : null,
        };
        var server = new RecordingFeatureServer();
        server.FailOnce("op-a", new HttpRequestException("connection dropped"));
        var logger = new FakeLogger<OfflineSyncEngine>();
        var engine = CreateEngine(new FakeQueryClient(), server, new FakeOfflineStore(), journal, logger: logger);

        var error = await Record.ExceptionAsync(() => engine.PushAsync(PackageId, cancellation.Token));

        Assert.IsType(expectedError, error);
        Assert.Equal(ClaimingChangeJournal.Status.Pending, journal.StatusOf("op-c"));
        Assert.Contains("op-b", Assert.Single(logger.Entries, entry => entry.Exception is IOException).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PushAsync_ClaimCannotBeReleasedAfterAnError_ReportsTheFirstError()
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 42, "first"), UpdateName("op-b", 43, "second"), UpdateName("op-c", 44, "third")])
        {
            UnreleasableEdit = "op-b",
            AfterFirstUpload = () => throw new InvalidOperationException("journal defect"),
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => PushAsync(new RecordingFeatureServer(), journal));

        Assert.Equal(ClaimingChangeJournal.Status.Pending, journal.StatusOf("op-c"));
    }

    public static TheoryData<string, FeatureEditFeature, OfflineChangeJournalEntry> EquivalentIdentities()
    {
        var numeric = new FeatureEditFeature { ObjectId = 42 };
        var laterDelete = new OfflineChangeJournalEntry
        {
            OperationId = "op-b",
            PackageId = PackageId,
            SourceId = "parks",
            Source = new FeatureSource { TypeName = "city:parks" },
            OperationKind = OfflineEditOperationKind.Delete,
        };
        return new TheoryData<string, FeatureEditFeature, OfflineChangeJournalEntry>
        {
            { "object ID", numeric, laterDelete with { DeleteObjectIds = [7, 42] } },
            { "numeric string", numeric, laterDelete with { DeleteIds = ["42"] } },
            { "WFS resource ID with a namespace prefix", numeric, laterDelete with { DeleteIds = ["city.parks.42"] } },
            { "WFS resource ID", numeric, laterDelete with { DeleteIds = ["parks.42"] } },
            { "string ID", new FeatureEditFeature { Id = "park-a" }, laterDelete with { DeleteIds = ["park-a"] } },
        };
    }

    [Theory]
    [MemberData(nameof(EquivalentIdentities), DisableDiscoveryEnumeration = true)]
    public async Task PushAsync_EarlierEditHeldForRetry_RecognizesTheSameFeature(
        string identity, FeatureEditFeature updated, OfflineChangeJournalEntry later)
    {
        Assert.NotEmpty(identity);
        var journal = new ClaimingChangeJournal([
            UpdateName("op-a", 42, "first") with { Feature = updated, Source = later.Source },
            later,
        ]);
        var server = new FakeEditClient
        {
            ProviderName = FeatureProtocolIds.Wfs,
            ApplyError = new HttpRequestException("connection dropped"),
        };
        var engine = CreateEngine(new FakeQueryClient(), server, new FakeOfflineStore(), journal);

        var result = await engine.PushAsync(PackageId);

        Assert.Equal(1, result.RetryableFailures);
        Assert.Equal(ClaimingChangeJournal.Status.Pending, journal.StatusOf("op-b"));
    }

    private const string PackageId = "field-area-1";

    private static Task<OfflinePushResult> PushAsync(
        IHonuaFeatureEditClient server, IOfflineChangeJournal journal, int batchSize = 50)
        => CreateEngine(
            new FakeQueryClient(), server, new FakeOfflineStore(), journal,
            options: new OfflineSyncEngineOptions { BatchSize = batchSize }).PushAsync(PackageId);

    private static OfflineChangeJournalEntry UpdateName(string operationId, long objectId, string name)
        => CreateOperation(OfflineEditOperationKind.Update) with
        {
            OperationId = operationId,
            Feature = new FeatureEditFeature
            {
                ObjectId = objectId,
                Attributes = new Dictionary<string, JsonElement>
                {
                    ["name"] = JsonSerializer.SerializeToElement(name),
                    ["operation"] = JsonSerializer.SerializeToElement(operationId),
                },
            },
        };

    private sealed class RecordingFeatureServer : IHonuaFeatureEditClient
    {
        private readonly Dictionary<string, Exception> _failOnce = [];
        private readonly Dictionary<string, FeatureEditError> _rejections = [];

        public string ProviderName => FeatureProtocolIds.OgcFeatures;

        public FeatureEditCapabilities EditCapabilities { get; } = new() { SupportsUpdates = true };

        public Dictionary<string, string> Names { get; } = [];

        public void FailOnce(string operationId, Exception error) => _failOnce[operationId] = error;

        public void Reject(string operationId, FeatureEditError error) => _rejections[operationId] = error;

        public Task<FeatureEditResponse> ApplyEditsAsync(
            FeatureEditRequest request, CancellationToken cancellationToken = default)
        {
            var update = Assert.Single(request.Updates);
            var operationId = update.Attributes["operation"].GetString()!;
            if (_failOnce.Remove(operationId, out var failure))
            {
                throw failure;
            }

            var rejected = _rejections.TryGetValue(operationId, out var error);
            if (!rejected)
            {
                Names[$"{update.ObjectId}"] = update.Attributes["name"].GetString()!;
            }

            return Task.FromResult(new FeatureEditResponse
            {
                UpdateResults = [new FeatureEditResult { ObjectId = update.ObjectId, Succeeded = !rejected, Error = error }],
            });
        }
    }

    private sealed class ClaimingChangeJournal(IEnumerable<OfflineChangeJournalEntry> edits) : IOfflineChangeJournal
    {
        private readonly List<OfflineChangeJournalEntry> _edits = [.. edits];
        private readonly Dictionary<string, Status> _statuses = [];
        private readonly Dictionary<string, string> _failureReasons = [];

        public enum Status
        {
            Pending,
            Claimed,
            Held,
            Conflict,
            Uploaded,
            Failed,
        }

        public Func<Task>? AfterFirstUpload { get; set; }

        public Action? AfterHold { get; set; }

        public Func<Task>? AfterRelease { get; set; }

        public string? UnreleasableEdit { get; init; }

        public Status StatusOf(string operationId) => _statuses.GetValueOrDefault(operationId);

        public void ReleaseHeldEdits()
        {
            foreach (var (operationId, _) in _statuses.Where(entry => entry.Value == Status.Held).ToArray())
            {
                _statuses[operationId] = Status.Pending;
            }
        }

        public Task EnqueueAsync(OfflineChangeJournalEntry entry, CancellationToken cancellationToken = default)
        {
            _edits.Add(entry);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<OfflineChangeJournalEntry>> GetPendingAsync(
            string packageId, int maxCount, CancellationToken cancellationToken = default)
        {
            var claimed = _edits
                .Where(edit => edit.PackageId == packageId && StatusOf(edit.OperationId) == Status.Pending)
                .Take(maxCount)
                .ToArray();
            foreach (var edit in claimed)
            {
                _statuses[edit.OperationId] = Status.Claimed;
            }

            return Task.FromResult<IReadOnlyList<OfflineChangeJournalEntry>>(claimed);
        }

        public Task<IReadOnlyList<OfflineChangeJournalEntry>> GetUnsentAsync(
            string packageId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OfflineChangeJournalEntry>>(_edits
                .Where(edit => edit.PackageId == packageId &&
                    StatusOf(edit.OperationId) is not (Status.Uploaded or Status.Failed))
                .ToArray());

        public async Task MarkSucceededAsync(string operationId, CancellationToken cancellationToken = default)
        {
            await SetStatus(operationId, Status.Uploaded);
            if (AfterFirstUpload is { } callback)
            {
                AfterFirstUpload = null;
                await callback();
            }
        }

        public async Task MarkPendingAsync(string operationId, CancellationToken cancellationToken = default)
        {
            if (operationId == UnreleasableEdit)
            {
                throw new IOException($"The journal could not release {operationId}.");
            }

            await SetStatus(operationId, Status.Pending);
            if (AfterRelease is { } callback)
            {
                AfterRelease = null;
                await callback();
            }
        }

        public Task MarkRetryAsync(OfflineRetryCheckpoint checkpoint, CancellationToken cancellationToken = default)
        {
            var position = _edits.FindIndex(edit => edit.OperationId == checkpoint.OperationId);
            _edits[position] = _edits[position] with { AttemptCount = checkpoint.AttemptCount };
            AfterHold?.Invoke();
            return SetStatus(checkpoint.OperationId, Status.Held);
        }

        public Task MarkFailedAsync(string operationId, string reason, CancellationToken cancellationToken = default)
        {
            _failureReasons[operationId] = reason;
            return SetStatus(operationId, Status.Failed);
        }

        public Task<IReadOnlyList<OfflineFailedEdit>> GetFailedAsync(string packageId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OfflineFailedEdit>>(_edits
                .Where(edit => edit.PackageId == packageId && StatusOf(edit.OperationId) == Status.Failed)
                .Select(edit => new OfflineFailedEdit { Edit = edit, Reason = _failureReasons[edit.OperationId] })
                .ToArray());

        public Task RetryFailedAsync(string operationId, CancellationToken cancellationToken = default)
            => SetStatus(operationId, Status.Pending);

        public Task DiscardAsync(string operationId, CancellationToken cancellationToken = default)
        {
            _edits.RemoveAll(edit => edit.OperationId == operationId);
            return Task.CompletedTask;
        }

        public Task MarkConflictAsync(OfflineConflictEnvelope conflict, CancellationToken cancellationToken = default)
            => SetStatus(conflict.OperationId, Status.Conflict);

        public Task StoreDeliveryAsync(string operationId, OfflineEditDelivery delivery, CancellationToken cancellationToken = default)
        {
            var position = _edits.FindIndex(edit => edit.OperationId == operationId);
            _edits[position] = _edits[position] with { Delivery = delivery };
            return Task.CompletedTask;
        }

        private Task SetStatus(string operationId, Status status)
        {
            _statuses[operationId] = status;
            return Task.CompletedTask;
        }
    }
}
