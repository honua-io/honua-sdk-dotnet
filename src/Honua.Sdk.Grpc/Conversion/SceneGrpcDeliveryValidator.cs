// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;
using Honua.Sdk.Grpc.Models;
using Honua.Sdk.Scenes;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Conversion;

internal static class SceneGrpcDeliveryValidator
{
    internal const string ExpectedTileServiceName = "geospatial.v1.TileService";
    internal const string ExpectedGetTileMethod = "geospatial.v1.TileService/GetTile";
    internal const string ExpectedStreamTilesMethod = "geospatial.v1.TileService/StreamTiles";

    private const int DefaultHttpPort = 80;
    private const int DefaultHttpsPort = 443;

    public static Uri RequireAbsoluteCredentialFreeHttpUri(string rawUri, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(rawUri) || !Uri.TryCreate(rawUri.Trim(), UriKind.Absolute, out var uri))
        {
            throw InvalidContract($"Scene gRPC field '{fieldName}' must be an absolute HTTP(S) URI.");
        }

        if (!HonuaSceneUriSecurity.IsHttpScheme(uri.Scheme) || HonuaSceneUriSecurity.HasUserInfo(uri))
        {
            throw InvalidContract($"Scene gRPC field '{fieldName}' must use http/https without user-info.");
        }

        if (!string.IsNullOrEmpty(uri.Fragment))
        {
            throw InvalidContract($"Scene gRPC field '{fieldName}' must not contain a URI fragment.");
        }

        return uri;
    }

    private readonly record struct TileTargetSpec(Uri TargetUri, bool TlsRequired, string Authority);

    public static Uri ValidateProtoTileTarget(Proto.SceneGrpcTileDelivery delivery)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        var uri = RequireAbsoluteCredentialFreeHttpUri(delivery.TargetUri, "target_uri");
        return ValidateTileTargetCore(new TileTargetSpec(uri, delivery.TlsRequired, delivery.Authority));
    }

    public static void ValidateTileDelivery(HonuaSceneGrpcTileDelivery delivery)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        if (delivery.TargetUri is null)
        {
            throw InvalidContract("Scene gRPC tile delivery requires a target_uri.");
        }

        var uri = RequireAbsoluteCredentialFreeHttpUri(delivery.TargetUri.OriginalString, "target_uri");
        _ = ValidateTileTargetCore(new TileTargetSpec(uri, delivery.TlsRequired, delivery.Authority));
        if (delivery.TransportProfile is not (HonuaGrpcTransport.Native or HonuaGrpcTransport.GrpcWeb))
        {
            throw InvalidContract("Scene gRPC tile delivery must specify a closed transport profile (grpc or grpc-web).");
        }

        if (!string.Equals(delivery.ServiceName, ExpectedTileServiceName, StringComparison.Ordinal))
        {
            throw InvalidContract($"Scene gRPC tile delivery must target '{ExpectedTileServiceName}'.");
        }

        if (string.IsNullOrWhiteSpace(delivery.SceneId))
        {
            throw InvalidContract("Scene gRPC tile delivery must carry a non-empty scene_id.");
        }

        ValidateOperation(delivery.GetTile, ExpectedGetTileMethod, HonuaSceneGrpcCallShape.Unary);
        ValidateOperation(delivery.StreamTiles, ExpectedStreamTilesMethod, HonuaSceneGrpcCallShape.ServerStreaming);
    }

    private static Uri ValidateTileTargetCore(TileTargetSpec spec)
    {
        var uri = spec.TargetUri;
        if (!string.IsNullOrEmpty(uri.Query))
        {
            throw InvalidContract("Scene gRPC tile target_uri must not contain query parameters.");
        }

        var isHttps = string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
        if (spec.TlsRequired && !isHttps)
        {
            throw InvalidContract("Scene gRPC tile delivery requires TLS, but target_uri does not use https.");
        }

        ValidateAuthorityMatchesTarget(spec.Authority, uri);
        return uri;
    }

    public static void ValidateOperation(
        HonuaSceneGrpcOperation? operation,
        string expectedFullMethodName,
        HonuaSceneGrpcCallShape expectedCallShape)
    {
        if (operation is null ||
            !string.Equals(operation.FullMethodName, expectedFullMethodName, StringComparison.Ordinal) ||
            operation.CallShape != expectedCallShape)
        {
            throw InvalidContract(
                $"Scene gRPC tile delivery must advertise '{expectedFullMethodName}' with call shape '{expectedCallShape}'.");
        }
    }

    private static void ValidateAuthorityMatchesTarget(string rawAuthority, Uri targetUri)
    {
        if (string.IsNullOrWhiteSpace(rawAuthority))
        {
            throw InvalidContract("Scene gRPC tile delivery requires an explicit authority.");
        }

        var trimmed = rawAuthority.Trim();
        if (trimmed.Contains('@', StringComparison.Ordinal) ||
            trimmed.Contains('/', StringComparison.Ordinal) ||
            trimmed.Contains('?', StringComparison.Ordinal) ||
            trimmed.Contains('#', StringComparison.Ordinal) ||
            trimmed.Contains('\\', StringComparison.Ordinal))
        {
            throw InvalidContract("Scene gRPC tile delivery authority contains forbidden characters.");
        }

        if (!Uri.TryCreate($"{targetUri.Scheme}://{trimmed}", UriKind.Absolute, out var authorityUri) ||
            HonuaSceneUriSecurity.HasUserInfo(authorityUri))
        {
            throw InvalidContract("Scene gRPC tile delivery authority is malformed.");
        }

        var targetHost = HonuaSceneUriSecurity.ToAsciiLower(targetUri.IdnHost);
        var authorityHost = HonuaSceneUriSecurity.ToAsciiLower(authorityUri.IdnHost);
        if (!string.Equals(targetHost, authorityHost, StringComparison.Ordinal) ||
            EffectivePort(targetUri) != EffectivePort(authorityUri))
        {
            throw InvalidContract("Scene gRPC tile delivery authority does not match target_uri host and port.");
        }
    }

    private static int EffectivePort(Uri uri)
    {
        if (!uri.IsDefaultPort)
        {
            return uri.Port;
        }

        return string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            ? DefaultHttpsPort
            : DefaultHttpPort;
    }

    internal static HonuaGrpcException InvalidContract(string message)
        => new(StatusCode.DataLoss, message);
}
