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
    private const int DefaultSearchCount = 25;

    internal static HonuaResultLimit ReadQueryLimit(IReadOnlyDictionary<string, JsonElement> arguments, int maxFeatures)
        => HonuaResultLimit.Read(arguments, "limit", (maxFeatures, maxFeatures));

    internal static HonuaResultLimit ReadSearchLimit(IReadOnlyDictionary<string, JsonElement> arguments, int maxFeatures)
        => HonuaResultLimit.Read(arguments, "num", (DefaultSearchCount, maxFeatures));

    internal static async Task<DispatchOutcome> QueryViaSourceAsync(
        IHonuaSource source,
        NativeToolInput input,
        CancellationToken cancellationToken)
    {
        var page = await source.QueryAsync(BuildSourceQuery(input), cancellationToken).ConfigureAwait(false);
        return BuildFeatureOutcome(page, input);
    }

    internal static async Task<DispatchOutcome> QueryViaClientAsync(
        IHonuaFeatureQueryClient client,
        NativeToolInput input,
        CancellationToken cancellationToken)
    {
        var page = await client.QueryAsync(BuildFeatureQueryRequest(input), cancellationToken).ConfigureAwait(false);
        return BuildFeatureOutcome(page, input);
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
            SpatialReference = schema?.SpatialReference,
            Capabilities = descriptor.Capabilities is { } declared ? string.Join(",", declared) : null,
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
        var limit = ReadSearchLimit(input.Arguments, input.MaxFeatures);
        var result = await client.SearchAsync(
            new CatalogQueryOptions { Query = query, Offset = start - 1, Limit = limit.Applied },
            cancellationToken).ConfigureAwait(false);

        var bounded = result.Items.Take(limit.Applied).Select(static item => new PortalSearchEntryPayload
        {
            Id = item.Id,
            Title = item.Name,
            Type = item.Kind.ToString(),
            Owner = string.Empty,
            Access = "catalog",
            Snippet = item.Description,
            ServiceName = item.ServiceName,
            LayerId = item.LayerId,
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
            Truncated = result.NextOffset is not null ? limit.ShortensWhenMoreExist(result.Items.Count) : limit.ShortensReceived(result.Items.Count),
            AppliedLimit = limit.Applied,
        };
    }

    private static SourceQuery BuildSourceQuery(NativeToolInput input)
    {
        var fields = HonuaToolArgParser.OptionalStringList(input.Arguments, "fields");
        var outputCrs = HonuaToolArgParser.OptionalOutputCrs(input.Arguments);
        return new SourceQuery
        {
            Where = HonuaToolArgParser.OptionalString(input.Arguments, "where") ?? "1=1",
            Fields = fields is { Count: > 0 } ? fields : null,
            IncludeGeometry = HonuaToolArgParser.OptionalBool(input.Arguments, "include_geometry") ?? false,
            Limit = ReadQueryLimit(input.Arguments, input.MaxFeatures).Applied,
            Offset = HonuaToolArgParser.OptionalNonNegativeInt(input.Arguments, "offset"),
            OutputCrs = outputCrs?.CrsText,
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
            Fields = query.Fields,
            IncludeGeometry = query.IncludeGeometry,
            Limit = query.Limit,
            Offset = query.Offset,
            OutputCrs = query.OutputCrs,
        };
    }

    private static DispatchOutcome BuildFeatureOutcome(FeatureQueryResult page, NativeToolInput input)
        => BuildFeatureOutcome(
            new QueryFeaturesPayload
            {
                ObjectIdFieldName = page.ObjectIdFieldName,
                ExceededTransferLimit = page.HasMoreResults,
                TotalCount = page.NumberMatched,
                Features = page.Features
                    .Select(static f => new FeatureItemPayload { Attributes = f.Attributes, Geometry = f.Geometry })
                    .ToArray(),
            },
            ReadQueryLimit(input.Arguments, input.MaxFeatures),
            HonuaToolArgParser.OptionalNonNegativeInt(input.Arguments, "offset") ?? 0);

    internal static DispatchOutcome BuildFeatureOutcome(QueryFeaturesPayload received, HonuaResultLimit limit, int offset = 0)
    {
        var bounded = received.Features.Take(limit.Applied).ToArray();
        var exceeded = received.ExceededTransferLimit || received.Features.Count > bounded.Length;
        var payload = new QueryFeaturesPayload
        {
            ObjectIdFieldName = received.ObjectIdFieldName,
            Count = bounded.Length,
            ExceededTransferLimit = exceeded,
            TotalCount = received.TotalCount,
            NextOffset = exceeded && bounded.Length > 0 ? (long)offset + bounded.Length : null,
            Features = bounded,
        };
        return new DispatchOutcome
        {
            Data = JsonSerializer.SerializeToElement(payload, HonuaAgentJsonContext.Default.QueryFeaturesPayload),
            Truncated = received.ExceededTransferLimit ? limit.ShortensWhenMoreExist(received.Features.Count) : limit.ShortensReceived(received.Features.Count),
            AppliedLimit = limit.Applied,
        };
    }
}
