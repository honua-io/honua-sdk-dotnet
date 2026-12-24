// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.MetaSmoke.Tests.Failures;

namespace Honua.Sdk.MetaSmoke.Tests.Routes;

/// <summary>Builds arguments that make a client method send its request, with every optional value set or left out.</summary>
internal sealed class SampleArguments(string serviceId, bool setOptionalValues, CancellationToken cancellationToken)
{
    private const int DeepestObject = 5;

    private static readonly Dictionary<Type, object> Scalars = new()
    {
        [typeof(string)] = "sample",
        [typeof(bool)] = true,
        [typeof(Uri)] = RestClientHost.BaseAddress,
        [typeof(Guid)] = Guid.Parse("0b8f8f0e-3f0f-4d6e-9a53-0d6f5c1f2a11"),
        [typeof(DateTimeOffset)] = new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero),
        [typeof(DateTime)] = new DateTime(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc),
        [typeof(DateOnly)] = new DateOnly(2030, 1, 2),
        [typeof(TimeSpan)] = TimeSpan.FromSeconds(1),
        [typeof(JsonElement)] = JsonElement.Parse("""{"sample":1}"""),
        [typeof(JsonDocument)] = JsonDocument.Parse("""{"sample":1}"""),
        [typeof(ReadOnlyMemory<byte>)] = new ReadOnlyMemory<byte>([1, 2, 3]),
        [typeof(byte[])] = new byte[] { 1, 2, 3 },
        [typeof(object)] = "sample",
    };

    // The locator, routing service and image format that a client uses when the caller names none.
    private static readonly string[] ClientDefaults = ["World", "Routing", "jpeg"];

    public static bool IsValue(string segment) =>
        segment.Split(',', 'x').All(part => double.TryParse(part, CultureInfo.InvariantCulture, out _))
        || Scalars.Values.Concat(Named.Values).Concat(ClientDefaults).Any(value => string.Equals(segment, $"{value}", StringComparison.OrdinalIgnoreCase));

    private static readonly Dictionary<string, object> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        ["artifactSet"] = "all",
        ["closestFacilityLayerName"] = "ClosestFacility",
        ["connectionId"] = "0b8f8f0e-3f0f-4d6e-9a53-0d6f5c1f2a11",
        ["contentType"] = "image/png",
        ["deleteIds"] = "1",
        ["dpi"] = 150,
        ["entitySet"] = "Features",
        ["id"] = "0b8f8f0e-3f0f-4d6e-9a53-0d6f5c1f2a11",
        ["ifNoneMatch"] = "\"sample\"",
        ["keyPredicate"] = "1,1",
        ["method"] = "POST",
        ["objectIdField"] = "objectid",
        ["originDestinationLayerName"] = "ODCostMatrix",
        ["outputFormat"] = "image/png",
        ["rollbackOnFailure"] = false,
        ["requestJson"] = """{"clientSubmissionId":"sample","formId":"sample","formVersion":1,"idempotencyKey":"sample"}""",
        ["routeLayerName"] = "Route",
        ["serviceAreaLayerName"] = "ServiceArea",
    };

    // Each of these rules out another optional value, or has no meaning on some transports.
    private static readonly HashSet<string> LeftOut = new(StringComparer.OrdinalIgnoreCase)
    {
        "bbox", "bounds", "content", "filePath", "filterLanguage", "filterXml", "forceWrite", "globalId", "path", "rawMapJson", "sourceLayer", "spatialFilter", "timeFilter", "uploadId", "validateOnly",
    };

    // The operation has no parameter for these, or takes one of two.
    private static readonly HashSet<(Type, string)> LeftOutOfRequest =
    [
        (typeof(RasterCoverageStatisticsRequest), nameof(RasterCoverageStatisticsRequest.AreaOfInterest)),
        (typeof(RasterCoverageStatisticsRequest), nameof(RasterCoverageStatisticsRequest.Filter)),
        (typeof(RasterCoverageStatisticsRequest), nameof(RasterCoverageStatisticsRequest.Percentiles)),
        (typeof(RasterCoverageStatisticsRequest), nameof(RasterCoverageStatisticsRequest.ResamplingMethod)),
        (typeof(RasterCoverageStatisticsRequest), nameof(RasterCoverageStatisticsRequest.StatisticTypes)),
    ];

    public object?[] For(MethodInfo method) =>
        [.. method.GetParameters().Select(parameter => parameter.HasDefaultValue && !setOptionalValues && parameter.ParameterType != typeof(CancellationToken)
            ? DefaultOf(parameter)
            : ValueOf(parameter.ParameterType, parameter.Name!, depth: 0))];

    private static object? DefaultOf(ParameterInfo parameter) =>
        parameter.DefaultValue ?? (parameter.ParameterType.IsValueType && Nullable.GetUnderlyingType(parameter.ParameterType) is null
            ? RuntimeHelpers.GetUninitializedObject(parameter.ParameterType)
            : null);

    private object? ValueOf(Type type, string name, int depth)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (Named.TryGetValue(name, out var named) && type.IsInstanceOfType(named))
        {
            return named;
        }

        if (type == typeof(CancellationToken))
        {
            return cancellationToken;
        }

        if (type == typeof(string) && TextFor(name) is { } text)
        {
            return text;
        }

        if (Scalars.TryGetValue(type, out var scalar))
        {
            return scalar;
        }

        if (type.IsEnum)
        {
            return Enum.GetValues(type).GetValue(Enum.GetValues(type).Length > 1 ? 1 : 0);
        }

        if (type.IsPrimitive || type == typeof(decimal))
        {
            return Convert.ChangeType(1, type, CultureInfo.InvariantCulture);
        }

        if (typeof(Stream).IsAssignableFrom(type))
        {
            return new MemoryStream([1, 2, 3]);
        }

        if (type == typeof(Func<Stream>))
        {
            return () => (Stream)new MemoryStream([1, 2, 3]);
        }

        if (typeof(Delegate).IsAssignableFrom(type) || depth > DeepestObject)
        {
            return null;
        }

        return CollectionOf(type, name, depth) ?? ObjectOf(type, depth);
    }

    private string? TextFor(string name) => name.ToUpperInvariant() switch
    {
        "SERVICEID" => serviceId,
        "COUNTRYCODES" => "US",
        var crs when crs.EndsWith("CRS", StringComparison.Ordinal) || crs.EndsWith("SPATIALREFERENCE", StringComparison.Ordinal) => "EPSG:4326",
        var url when url.EndsWith("URL", StringComparison.Ordinal) => RestClientHost.BaseAddress.AbsoluteUri,
        _ => null,
    };

    private object? CollectionOf(Type type, string name, int depth)
    {
        if (!typeof(IEnumerable).IsAssignableFrom(type))
        {
            return null;
        }

        var item = type.IsArray
            ? type.GetElementType()!
            : type.GetInterfaces().Append(type)
                .FirstOrDefault(candidate => candidate.IsGenericType && candidate.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                ?.GenericTypeArguments[0];
        if (item is null)
        {
            return null;
        }

        if (item.IsGenericType && item.GetGenericTypeDefinition() == typeof(KeyValuePair<,>))
        {
            var dictionary = typeof(Dictionary<,>).MakeGenericType(item.GenericTypeArguments);
            var entries = (IDictionary)Activator.CreateInstance(dictionary)!;
            entries.Add(
                ValueOf(item.GenericTypeArguments[0], name, depth + 1)!, ValueOf(item.GenericTypeArguments[1], name, depth + 1));
            return type.IsAssignableFrom(dictionary) ? entries : null;
        }

        // A route needs two stops.
        var values = Array.CreateInstance(item, name.Equals("stops", StringComparison.OrdinalIgnoreCase) ? 2 : 1);
        for (var index = 0; index < values.Length; index++)
        {
            values.SetValue(ValueOf(item, name, depth + 1), index);
        }

        if (type.IsInstanceOfType(values))
        {
            return values;
        }

        return type.GetConstructors()
            .FirstOrDefault(constructor => constructor.GetParameters() is [var only] && only.ParameterType.IsInstanceOfType(values))
            ?.Invoke([values]);
    }

    private object? ObjectOf(Type type, int depth)
    {
        if (type.IsAbstract)
        {
            type = type.Assembly.GetExportedTypes()
                .Where(candidate => !candidate.IsAbstract && type.IsAssignableFrom(candidate) && !candidate.ContainsGenericParameters)
                .OrderBy(candidate => candidate.FullName, StringComparer.Ordinal)
                .FirstOrDefault() ?? type;
        }

        var constructor = type.IsAbstract
            ? null
            : type.GetConstructors().OrderBy(candidate => candidate.GetParameters().Length).FirstOrDefault();
        if (constructor is null && !type.IsValueType)
        {
            return null;
        }

        var value = constructor is null
            ? Activator.CreateInstance(type)!
            : constructor.Invoke([.. constructor.GetParameters().Select(parameter => ValueOf(parameter.ParameterType, parameter.Name!, depth + 1))]);
        foreach (var property in type.GetProperties().Where(property => property.SetMethod?.IsPublic == true && ShouldSet(property)))
        {
            property.SetValue(value, ValueOf(property.PropertyType, property.Name, depth + 1));
        }

        return value;
    }

    private bool ShouldSet(PropertyInfo property) =>
        property.GetIndexParameters().Length == 0
        && (property.IsDefined(typeof(RequiredMemberAttribute)) || property.PropertyType == typeof(FeatureSource) || property.DeclaringType == typeof(FeatureSource)
            || (setOptionalValues && !LeftOut.Contains(property.Name) && !LeftOutOfRequest.Contains((property.DeclaringType!, property.Name))));
}
