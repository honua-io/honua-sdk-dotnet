// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Admin.Catalog;

namespace Honua.Sdk.AI.Internal;

internal readonly record struct NativeToolInput(
    IReadOnlyDictionary<string, JsonElement> Arguments,
    int MaxFeatures);

internal static class HonuaNativeToolDispatch
{
    internal static async Task<DispatchOutcome> QueryViaSourceAsync(
        IHonuaSource source,
        NativeToolInput input,
        CancellationToken cancellationToken)
    {
        var page = await source.QueryAsync(BuildSourceQuery(input), cancellationToken).ConfigureAwait(false);
        return BuildFeatureOutcome(page, input.MaxFeatures);
    }

    internal static async Task<DispatchOutcome> QueryViaClientAsync(
        IHonuaFeatureQueryClient client,
        NativeToolInput input,
        CancellationToken cancellationToken)
    {
        var page = await client.QueryAsync(BuildFeatureQueryRequest(input), cancellationToken).ConfigureAwait(false);
        return BuildFeatureOutcome(page, input.MaxFeatures);
    }

    internal static DispatchOutcome DescribeViaDescriptor(SourceDescriptor descriptor, int layerId)
    {
        var schema = descriptor.Schema;
        var payload = new LayerInfoPayload
        {
            Id = descriptor.Locator.LayerId ?? layerId,
            Name = descriptor.Id,
            GeometryType = schema?.GeometryType.ToString(),
            ObjectIdField = schema?.ObjectIdField ?? schema?.PrimaryKey,
            Capabilities = descriptor.Capabilities.Count > 0 ? string.Join(",", descriptor.Capabilities) : null,
            Fields = (schema?.Fields ?? []).Select(static f => new LayerFieldPayload
            {
                Name = f.Name,
                Type = f.Type ?? string.Empty,
                Alias = f.Alias,
                Nullable = f.Nullable,
            }).ToArray(),
        };
        return new DispatchOutcome
        {
            Data = JsonSerializer.SerializeToElement(payload, HonuaAgentJsonContext.Default.LayerInfoPayload),
        };
    }

    internal static async Task<DispatchOutcome> SearchViaCatalogAsync(
        IHonuaCatalogClient client,
        NativeToolInput input,
        CancellationToken cancellationToken)
    {
        var query = HonuaToolArgParser.RequireString(input.Arguments, "query");
        var start = HonuaToolArgParser.OptionalPositiveInt(input.Arguments, "start", 1);
        var num = Math.Min(HonuaToolArgParser.OptionalPositiveInt(input.Arguments, "num", 25), input.MaxFeatures);
        var result = await client.SearchAsync(
            new CatalogQueryOptions { Query = query, Offset = start - 1, Limit = num },
            cancellationToken).ConfigureAwait(false);

        var truncated = result.Items.Count > input.MaxFeatures;
        var bounded = result.Items.Take(input.MaxFeatures).Select(static item => new PortalSearchEntryPayload
        {
            Id = item.Id,
            Title = item.Name,
            Type = item.Kind.ToString(),
            Owner = item.Owner ?? string.Empty,
            Access = "catalog",
            Snippet = item.Description,
            Tags = item.Tags,
        }).ToArray();

        var payload = new PortalSearchPayload
        {
            Query = query,
            Total = result.TotalCount,
            Start = start,
            Num = bounded.Length,
            NextStart = result.NextOffset is { } next ? next + 1 : -1,
            Results = bounded,
        };
        return new DispatchOutcome
        {
            Data = JsonSerializer.SerializeToElement(payload, HonuaAgentJsonContext.Default.PortalSearchPayload),
            Truncated = truncated,
        };
    }

    private static SourceQuery BuildSourceQuery(NativeToolInput input)
    {
        var outFields = HonuaToolArgParser.OptionalStringList(input.Arguments, "out_fields");
        var outSr = HonuaToolArgParser.OptionalPositiveIntNullable(input.Arguments, "out_sr");
        return new SourceQuery
        {
            Where = HonuaToolArgParser.OptionalString(input.Arguments, "where") ?? "1=1",
            OutFields = outFields is { Count: > 0 } ? outFields : null,
            ReturnGeometry = HonuaToolArgParser.OptionalBool(input.Arguments, "return_geometry") ?? false,
            Limit = Math.Min(HonuaToolArgParser.OptionalPositiveInt(input.Arguments, "limit", input.MaxFeatures), input.MaxFeatures),
            Offset = HonuaToolArgParser.OptionalNonNegativeInt(input.Arguments, "offset"),
            OutputCrs = outSr is { } wkid ? $"EPSG:{wkid.ToString(CultureInfo.InvariantCulture)}" : null,
        };
    }

    private static FeatureQueryRequest BuildFeatureQueryRequest(NativeToolInput input)
    {
        var query = BuildSourceQuery(input);
        return new FeatureQueryRequest
        {
            Source = new FeatureSource
            {
                ServiceId = HonuaToolArgParser.RequireString(input.Arguments, "service_id"),
                LayerId = HonuaToolArgParser.RequireNonNegativeInt(input.Arguments, "layer_id"),
            },
            Filter = query.Where,
            OutFields = query.OutFields,
            ReturnGeometry = query.ReturnGeometry,
            Limit = query.Limit,
            Offset = query.Offset,
            OutputCrs = query.OutputCrs,
        };
    }

    private static DispatchOutcome BuildFeatureOutcome(FeatureQueryResult page, int maxFeatures)
    {
        var truncated = page.Features.Count > maxFeatures;
        var bounded = page.Features.Take(maxFeatures)
            .Select(static f => new FeatureItemPayload { Attributes = f.Attributes, Geometry = f.Geometry })
            .ToArray();
        var payload = new QueryFeaturesPayload
        {
            ObjectIdFieldName = page.ObjectIdFieldName,
            Count = bounded.Length,
            ExceededTransferLimit = page.HasMoreResults || truncated,
            Features = bounded,
        };
        return new DispatchOutcome
        {
            Data = JsonSerializer.SerializeToElement(payload, HonuaAgentJsonContext.Default.QueryFeaturesPayload),
            Truncated = truncated,
        };
    }
}
