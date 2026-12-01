---
type: reference
title: "Compatibility debt carried into 6.0"
description: "What remains publicly incompatible in the 5.x line and why, so a consumer planning an upgrade to 6.0.0 knows before starting rather than during."
resource: "https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/CHANGELOG.md"
tags: [migration, breaking-changes]
---
# Planned 6.0.0 API cleanup

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes. OGC API and GeoServices REST examples below are compatibility workflows.

This page records compatibility debt that remains public during the stable 5.x
line (currently 5.3.0). It is a planning document, not permission to remove
these APIs from a 5.x release. Every breaking change still requires the
major-release compatibility workflow and release notes.

## Expression evaluator exception

`Honua.Sdk.Field.Forms.Expressions.ExpressionException` was exposed even though
expression failures are returned as `ExpressionResult` diagnostics. The 5.x
assembly keeps the public type for binary compatibility and hides it from
IntelliSense, while the evaluator now uses an internal control-flow exception.
In **6.0.0**, remove or internalize the legacy public exception. Consumers should
use `ExpressionEvaluator.EvaluateDetailed` and inspect `ExpressionResult` rather
than catching that exception.

## SDK transport plumbing

The following `Honua.Sdk.Abstractions` types remain public and callable in 5.x
but are hidden from IntelliSense because they exist to share implementation
across SDK packages:

- `HonuaClientOptionsValidation`
- `HonuaResilienceTimeouts`
- `HonuaHttpHandlerDefaults`
- `Authentication.HonuaAuthenticationSupport`
- `Http.NextLinkOriginValidator`
- `Http.NonDisposingStream`
- `Http.ResponseOwningStream`

For **6.0.0**, move this plumbing behind internal package boundaries or replace
it with a deliberately supported extension surface before removal. Applications
should configure clients through the `AddHonua*` registration methods and use
the typed client contracts instead of depending on these helpers directly.

## Replica sync errors

`ReplicaSyncException` is an intentionally public runtime failure, but changing
its base class is reserved for the next major version. It continues to derive
directly from `Exception` throughout 5.x to preserve the released binary type
hierarchy. In **6.0.0**, derive it from `HonuaException`, map its existing
`StatusCode` value to the normalized `HttpStatus` override, populate
`FailureReceipt`, and retain `ServerErrorCode` for GeoServices error-envelope
details.

## gRPC geometry converter boundary (6.0.0)

`Honua.Sdk.Grpc` now owns the canonical gRPC geometry conversion surface:

- `Honua.Sdk.Grpc.GrpcGeometryConverter`
- `Honua.Sdk.Grpc.HonuaGrpcCoordinateEncoding`
- `Honua.Sdk.Grpc.HonuaGrpcGeometryReadOptions`
- `Honua.Sdk.Grpc.HonuaGrpcGeometryWriteOptions`

To avoid a binary breaking change in the 5.x line, the legacy copies in
`Honua.Sdk.Geometry` remain available and are marked `[Obsolete]`, and
`Honua.Sdk.Geometry` retains its `Geospatial.Grpc` package reference until the
next major release.

In **6.0.0**:

1. Move the internal protobuf geometry conversion implementation
   (`CoordinateSequenceCodec` and the converter body) from `Honua.Sdk.Geometry`
   directly into `Honua.Sdk.Grpc.GrpcGeometryConverter`, and remove the obsolete
   `Honua.Sdk.Geometry.GrpcGeometryConverter`,
   `Honua.Sdk.Geometry.HonuaGrpcCoordinateEncoding`,
   `Honua.Sdk.Geometry.HonuaGrpcGeometryReadOptions`, and
   `Honua.Sdk.Geometry.HonuaGrpcGeometryWriteOptions` types from
   `Honua.Sdk.Geometry`.
2. Remove the `<PackageReference Include="Geospatial.Grpc" />` dependency from
   `src/Honua.Sdk.Geometry/Honua.Sdk.Geometry.csproj` and refresh lock files so
   `Honua.Sdk.Geometry` and REST-only consumers (`Honua.Sdk.GeoServices`,
   `Honua.Sdk.OgcFeatures`, etc.) no longer acquire `Geospatial.Grpc` /
   `Google.Protobuf` transitively.
3. Update `src/Honua.Sdk.Geometry/PublicAPI.Unshipped.txt` with the `*REMOVED*`
   entries under the major-release API compatibility review workflow.

Consumers should migrate any remaining `Honua.Sdk.Geometry.GrpcGeometryConverter`
usages to `Honua.Sdk.Grpc.GrpcGeometryConverter` before upgrading to 6.0.0.
