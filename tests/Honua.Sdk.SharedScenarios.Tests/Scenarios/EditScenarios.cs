using System.Text;
using Honua.Sdk.Offline;
using Honua.Sdk.SharedScenarios.Tests.Offline;
using Honua.Sdk.SharedScenarios.Tests.Reading;
using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests.Scenarios;

/// <summary>Edit receipts, lost replies and attachments.</summary>
internal static class EditScenarios
{
    private const int Layer = ConformanceLayers.Editable;
    private const long DeletedId = 726000002;
    private const long MissingId = 726999999;

    public static async Task ReportEveryEditAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        var updatedId = run.Environment.Expected("layers.editable.firstRow.id").GetInt64();
        long? addedId = null;
        await run.StepAsync("batch", async () =>
        {
            var update = run.Reader.Setting(updatedId, "status", "closed");
            var missing = run.Reader.Setting(MissingId, "status", "closed");
            var receipt = await run.Reader.EditAsync(Layer, update with
            {
                Adds = [NewPoint(run, "conformance add", ("amount", 0.1), ("details", new { a = new object?[] { 1, null, "" } }))],
                Updates = [.. update.Updates, .. missing.Updates],
                Patches = [.. update.Patches, .. missing.Patches],
                DeleteObjectIds = [DeletedId]
            }, cancellationToken).ConfigureAwait(false);
            FeatureEditResult[] outcomes =
                [.. receipt.AddResults, .. receipt.UpdateResults, .. receipt.PatchResults, .. receipt.DeleteResults];
            run.Observations["outcomeCount"] = outcomes.Length;
            run.Observations["succeededCount"] = outcomes.Count(outcome => outcome.Succeeded);
            run.Observations["failedId"] = outcomes.Where(outcome => !outcome.Succeeded).Select(IdOf).FirstOrDefault();
            addedId = receipt.AddResults.Select(IdOf).FirstOrDefault();
        }).ConfigureAwait(false);
        await run.StepAsync("read back", () => ReadBackAsync(run, updatedId, cancellationToken)).ConfigureAwait(false);
        await run.StepAsync("read the added row", () => ReadAddedAsync(run, addedId, cancellationToken)).ConfigureAwait(false);
    }

    public static async Task SurviveLostReplyAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        var name = $"conformance {Guid.NewGuid():N}";
        await run.Traffic.ArmAsync(
            new { kind = "drop-response", match = new { method = "POST", path = "(?i)/applyEdits$" } },
            cancellationToken).ConfigureAwait(false);
        await run.StepAsync("add", async () =>
        {
            var edit = NewPoint(run, name, ("amount", 1.5));
            run.Observations["outcome"] = run.Case.Transport == "replica-sync"
                ? await AddFromQueueAsync(run, edit, cancellationToken).ConfigureAwait(false)
                : await AddDirectlyAsync(run, edit, cancellationToken).ConfigureAwait(false);
        }).ConfigureAwait(false);
        await run.StepAsync("server", async () =>
        {
            var edits = (await run.Traffic.FirstOriginAsync(cancellationToken).ConfigureAwait(false))
                .Where(request => request.IsEdit).ToArray();
            run.Observations["newRowCount"] = await run.Environment.Truth
                .CountAsync(Layer, $"name = '{name}'", cancellationToken).ConfigureAwait(false);
            run.Observations["requestCount"] = edits.Length;
            run.Observations["distinctKeyCount"] = edits.Select(edit => edit.IdempotencyKeyHash).OfType<string>().Distinct().Count();
        }).ConfigureAwait(false);
    }

    public static async Task KeepAttachmentAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        const long parentId = 726000003;
        var source = new FeatureSource { ServiceId = ConformanceLayers.Service, LayerId = Layer };
        var payload = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("0123456789abcdef", 16_384)));
        var folder = Directory.CreateTempSubdirectory("conformance-attachment-");
        try
        {
            var attachmentId = 0L;
            await run.StepAsync("attach and download", async () =>
            {
                using var content = new MemoryStream(payload);
                var added = await run.Clients.FeatureServer.AddAttachmentAsync(new FeatureAttachmentAddRequest
                {
                    Source = source,
                    ObjectId = parentId,
                    Name = "payload.txt",
                    ContentType = "text/plain",
                    Content = content
                }, cancellationToken).ConfigureAwait(false);
                attachmentId = added.AttachmentId ?? throw new InvalidOperationException($"The attachment failed: {added.Error}");
                await SaveAsync(run.Clients, "downloaded").ConfigureAwait(false);
                var saved = await File.ReadAllBytesAsync(Path.Combine(folder.FullName, "downloaded"), cancellationToken).ConfigureAwait(false);
                run.Observations["downloadSha256"] = IdHash.OfBytes(saved);
                run.Observations["downloadSize"] = saved.Length;
            }).ConfigureAwait(false);
            await run.StepAsync("invalid token", async () =>
            {
                var clients = run.Connect(new ClientSettings { BearerToken = "not-a-valid-token" });
                var error = await Record.ExceptionAsync(() => SaveAsync(clients, "refused")).ConfigureAwait(false);
                run.Observations["badTokenTypedError"] = error is HonuaException;
                run.Observations["badTokenFileCount"] = folder.GetFiles("refused").Length;
            }).ConfigureAwait(false);

            async Task SaveAsync(ClientSet clients, string fileName)
            {
                var request = new FeatureAttachmentDownloadRequest { Source = source, ObjectId = parentId, AttachmentId = attachmentId };
                var download = await clients.FeatureServer.DownloadAttachmentAsync(request, cancellationToken).ConfigureAwait(false);
                await using var content = download.Content;
                await using var file = File.Create(Path.Combine(folder.FullName, fileName));
                await content.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    /// <summary>A row with a value for every column that the layer requires.</summary>
    private static FeatureEditFeature NewPoint(ScenarioRun run, string name, params (string Name, object? Value)[] fields) => new()
    {
        Attributes = Json.Fields([("name", name), ("status", "open"), ("priority", 1), .. fields]),
        Geometry = run.Case.Transport is "ogc-features" or "odata"
            ? Json.From(new { type = "Point", coordinates = new[] { -157.9, 21.3 } })
            : Json.From(new { x = -157.9, y = 21.3, spatialReference = new { wkid = 4326 } })
    };

    private static long? IdOf(FeatureEditResult outcome)
        => outcome.ObjectId ?? (long.TryParse(outcome.Id, CultureInfo.InvariantCulture, out var id) ? id : null);

    private static async Task ReadBackAsync(ScenarioRun run, long updatedId, CancellationToken cancellationToken)
    {
        run.Observations["rowCount"] = await run.Reader.CountAsync(Layer, null, cancellationToken).ConfigureAwait(false);
        run.Observations["deletedRowCount"] = (await ReadAsync(run, DeletedId, cancellationToken).ConfigureAwait(false)).Count;
        var updated = (await ReadAsync(run, updatedId, cancellationToken).ConfigureAwait(false)).Single().Attributes;
        run.Observations["updatedStatus"] = updated["status"].GetString();
        run.Observations["updatedName"] = updated["name"].GetString();
        run.Observations["updatedPriority"] = updated["priority"].GetInt32();
        run.Observations["updatedAmount"] = updated["amount"].GetDouble();
        run.Observations["updatedDetails"] = Json.Document(updated["details"]);
    }

    private static async Task ReadAddedAsync(ScenarioRun run, long? addedId, CancellationToken cancellationToken)
    {
        var query = addedId is { } id
            ? new SourceQuery { Ids = [id] }
            : new SourceQuery { Where = run.Reader.Equal("name", "conformance add") };
        var added = (await run.Reader.CollectAsync(Layer, query, cancellationToken).ConfigureAwait(false)).Features.Single().Attributes;
        run.Observations["addedAmount"] = added["amount"].GetDouble();
        run.Observations["addedDetails"] = Json.Document(added["details"]);
    }

    private static async Task<IReadOnlyList<FeatureRecord>> ReadAsync(ScenarioRun run, long id, CancellationToken cancellationToken)
        => (await run.Reader.CollectAsync(Layer, new SourceQuery { Ids = [id] }, cancellationToken).ConfigureAwait(false)).Features;

    private static async Task<string> AddDirectlyAsync(ScenarioRun run, FeatureEditFeature edit, CancellationToken cancellationToken)
    {
        var request = new FeatureEditRequest
        {
            Source = new FeatureSource { ServiceId = ConformanceLayers.Service, LayerId = Layer },
            Adds = [edit]
        };
        var isGrpc = run.Case.Transport == "grpc";
        if (run.Case.Text("key") == "supplied" && !isGrpc)
        {
            throw new MissingSdkCapabilityException("The SDK has no edit call that takes an idempotency key on this transport.");
        }

        try
        {
            var receipt = run.Case.Text("key") == "supplied"
                ? await run.Clients.Grpc.ApplyIdempotentEditsAsync(request, Guid.NewGuid().ToString(), cancellationToken).ConfigureAwait(false)
                : await run.Reader.EditAsync(Layer, request, cancellationToken).ConfigureAwait(false);
            return OutcomeOf(receipt);
        }
        catch (HonuaException error)
        {
            // An error without a server response says that the caller cannot know whether the edit was applied.
            return error.HttpStatus is null && error.FailureKind is HonuaFailureKind.Unavailable or HonuaFailureKind.Unknown
                ? "unknown"
                : "failed";
        }
    }

    private static async Task<string> AddFromQueueAsync(ScenarioRun run, FeatureEditFeature edit, CancellationToken cancellationToken)
    {
        var isKeyed = run.Case.Text("key") == "supplied";
        var offline = new OfflineLayer(run.Clients, Layer, new OfflineSettings
        {
            EditTransport = isKeyed ? FeatureProtocolIds.Grpc : FeatureProtocolIds.GeoServicesFeatureService,
            Engine = new OfflineSyncEngineOptions { RetryDelay = TimeSpan.Zero, RequireIdempotentEdits = isKeyed }
        });
        await offline.QueueAddAsync(edit, cancellationToken).ConfigureAwait(false);
        await offline.DrainUntilEmptyAsync(cancellationToken).ConfigureAwait(false);
        var conflicts = await offline.ConflictsAsync(cancellationToken).ConfigureAwait(false);
        return offline.Queue.Rejected.Count > 0 ? "failed"
            : offline.Queue.UnsentCount == 0 ? "applied"
            : conflicts.Any(conflict => conflict.Error?.CommitUnknown ?? false) ? "unknown"
            : "failed";
    }

    private static string OutcomeOf(FeatureEditResponse receipt)
        => receipt.Succeeded ? "applied"
            : (receipt.Error?.CommitUnknown ?? false) || receipt.AddResults.Any(result => result.Error?.CommitUnknown ?? false) ? "unknown"
            : "failed";
}
