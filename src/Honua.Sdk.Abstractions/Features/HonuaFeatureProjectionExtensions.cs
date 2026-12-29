// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Honua.Sdk.Abstractions.Features;

/// <summary>Provider-neutral feature query result page with strongly typed projected features.</summary>
public sealed record FeatureQueryResult<T>
{
    /// <summary>Provider name that produced the page.</summary>
    public string ProviderName { get; init; } = string.Empty;

    /// <summary>Projected features returned in this page.</summary>
    public IReadOnlyList<T> Features { get; init; } = [];

    /// <summary>Total matching features when the provider reports it.</summary>
    public long? NumberMatched { get; init; }

    /// <summary>Number of features returned in this page.</summary>
    public int NumberReturned { get; init; }

    /// <summary>Matching object IDs when the provider reports an IDs-only response.</summary>
    public IReadOnlyList<long> ObjectIds { get; init; } = [];

    /// <summary>Matching feature extent when the provider reports an extent-only response.</summary>
    public FeatureBoundingBox? Extent { get; init; }

    /// <summary>Coordinate reference system of the feature geometry, such as <c>EPSG:3857</c>, or null when the server did not state one.</summary>
    public string? Crs { get; init; }

    /// <summary>Whether the provider indicates more results may be available.</summary>
    public bool HasMoreResults { get; init; }

    /// <summary>Provider object ID field name, when available.</summary>
    public string? ObjectIdFieldName { get; init; }
}

/// <summary>AOT-safe generic feature projection extensions over <see cref="FeatureRecord"/> and <see cref="IHonuaSource"/>.</summary>
public static class HonuaFeatureProjectionExtensions
{
    /// <summary>Deserializes a feature record into a strongly typed value using source-generated JSON metadata.</summary>
    public static T Deserialize<T>(this FeatureRecord feature, JsonTypeInfo<T> jsonTypeInfo)
    {
        ArgumentNullException.ThrowIfNull(feature);
        ArgumentNullException.ThrowIfNull(jsonTypeInfo);

        var buffer = new ArrayBufferWriter<byte>(256);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            WriteFeatureObject(writer, feature, jsonTypeInfo);
        }

        return JsonSerializer.Deserialize(buffer.WrittenSpan, jsonTypeInfo)
            ?? throw new JsonException($"Feature record deserialized to null for type '{typeof(T).Name}'.");
    }

    /// <summary>Projects every feature in a result page into a strongly typed value using source-generated JSON metadata.</summary>
    public static FeatureQueryResult<T> Project<T>(this FeatureQueryResult result, JsonTypeInfo<T> jsonTypeInfo)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(jsonTypeInfo);

        var projected = new List<T>(result.Features.Count);
        foreach (var feature in result.Features)
        {
            projected.Add(feature.Deserialize(jsonTypeInfo));
        }

        return new FeatureQueryResult<T>
        {
            ProviderName = result.ProviderName,
            Features = projected,
            NumberMatched = result.NumberMatched,
            NumberReturned = result.NumberReturned,
            ObjectIds = result.ObjectIds,
            Extent = result.Extent,
            Crs = result.Crs,
            HasMoreResults = result.HasMoreResults,
            ObjectIdFieldName = result.ObjectIdFieldName
        };
    }

    /// <summary>Executes a feature query and projects one result page into strongly typed features.</summary>
    public static Task<FeatureQueryResult<T>> QueryAsync<T>(
        this IHonuaSource source,
        JsonTypeInfo<T> jsonTypeInfo,
        CancellationToken cancellationToken = default)
        => source.QueryAsync(null, jsonTypeInfo, cancellationToken);

    /// <summary>Executes a feature query and projects one result page into strongly typed features.</summary>
    public static async Task<FeatureQueryResult<T>> QueryAsync<T>(
        this IHonuaSource source,
        SourceQuery? query,
        JsonTypeInfo<T> jsonTypeInfo,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(jsonTypeInfo);

        var page = await source.QueryAsync(query, cancellationToken).ConfigureAwait(false);
        return page.Project(jsonTypeInfo);
    }

    /// <summary>Executes a feature query and streams strongly typed result pages.</summary>
    public static IAsyncEnumerable<FeatureQueryResult<T>> QueryPagesAsync<T>(
        this IHonuaSource source,
        JsonTypeInfo<T> jsonTypeInfo,
        CancellationToken cancellationToken = default)
        => source.QueryPagesAsync(null, jsonTypeInfo, cancellationToken);

    /// <summary>Executes a feature query and streams strongly typed result pages.</summary>
    public static async IAsyncEnumerable<FeatureQueryResult<T>> QueryPagesAsync<T>(
        this IHonuaSource source,
        SourceQuery? query,
        JsonTypeInfo<T> jsonTypeInfo,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(jsonTypeInfo);

        await foreach (var page in source.QueryPagesAsync(query, cancellationToken).ConfigureAwait(false))
        {
            yield return page.Project(jsonTypeInfo);
        }
    }

    /// <summary>Executes a feature query and streams individual <see cref="FeatureRecord"/> items across pages.</summary>
    public static async IAsyncEnumerable<FeatureRecord> QueryFeaturesAsync(
        this IHonuaSource source,
        SourceQuery? query = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        await foreach (var page in source.QueryPagesAsync(query, cancellationToken).ConfigureAwait(false))
        {
            foreach (var feature in page.Features)
            {
                yield return feature;
            }
        }
    }

    /// <summary>Executes a feature query and streams individual strongly typed features across pages.</summary>
    public static async IAsyncEnumerable<T> QueryFeaturesAsync<T>(
        this IHonuaSource source,
        JsonTypeInfo<T> jsonTypeInfo,
        SourceQuery? query = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(jsonTypeInfo);

        await foreach (var page in source.QueryPagesAsync(query, cancellationToken).ConfigureAwait(false))
        {
            foreach (var feature in page.Features)
            {
                yield return feature.Deserialize(jsonTypeInfo);
            }
        }
    }

    /// <summary>Drains feature query pages into one strongly typed result envelope.</summary>
    public static Task<FeatureQueryResult<T>> QueryAllAsync<T>(
        this IHonuaSource source,
        JsonTypeInfo<T> jsonTypeInfo,
        CancellationToken cancellationToken = default)
        => source.QueryAllAsync(null, jsonTypeInfo, cancellationToken);

    /// <summary>Drains feature query pages into one strongly typed result envelope.</summary>
    public static async Task<FeatureQueryResult<T>> QueryAllAsync<T>(
        this IHonuaSource source,
        SourceQuery? query,
        JsonTypeInfo<T> jsonTypeInfo,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(jsonTypeInfo);

        var all = await source.QueryAllAsync(query, cancellationToken).ConfigureAwait(false);
        return all.Project(jsonTypeInfo);
    }

    private static void WriteFeatureObject<T>(
        Utf8JsonWriter writer,
        FeatureRecord feature,
        JsonTypeInfo<T> jsonTypeInfo)
    {
        writer.WriteStartObject();
        foreach (var attribute in feature.Attributes)
        {
            writer.WritePropertyName(attribute.Key);
            WriteJsonValue(writer, attribute.Value);
        }

        WriteSyntheticId(writer, feature, jsonTypeInfo);
        WriteSyntheticGeometry(writer, feature, jsonTypeInfo);
        writer.WriteEndObject();
    }

    private static void WriteSyntheticId<T>(
        Utf8JsonWriter writer,
        FeatureRecord feature,
        JsonTypeInfo<T> jsonTypeInfo)
    {
        if (feature.Id is null || HasAttributeIgnoreCase(feature.Attributes, "id"))
        {
            return;
        }

        var propertyName = FindTargetPropertyName(jsonTypeInfo, "id");
        if (propertyName is null)
        {
            return;
        }

        if (IsNumeric(jsonTypeInfo, propertyName) &&
            long.TryParse(feature.Id, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var numericId))
        {
            writer.WriteNumber(propertyName, numericId);
            return;
        }

        writer.WriteString(propertyName, feature.Id);
    }

    private static bool IsNumeric(JsonTypeInfo jsonTypeInfo, string propertyName)
    {
        var type = jsonTypeInfo.Properties.First(property => property.Name == propertyName).PropertyType;
        return Type.GetTypeCode(Nullable.GetUnderlyingType(type) ?? type) is >= TypeCode.SByte and <= TypeCode.Decimal && !type.IsEnum;
    }

    private static void WriteSyntheticGeometry<T>(
        Utf8JsonWriter writer,
        FeatureRecord feature,
        JsonTypeInfo<T> jsonTypeInfo)
    {
        if (feature.Geometry is not { ValueKind: not JsonValueKind.Undefined } geometry ||
            HasAttributeIgnoreCase(feature.Attributes, "geometry"))
        {
            return;
        }

        var propertyName = FindTargetPropertyName(jsonTypeInfo, "geometry");
        if (propertyName is not null)
        {
            writer.WritePropertyName(propertyName);
            geometry.WriteTo(writer);
        }
    }

    private static void WriteJsonValue(Utf8JsonWriter writer, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Undefined)
        {
            writer.WriteNullValue();
            return;
        }

        value.WriteTo(writer);
    }

    private static bool HasAttributeIgnoreCase(IReadOnlyDictionary<string, JsonElement> attributes, string target)
    {
        foreach (var key in attributes.Keys)
        {
            if (string.Equals(key, target, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string? FindTargetPropertyName<T>(JsonTypeInfo<T> jsonTypeInfo, string candidateName)
    {
        if (jsonTypeInfo.Kind != JsonTypeInfoKind.Object)
        {
            return null;
        }

        foreach (var property in jsonTypeInfo.Properties)
        {
            if (string.Equals(property.Name, candidateName, StringComparison.OrdinalIgnoreCase))
            {
                return property.Name;
            }
        }

        return null;
    }
}
