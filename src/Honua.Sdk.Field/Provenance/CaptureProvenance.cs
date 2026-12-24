// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text;

namespace Honua.Sdk.Field.Provenance;

/// <summary>A verifiable capture provenance manifest binding captured content hash, actor, device, time, and position.</summary>
public sealed record CaptureProvenance
{
    /// <summary>Manifest format version identifier.</summary>
    public const string Version = "HPRV1";

    /// <summary>Lowercase-hex SHA-256 digest of the captured content.</summary>
    public required string ContentSha256 { get; init; }

    /// <summary>UTC timestamp when the content was captured.</summary>
    public required DateTimeOffset CapturedAtUtc { get; init; }

    /// <summary>Identifier of the user who captured the content.</summary>
    public required string CapturingUserId { get; init; }

    /// <summary>Stable identifier of the device that captured the content.</summary>
    public required string DeviceId { get; init; }

    /// <summary>Latitude in decimal degrees at capture when a position was available.</summary>
    public double? Latitude { get; init; }

    /// <summary>Longitude in decimal degrees at capture when a position was available.</summary>
    public double? Longitude { get; init; }

    /// <summary>Horizontal accuracy in metres for the bound position when known.</summary>
    public double? AccuracyMeters { get; init; }

    /// <summary>Produces the canonical deterministic UTF-8 byte encoding signed and verified across platforms.</summary>
    public byte[] ToCanonicalBytes()
    {
        CanonicalText.RequireOneLine(ContentSha256, CapturingUserId, DeviceId);
        var builder = new StringBuilder();
        builder.Append(Version).Append('\n');
        builder.Append("content=").Append(ContentSha256).Append('\n');
        builder.Append("capturedAt=").Append(CapturedAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)).Append('\n');
        builder.Append("user=").Append(CapturingUserId).Append('\n');
        builder.Append("device=").Append(DeviceId).Append('\n');
        builder.Append("lat=").Append(Format(Latitude)).Append('\n');
        builder.Append("lon=").Append(Format(Longitude)).Append('\n');
        builder.Append("acc=").Append(Format(AccuracyMeters));
        return CanonicalText.Encode(builder);
    }

    private static string Format(double? value)
        => value?.ToString("R", CultureInfo.InvariantCulture) ?? string.Empty;
}
