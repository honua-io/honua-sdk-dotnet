// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Reflection;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.AI.Safety;
using Honua.Sdk.Abstractions.Auth;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Coverages.Exceptions;
using Honua.Sdk.Field.Tasks;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.Portal.Exceptions;
using Honua.Sdk.Grpc;
using Honua.Sdk.OgcFeatures.Wfs.Exceptions;
using Honua.Sdk.Processes.Exceptions;
using Honua.Sdk.Spec;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests;

public sealed class HonuaExceptionFailureReceiptContractTests
{
    private static readonly Assembly[] SdkAssemblies =
        Directory.GetFiles(AppContext.BaseDirectory, "Honua.Sdk*.dll")
            .Where(path => !path.EndsWith("Tests.dll", StringComparison.Ordinal))
            .Select(Assembly.LoadFrom)
            .ToArray();

    [Fact]
    public void EveryConcreteHonuaExceptionSubclass_PopulatesNonNullFailureReceipt()
    {
        List<Type> exceptionTypes = DiscoverConcreteHonuaExceptions();
        Assert.True(
            exceptionTypes.Contains(typeof(HonuaHttpException)) && exceptionTypes.Contains(typeof(HonuaGrpcException)),
            "The SDK assemblies were not scanned.");

        foreach (Type type in exceptionTypes)
        {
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

        var failure = new HonuaHttpFailure { StatusCode = HttpStatusCode.BadRequest, ResponseBody = body };
        HonuaException[] exceptions =
        [
            new HonuaHttpException("bad", failure),
            new HonuaProcessesException("bad", failure),
            new HonuaSpecException("bad", failure),
            new HonuaAdminApiException("bad", failure),
            new HonuaFeatureServerException("bad", failure),
            new HonuaPortalException("bad", failure),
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
        HonuaOwsException wfs = ReportedOws(HttpStatusCode.OK, "InvalidParameterValue");
        HonuaOwsException wcs = ReportedOws(HttpStatusCode.NotFound, "NoSuchCoverage");

        Assert.Equal(HonuaFailureKind.Validation, wfs.FailureKind);
        Assert.Equal("InvalidParameterValue", wfs.MachineCode);
        Assert.Equal("InvalidParameterValue", wfs.FailureReceipt?.ProtocolCode);

        Assert.Equal(HonuaFailureKind.NotFound, wcs.FailureKind);
        Assert.Equal("NoSuchCoverage", wcs.MachineCode);
        Assert.Equal("NoSuchCoverage", wcs.FailureReceipt?.ProtocolCode);
    }

    private static HonuaOwsException ReportedOws(HttpStatusCode status, string exceptionCode) => new(
        "reported",
        new HonuaHttpFailure
        {
            StatusCode = status,
            Receipt = HonuaFailureReceiptFactory.FromOwsStatus((int)status, exceptionCode: exceptionCode),
        });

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

        if (type == typeof(HonuaAgentSafetyViolation))
        {
            return new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
            {
                ViolationCode = HonuaSafetyViolationCode.InvalidArgument,
                Message = "blocked",
                ToolName = "query",
                Guidance = "Correct the argument.",
            });
        }

        if (type == typeof(HonuaCogException))
        {
            return new HonuaCogException("invalid-candidate", "not a COG");
        }

        if (type == typeof(HonuaCogUnsupportedCapabilityException))
        {
            return new HonuaCogUnsupportedCapabilityException(
                "unsupported", "not served directly", new HonuaCogUnsupportedDetails { Disposition = default });
        }

        if (type == typeof(HonuaCogBudgetException))
        {
            return new HonuaCogBudgetException(HttpStatusCode.RequestEntityTooLarge, "too large");
        }

        throw new InvalidOperationException($"No test factory registered for {type.FullName}.");
    }
}
