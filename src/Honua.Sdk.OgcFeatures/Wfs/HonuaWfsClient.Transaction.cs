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
        var operations = BuildSharedEditOperations(typeName, request, out var updateIds, out var deleteIds);
        if (operations.Count == 0)
        {
            return new FeatureEditResponse { ProviderName = ProviderName };
        }

        var txResponse = await TransactionAsync(
            new WfsTransactionRequest
            {
                Operations = operations,
                RollbackOnFailure = request.RollbackOnFailure,
            },
            cancellationToken).ConfigureAwait(false);

        return MapTransactionToFeatureEditResponse(txResponse, request.Adds.Count, updateIds, deleteIds);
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

    private static List<WfsTransactionOperation> BuildSharedEditOperations(
        string typeName,
        FeatureEditRequest request,
        out List<string> updateIds,
        out List<string> deleteIds)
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

        updateIds = [];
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

        deleteIds = BuildDeleteResourceIds(typeName, request);
        for (var i = 0; i < deleteIds.Count; i++)
        {
            operations.Add(new WfsDeleteOperation
            {
                TypeName = typeName,
                Handle = $"delete-{i}",
                ResourceId = deleteIds[i],
            });
        }

        return operations;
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
            return string.Format(CultureInfo.InvariantCulture, "{0}.{1}", typeName, objectId.Value);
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
        List<string> updateIds,
        List<string> deleteIds)
    {
        var receiptsByHandle = response.OperationResults
            .Where(static r => !string.IsNullOrEmpty(r.Handle))
            .ToDictionary(static r => r.Handle!, StringComparer.Ordinal);

        return new FeatureEditResponse
        {
            ProviderName = ProviderName,
            AddResults = MapAddResults(response, addCount, receiptsByHandle),
            UpdateResults = MapTargetedResults("update-", updateIds, receiptsByHandle),
            DeleteResults = MapTargetedResults("delete-", deleteIds, receiptsByHandle),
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

            var inserted = response.InsertedFeatures.FirstOrDefault(f => string.Equals(f.Handle, handle, StringComparison.Ordinal))
                ?? (i < response.InsertedFeatures.Count ? response.InsertedFeatures[i] : null);
            results.Add(new FeatureEditResult { Id = inserted?.ResourceId, Succeeded = true });
        }

        return results;
    }

    private static List<FeatureEditResult> MapTargetedResults(
        string prefix,
        List<string> targetIds,
        Dictionary<string, WfsTransactionOperationReceipt> receipts)
    {
        var results = new List<FeatureEditResult>(targetIds.Count);
        for (var i = 0; i < targetIds.Count; i++)
        {
            var handle = $"{prefix}{i}";
            if (receipts.TryGetValue(handle, out var receipt))
            {
                results.Add(ToFeatureEditResult(receipt, receipt.ResourceId ?? targetIds[i]));
                continue;
            }

            results.Add(new FeatureEditResult { Id = targetIds[i], Succeeded = true });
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
