// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Geometry;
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
        var plan = BuildSharedEditOperations(typeName, request);
        if (plan.Operations.Count == 0)
        {
            return new FeatureEditResponse { ProviderName = ProviderName };
        }

        var txRequest = await BuildWfsTransactionRequestAsync(typeName, plan, cancellationToken)
            .ConfigureAwait(false);
        var txResponse = await TransactionAsync(txRequest, cancellationToken).ConfigureAwait(false);

        return MapTransactionToFeatureEditResponse(txResponse, request, plan);
    }

    private async Task<WfsTransactionRequest> BuildWfsTransactionRequestAsync(
        string typeName,
        SharedEditPlan plan,
        CancellationToken cancellationToken)
    {
        var (sourcePrefix, _) = WfsTransactionXmlBuilder.SplitTypeName(typeName);
        var needsNamespace = sourcePrefix is not null and not WfsTransactionXmlBuilder.DefaultNamespacePrefix;
        var hasGeometry = plan.Operations.Any(static op =>
            op is WfsInsertOperation { Geometry: not null } or WfsUpdateOperation { Geometry: not null } or WfsUpdateOperation { ClearsGeometry: true });

        if (!needsNamespace && !hasGeometry)
        {
            return new WfsTransactionRequest
            {
                SrsName = CrsName.Crs84Uri,
                Operations = plan.Operations,
                RollbackOnFailure = plan.RollbackOnFailure,
            };
        }

        var schema = await DescribeFeatureTypeAsync(typeName, cancellationToken).ConfigureAwait(false);
        var operations = ApplyGeometryPropertyName(plan.Operations, ResolveGeometryPropertyName(schema));

        var baseRequest = new WfsTransactionRequest
        {
            SrsName = CrsName.Crs84Uri,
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

    private static string ResolveGeometryPropertyName(WfsFeatureTypeSchema schema)
        => schema.Properties
            .FirstOrDefault(static p =>
                !string.IsNullOrWhiteSpace(p.Name)
                && p.Type.Contains("gml:", StringComparison.OrdinalIgnoreCase))
            ?.Name ?? "geom";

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
                WfsUpdateOperation { ClearsGeometry: true } update => update with
                {
                    Properties = new Dictionary<string, JsonElement>(update.Properties) { [geometryPropertyName] = JsonElement.Parse("null") },
                },
                _ => op,
            });
        }

        return updated;
    }

    private static void ValidateSharedEditRequest(FeatureEditRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.ThrowIfValidateOnly("WFS-T transactions");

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
                ClearsGeometry = feature.Geometry is { ValueKind: JsonValueKind.Null },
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
            // The server names a feature "<namespace prefix>.<type>.<object ID>", without the prefix in its default
            // namespace, and also accepts the bare object ID.
            var (prefix, localType) = WfsTransactionXmlBuilder.SplitTypeName(typeName);
            return prefix is null or WfsTransactionXmlBuilder.DefaultNamespacePrefix
                ? objectId.Value.ToString(CultureInfo.InvariantCulture)
                : string.Create(CultureInfo.InvariantCulture, $"{prefix}.{localType}.{objectId.Value}");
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
}
