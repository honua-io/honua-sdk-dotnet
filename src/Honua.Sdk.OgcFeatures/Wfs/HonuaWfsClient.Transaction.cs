// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.OgcFeatures.Wfs.Exceptions;
using Honua.Sdk.OgcFeatures.Wfs.Models;
using Honua.Sdk.OgcFeatures.Wfs.Parsing;

namespace Honua.Sdk.OgcFeatures.Wfs;

public sealed partial class HonuaWfsClient
{
    private const long MaxTransactionResponseBytes = 16L * 1024 * 1024;
    private const string DefaultGeoJsonCrs = "http://www.opengis.net/def/crs/OGC/1.3/CRS84";

    /// <summary>Executes a typed WFS-T 2.0 transaction containing Insert, Update, and Delete operations.</summary>
    public Task<WfsTransactionResponse> TransactionAsync(
        WfsTransactionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var xml = WfsTransactionXmlBuilder.Build(request);
        var endpoint = request.RollbackOnFailure ? "/wfs" : "/wfs?rollbackOnFailure=false";
        return SendTransactionXmlAsync(endpoint, xml, cancellationToken);
    }

    /// <summary>Submits a raw WFS-T XML transaction payload and parses the server's <c>TransactionResponse</c>.</summary>
    public Task<WfsTransactionResponse> SendRawTransactionAsync(
        string transactionXml,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(transactionXml);
        return SendTransactionXmlAsync("/wfs", transactionXml, cancellationToken);
    }

    private async Task<WfsTransactionResponse> SendTransactionXmlAsync(
        string endpoint,
        string xml,
        CancellationToken cancellationToken)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, CreateRequestUri(endpoint))
        {
            Content = new StringContent(xml, Encoding.UTF8, "application/xml"),
        };
        httpRequest.Headers.Accept.ParseAdd("application/xml");

        using var response = await _httpClient
            .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        var read = await BoundedHttpContentReader
            .TryReadStringAsync(response.Content, MaxTransactionResponseBytes, cancellationToken)
            .ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw new HonuaWfsException(
                response.StatusCode,
                $"WFS-T transaction response exceeded maximum allowed size of {MaxTransactionResponseBytes} bytes.");
        }

        var body = read.Text ?? string.Empty;
        await EnsureSuccessAsync(response, body).ConfigureAwait(false);

        try
        {
            return WfsTransactionResponseParser.Parse(body);
        }
        catch (InvalidDataException ex)
        {
            throw new HonuaWfsException(response.StatusCode, ex.Message, body);
        }
    }

    private async Task<FeatureEditResponse> ApplyWfsEditsAsync(
        FeatureEditRequest request,
        CancellationToken cancellationToken)
    {
        ValidateSharedEditRequest(request);
        var typeName = request.Source.TypeName!;
        var plan = BuildSharedEditOperations(typeName, request);
        if (plan.Operations.Count == 0)
        {
            return new FeatureEditResponse { ProviderName = ProviderName };
        }

        var txRequest = await BuildWfsTransactionRequestAsync(typeName, plan, cancellationToken)
            .ConfigureAwait(false);
        var txResponse = await TransactionAsync(txRequest, cancellationToken).ConfigureAwait(false);

        return MapTransactionToFeatureEditResponse(txResponse, request.Adds.Count, plan);
    }

    private async Task<WfsTransactionRequest> BuildWfsTransactionRequestAsync(
        string typeName,
        SharedEditPlan plan,
        CancellationToken cancellationToken)
    {
        var (sourcePrefix, _) = WfsTransactionXmlBuilder.SplitTypeName(typeName);
        var needsNamespace = sourcePrefix is not null && !string.Equals(sourcePrefix, "honua", StringComparison.Ordinal);
        var hasGeometry = plan.Operations.Any(static op =>
            op is WfsInsertOperation { Geometry: not null } or WfsUpdateOperation { Geometry: not null });

        if (!needsNamespace && !hasGeometry)
        {
            return new WfsTransactionRequest
            {
                SrsName = DefaultGeoJsonCrs,
                Operations = plan.Operations,
                RollbackOnFailure = plan.RollbackOnFailure,
            };
        }

        var schema = await DescribeFeatureTypeAsync(typeName, cancellationToken).ConfigureAwait(false);
        var geometryProperty = ResolveGeometryPropertyName(schema);
        var operations = geometryProperty is null
            ? plan.Operations
            : ApplyGeometryPropertyName(plan.Operations, geometryProperty);

        var baseRequest = new WfsTransactionRequest
        {
            SrsName = DefaultGeoJsonCrs,
            Operations = operations,
            RollbackOnFailure = plan.RollbackOnFailure,
        };

        if (!needsNamespace)
        {
            return baseRequest;
        }

        if (string.IsNullOrWhiteSpace(schema.TargetNamespace))
        {
            throw new InvalidOperationException(
                $"WFS DescribeFeatureType for '{typeName}' did not declare a targetNamespace required for WFS-T.");
        }

        return baseRequest with
        {
            FeatureNamespacePrefix = sourcePrefix!,
            FeatureNamespaceUri = schema.TargetNamespace,
        };
    }

    private static string? ResolveGeometryPropertyName(WfsFeatureTypeSchema schema)
        => schema.Properties
            .FirstOrDefault(static p =>
                !string.IsNullOrWhiteSpace(p.Name)
                && p.Type.Contains("gml:", StringComparison.OrdinalIgnoreCase))
            ?.Name;

    private static List<WfsTransactionOperation> ApplyGeometryPropertyName(
        List<WfsTransactionOperation> operations,
        string geometryPropertyName)
    {
        var updated = new List<WfsTransactionOperation>(operations.Count);
        foreach (var op in operations)
        {
            updated.Add(op switch
            {
                WfsInsertOperation { Geometry: not null } insert => insert with { GeometryPropertyName = geometryPropertyName },
                WfsUpdateOperation { Geometry: not null } update => update with { GeometryPropertyName = geometryPropertyName },
                _ => op,
            });
        }

        return updated;
    }

    private static void ValidateSharedEditRequest(FeatureEditRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Patches.Count > 0)
        {
            throw new NotSupportedException("WFS-T transactions do not support partial JSON Merge Patch operations.");
        }

        if (request.ValidateOnly)
        {
            throw new NotSupportedException("WFS-T transactions do not support validate-only execution.");
        }

        if (string.IsNullOrWhiteSpace(request.Source.TypeName))
        {
            throw new ArgumentException("A WFS type name is required for WFS-T feature edits.", nameof(request));
        }
    }

    private sealed record SharedEditPlan(
        List<WfsTransactionOperation> Operations,
        List<string> UpdateIds,
        List<string> DeleteIds,
        bool RollbackOnFailure);

    private readonly record struct TargetedEditGroup(
        string HandlePrefix,
        List<string> TargetIds,
        int? CommittedCount);

    private static SharedEditPlan BuildSharedEditOperations(
        string typeName,
        FeatureEditRequest request)
    {
        var operations = new List<WfsTransactionOperation>();
        for (var i = 0; i < request.Adds.Count; i++)
        {
            var feature = request.Adds[i];
            operations.Add(new WfsInsertOperation
            {
                TypeName = typeName,
                Handle = $"add-{i}",
                Properties = feature.Attributes,
                Geometry = ParseSharedGeometry(feature.Geometry),
            });
        }

        var updateIds = new List<string>(request.Updates.Count);
        for (var i = 0; i < request.Updates.Count; i++)
        {
            var feature = request.Updates[i];
            var rid = ResolveSharedFeatureId(typeName, feature.Id, feature.ObjectId);
            updateIds.Add(rid);
            operations.Add(new WfsUpdateOperation
            {
                TypeName = typeName,
                Handle = $"update-{i}",
                ResourceId = rid,
                Properties = feature.Attributes,
                Geometry = ParseSharedGeometry(feature.Geometry),
            });
        }

        var deleteIds = BuildDeleteResourceIds(typeName, request);
        for (var i = 0; i < deleteIds.Count; i++)
        {
            operations.Add(new WfsDeleteOperation
            {
                TypeName = typeName,
                Handle = $"delete-{i}",
                ResourceId = deleteIds[i],
            });
        }

        return new SharedEditPlan(operations, updateIds, deleteIds, request.RollbackOnFailure);
    }

    private static List<string> BuildDeleteResourceIds(string typeName, FeatureEditRequest request)
    {
        var ids = new List<string>(request.DeleteIds.Count + request.DeleteObjectIds.Count);
        foreach (var id in request.DeleteIds)
        {
            ids.Add(ResolveSharedFeatureId(typeName, id, objectId: null));
        }

        foreach (var objectId in request.DeleteObjectIds)
        {
            ids.Add(ResolveSharedFeatureId(typeName, id: null, objectId));
        }

        return ids;
    }

    private static string ResolveSharedFeatureId(string typeName, string? id, long? objectId)
    {
        if (!string.IsNullOrWhiteSpace(id))
        {
            return id;
        }

        if (objectId.HasValue)
        {
            var (_, localType) = WfsTransactionXmlBuilder.SplitTypeName(typeName);
            return string.Format(CultureInfo.InvariantCulture, "{0}.{1}", localType, objectId.Value);
        }

        throw new ArgumentException("WFS-T updates and deletes require a feature Id or ObjectId.");
    }

    private static GeoJsonGeometry? ParseSharedGeometry(JsonElement? geometry)
    {
        if (geometry is null || geometry.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        return JsonSerializer.Deserialize(geometry.Value.GetRawText(), WfsJsonContext.Default.GeoJsonGeometry);
    }

    private FeatureEditResponse MapTransactionToFeatureEditResponse(
        WfsTransactionResponse response,
        int addCount,
        SharedEditPlan plan)
    {
        var receiptsByHandle = response.OperationResults
            .Where(static r => !string.IsNullOrEmpty(r.Handle))
            .ToDictionary(static r => r.Handle!, StringComparer.Ordinal);

        return new FeatureEditResponse
        {
            ProviderName = ProviderName,
            AddResults = MapAddResults(response, addCount, receiptsByHandle),
            UpdateResults = MapTargetedResults(new TargetedEditGroup("update-", plan.UpdateIds, response.ReportedUpdatedOrReplaced), receiptsByHandle),
            DeleteResults = MapTargetedResults(new TargetedEditGroup("delete-", plan.DeleteIds, response.ReportedDeleted), receiptsByHandle),
        };
    }

    private static List<FeatureEditResult> MapAddResults(
        WfsTransactionResponse response,
        int addCount,
        Dictionary<string, WfsTransactionOperationReceipt> receipts)
    {
        var results = new List<FeatureEditResult>(addCount);
        for (var i = 0; i < addCount; i++)
        {
            var handle = $"add-{i}";
            if (receipts.TryGetValue(handle, out var receipt))
            {
                results.Add(ToFeatureEditResult(receipt, receipt.ResourceId));
                continue;
            }

            var matched = response.InsertedFeatures.FirstOrDefault(f => string.Equals(f.Handle, handle, StringComparison.Ordinal));
            if (matched is not null)
            {
                results.Add(new FeatureEditResult { Id = matched.ResourceId, Succeeded = true });
                continue;
            }

            if (response.ReportedInserted is null || response.ReportedInserted.Value >= addCount)
            {
                var positional = i < response.InsertedFeatures.Count ? response.InsertedFeatures[i] : null;
                results.Add(new FeatureEditResult { Id = positional?.ResourceId, Succeeded = true });
                continue;
            }

            var unattributedIds = response.InsertedFeatures.Count > 0
                ? $" Unattributed server IDs: {string.Join(", ", response.InsertedFeatures.Select(static f => f.ResourceId))}."
                : string.Empty;
            results.Add(new FeatureEditResult
            {
                Succeeded = false,
                Error = new FeatureEditError
                {
                    Message = $"WFS-T transaction inserted {response.ReportedInserted.Value} of {addCount} features without per-feature receipts.{unattributedIds}",
                },
            });
        }

        return results;
    }

    private static List<FeatureEditResult> MapTargetedResults(
        TargetedEditGroup group,
        Dictionary<string, WfsTransactionOperationReceipt> receipts)
    {
        var results = new List<FeatureEditResult>(group.TargetIds.Count);
        for (var i = 0; i < group.TargetIds.Count; i++)
        {
            var handle = $"{group.HandlePrefix}{i}";
            if (receipts.TryGetValue(handle, out var receipt))
            {
                results.Add(ToFeatureEditResult(receipt, receipt.ResourceId ?? group.TargetIds[i]));
                continue;
            }

            if (group.CommittedCount is null || group.CommittedCount.Value >= group.TargetIds.Count)
            {
                results.Add(new FeatureEditResult { Id = group.TargetIds[i], Succeeded = true });
                continue;
            }

            results.Add(new FeatureEditResult
            {
                Id = group.TargetIds[i],
                Succeeded = false,
                Error = new FeatureEditError
                {
                    Message = $"WFS-T transaction applied {group.CommittedCount.Value} of {group.TargetIds.Count} operations without per-feature receipts.",
                },
            });
        }

        return results;
    }

    private static FeatureEditResult ToFeatureEditResult(WfsTransactionOperationReceipt receipt, string? id)
    {
        var succeeded = receipt.CommitState == WfsTransactionCommitState.Committed;
        return new FeatureEditResult
        {
            Id = id,
            Succeeded = succeeded,
            Error = succeeded ? null : new FeatureEditError { Message = receipt.ErrorMessage ?? "WFS-T operation failed." },
        };
    }
}
