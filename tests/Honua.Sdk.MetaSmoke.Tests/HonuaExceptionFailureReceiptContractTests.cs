// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Reflection;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Auth;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Catalogs.Records.Exceptions;
using Honua.Sdk.Catalogs.Stac.Exceptions;
using Honua.Sdk.ConsoleShare.Exceptions;
using Honua.Sdk.Coverages.Exceptions;
using Honua.Sdk.Field.Tasks;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.Portal.Exceptions;
using Honua.Sdk.Grpc;
using Honua.Sdk.OgcFeatures.Exceptions;
using Honua.Sdk.OgcFeatures.Wfs.Exceptions;
using Honua.Sdk.Processes.Exceptions;
using Honua.Sdk.Scenes.Exceptions;
using Honua.Sdk.Spec;
using Honua.Sdk.Studio.Exceptions;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests;

public sealed class HonuaExceptionFailureReceiptContractTests
{
    private static readonly Assembly[] SdkAssemblies =
    [
        typeof(HonuaException).Assembly,
        typeof(HonuaAdminApiException).Assembly,
        typeof(HonuaStacException).Assembly,
        typeof(HonuaConsoleShareApiException).Assembly,
        typeof(HonuaCoveragesException).Assembly,
        typeof(WorkTaskApiException).Assembly,
        typeof(HonuaFeatureServerException).Assembly,
        typeof(HonuaGrpcException).Assembly,
        typeof(HonuaOgcFeaturesException).Assembly,
        typeof(HonuaProcessesException).Assembly,
        typeof(HonuaSceneException).Assembly,
        typeof(HonuaSpecException).Assembly,
        typeof(HonuaStudioApiException).Assembly,
    ];

    [Fact]
    public void EveryConcreteHonuaExceptionSubclass_PopulatesNonNullFailureReceipt()
    {
        List<Type> exceptionTypes = DiscoverConcreteHonuaExceptions();
        Assert.True(
            exceptionTypes.Count >= 24,
            $"Expected at least 24 concrete HonuaException subclasses, found {exceptionTypes.Count}.");

        foreach (Type type in exceptionTypes)
        {
            PropertyInfo? prop = type.GetProperty(nameof(HonuaException.FailureReceipt));
            Assert.NotNull(prop);
            Assert.True(
                prop.DeclaringType == type,
                $"{type.FullName} must override FailureReceipt rather than inheriting null from HonuaException.");

            HonuaException instance = InstantiateException(type);
            Assert.True(
                instance.FailureReceipt is not null,
                $"{type.FullName} produced a null FailureReceipt.");
            Assert.False(
                string.IsNullOrWhiteSpace(instance.MachineCode),
                $"{type.FullName} produced an empty MachineCode.");
        }
    }

    [Fact]
    public void ProtocolExceptions_ClassifyHttpStatusAndRfc7807FieldsUniformly()
    {
        const string body = """
            {
              "code": "INVALID_BBOX",
              "correlationId": "corr-42",
              "errors": [{ "fieldId": "bbox", "message": "must have 4 coordinates" }]
            }
            """;

        HonuaException[] exceptions =
        [
            new HonuaOgcFeaturesException(HttpStatusCode.BadRequest, "bad", body),
            new HonuaProcessesException(HttpStatusCode.BadRequest, "bad", body),
            new HonuaCoveragesException(HttpStatusCode.BadRequest, "bad", new HonuaCoveragesErrorDetails { ResponseBody = body }),
            new HonuaStacException(HttpStatusCode.BadRequest, "bad", body),
            new HonuaOgcRecordsException(HttpStatusCode.BadRequest, "bad", body),
            new HonuaSceneException(HttpStatusCode.BadRequest, "bad", body),
            new HonuaSpecException(HttpStatusCode.BadRequest, "bad", body),
            new HonuaStudioApiException(HttpStatusCode.BadRequest, "bad", body),
            new HonuaConsoleShareApiException(HttpStatusCode.BadRequest, "bad", body),
            new HonuaAdminApiException(HttpStatusCode.BadRequest, "bad", body),
            new HonuaFeatureServerException(HttpStatusCode.BadRequest, "bad", body),
            new HonuaPortalException(HttpStatusCode.BadRequest, "bad", new HonuaPortalErrorDetails { ResponseBody = body }),
        ];

        foreach (HonuaException ex in exceptions)
        {
            Assert.NotNull(ex.FailureReceipt);
            Assert.Equal(400, ex.FailureReceipt.TransportStatus);
            Assert.Equal(HonuaFailureKind.Validation, ex.FailureKind);
            Assert.Equal("INVALID_BBOX", ex.MachineCode);
            Assert.Equal("corr-42", ex.CorrelationId);
            Assert.Single(ex.FieldErrors);
            Assert.Equal("bbox", ex.FieldErrors[0].FieldId);
        }
    }

    [Fact]
    public void OwsExceptions_ClassifyOwsExceptionCode()
    {
        HonuaWfsException wfs = new(HttpStatusCode.OK, "Invalid filter", "<ExceptionReport/>", "InvalidParameterValue");
        HonuaWcsException wcs = new(
            HttpStatusCode.NotFound,
            "No such coverage",
            new HonuaWcsErrorDetails { ExceptionCode = "NoSuchCoverage", Locator = "coverageId" });

        Assert.Equal(HonuaFailureKind.Validation, wfs.FailureKind);
        Assert.Equal("InvalidParameterValue", wfs.MachineCode);
        Assert.Equal("InvalidParameterValue", wfs.FailureReceipt?.ProtocolCode);

        Assert.Equal(HonuaFailureKind.NotFound, wcs.FailureKind);
        Assert.Equal("NoSuchCoverage", wcs.MachineCode);
        Assert.Equal("NoSuchCoverage", wcs.FailureReceipt?.ProtocolCode);
    }

    private static List<Type> DiscoverConcreteHonuaExceptions() =>
        SdkAssemblies
            .Distinct()
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => !type.IsAbstract && typeof(HonuaException).IsAssignableFrom(type))
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .ToList();

    private static HonuaException InstantiateException(Type type)
    {
        ConstructorInfo? parameterless = type.GetConstructor(
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            Type.EmptyTypes);
        if (parameterless is not null)
        {
            return (HonuaException)parameterless.Invoke(null);
        }

        if (type == typeof(HonuaActorSessionApiException))
        {
            return new HonuaActorSessionApiException(new HonuaActorSessionOutcome
            {
                Status = HonuaActorSessionStatus.Unauthorized,
                HttpStatus = 401,
                Message = "unauthorized",
            });
        }

        if (type == typeof(WorkTaskApiException))
        {
            ConstructorInfo ctor = type.GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single();
            return (HonuaException)ctor.Invoke(["task failed", 502, new InvalidOperationException("inner")]);
        }

        if (type == typeof(WorkTaskVersionConflictException))
        {
            ConstructorInfo ctor = type.GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single();
            return (HonuaException)ctor.Invoke([Guid.NewGuid(), "stale version", 4L]);
        }

        throw new InvalidOperationException($"No test factory registered for {type.FullName}.");
    }
}
