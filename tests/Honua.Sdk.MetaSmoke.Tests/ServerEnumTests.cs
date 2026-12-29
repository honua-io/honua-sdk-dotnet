// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Honua.Sdk.Abstractions.Console;
using Honua.Sdk.Abstractions.Environments;
using Honua.Sdk.Scenes;
using Honua.Sdk.Spec.Models;
using Honua.Sdk.Abstractions.Serialization;
using Honua.Sdk.Admin.Models;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests;

public sealed class ServerEnumTests
{
    private static readonly HashSet<Type> NeverSentByTheServer =
    [
        typeof(DatasetImportLoadMode),
        typeof(HonuaCertificateValidationStatus),
        typeof(HonuaClientCertificateReferenceKind),
        typeof(HonuaConsoleRouteAccess),
        typeof(HonuaEnvironmentAuthMode),
        typeof(HonuaSceneAssetSessionStatus),
        typeof(HonuaSceneCredentialTransportKind),
        typeof(SpecCacheMode),
    ];

    public static TheoryData<Type> ServerEnums =>
        [.. NamedEnums().Where(type => ConverterOf(type) == typeof(HonuaStringEnumConverter<>))];

    [Theory]
    [MemberData(nameof(ServerEnums))]
    public void ValueFromALaterServer_ReadsAsUnknown(Type type)
    {
        var unknown = Enum.Parse(type, "Unknown");

        Assert.Equal(unknown, JsonSerializer.Deserialize("\"a value from a later server\"", type));
        Assert.Equal(unknown, JsonSerializer.Deserialize("4711", type));
    }

    [Theory]
    [MemberData(nameof(ServerEnums))]
    public void KnownValue_RoundTrips(Type type)
    {
        foreach (var value in Enum.GetValues(type))
        {
            Assert.Equal(value, JsonSerializer.Deserialize(JsonSerializer.Serialize(value, type), type));
        }
    }

    [Theory]
    [InlineData(typeof(DatasetFileFormat), "GeoJson,Shapefile,GeoPackage,Gpx,Kml,Gml,Wkt,Csv,Unknown,FileGdb,FlatGeobuf,GeoParquet,GeoServicesJson,Wkb")]
    [InlineData(typeof(DatasetImportGeometryValidityMode), "Accept,Strict,Repair")]
    [InlineData(typeof(DatasetImportStatus), "Queued,Processing,Completed,Failed,Cancelled")]
    [InlineData(typeof(DatasetImportValidationSeverity), "Error,Warning")]
    [InlineData(typeof(GeoservicesImportStatus), "Queued,Discovering,RetrievingFeatures,CreatingTable,InsertingFeatures,Publishing,CopyingAttachments,Validating,Completed,NeedsReview,Failed,Cancelled")]
    [InlineData(typeof(LayerExportJobStatus), "Queued,Processing,Completed,Failed,Cancelled")]
    [InlineData(typeof(LayerPublishJobState), "Queued,Processing,Completed,Failed,Cancelled")]
    [InlineData(typeof(SpecApplyEventKind), "Queued,Running,Cached,Succeeded,Failed,Skipped,Warning,ApplyStarted,ApplyCompleted,ApplyCancelled")]
    [InlineData(typeof(SpecDiagnosticSeverity), "Info,Warning,Error")]
    [InlineData(typeof(SpecResourceKind), "Compute,Report,Dataset,Service,App")]
    public void NumberFromTheServer_ReadsAsTheServersValue(Type type, string serverNames)
    {
        var read = serverNames.Split(',').Select((_, number) => $"{JsonSerializer.Deserialize($"{number}", type)}");

        Assert.Equal(serverNames, string.Join(',', read));
    }

    [Fact]
    public void EveryNamedEnumFromTheServer_AcceptsUnknownValues()
    {
        var strict = NamedEnums().Where(type => ConverterOf(type) == typeof(JsonStringEnumConverter<>))
            .Concat(EnumsNamedByTheirContext().Where(type => ConverterOf(type) is null));

        Assert.Empty(strict.Except(NeverSentByTheServer));
    }

    // These contexts write a project file and models already read from gRPC messages, not replies of the server.
    private static readonly HashSet<string> OtherContexts = ["FieldProjectPackageJsonContext", "HonuaSceneGrpcJsonContext"];

    private static IEnumerable<Type> EnumsNamedByTheirContext()
    {
        var pending = new Queue<Type>(SdkTypes(assembly => assembly.GetTypes())
            .Where(type => type.GetCustomAttribute<JsonSourceGenerationOptionsAttribute>()?.UseStringEnumConverter == true && !OtherContexts.Contains(type.Name))
            .SelectMany(context => context.GetCustomAttributesData()
                .Where(attribute => attribute.AttributeType == typeof(JsonSerializableAttribute))
                .Select(attribute => (Type)attribute.ConstructorArguments[0].Value!)));
        var seen = new HashSet<Type>();
        while (pending.TryDequeue(out var type))
        {
            if (!seen.Add(type))
            {
                continue;
            }

            foreach (var part in type.GenericTypeArguments.Append(type.GetElementType()).OfType<Type>()
                .Concat(SdkAssemblies.Contains(type.Assembly) ? type.GetProperties().Select(property => property.PropertyType) : []))
            {
                pending.Enqueue(part);
            }
        }

        return seen.Where(type => type.IsEnum);
    }

    private static IEnumerable<Type> NamedEnums() =>
        SdkTypes(assembly => assembly.GetExportedTypes()).Where(type => type.IsEnum && ConverterOf(type) is not null);

    private static IEnumerable<Type> SdkTypes(Func<Assembly, Type[]> typesOf) => SdkAssemblies.SelectMany(typesOf).Distinct();

    private static readonly Assembly[] SdkAssemblies = [..
        Directory.GetFiles(AppContext.BaseDirectory, "Honua.Sdk*.dll")
            .Where(path => !path.EndsWith("Tests.dll", StringComparison.Ordinal))
            .Select(Assembly.LoadFrom)];

    private static Type? ConverterOf(Type type) =>
        type.GetCustomAttribute<JsonConverterAttribute>()?.ConverterType is { IsGenericType: true } converter
            ? converter.GetGenericTypeDefinition()
            : null;
}
