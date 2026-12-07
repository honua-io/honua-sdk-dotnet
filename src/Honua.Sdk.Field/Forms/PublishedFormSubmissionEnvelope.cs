// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.Field.Forms;

/// <summary>Typed published-form submission request envelope serialized into a replayable payload.</summary>
public sealed class PublishedFormSubmissionEnvelope
{
    /// <summary>Immutable published form version targeted by this submission.</summary>
    public required int FormVersion { get; init; }

    /// <summary>Feature edit operation requested by this submission.</summary>
    public string Operation { get; init; } = "create";

    /// <summary>Stable client-generated idempotency key for safe retries.</summary>
    public required string IdempotencyKey { get; init; }

    /// <summary>Existing target feature identifier for update or delete operations.</summary>
    public long? TargetFeatureId { get; init; }

    /// <summary>Optional client or device identifier recorded with the submission.</summary>
    public string? ClientId { get; init; }

    /// <summary>UTC timestamp when the submission was captured.</summary>
    public DateTimeOffset? SubmittedAt { get; init; }

    /// <summary>Submitted form field values keyed by field or repeatable section identifier.</summary>
    public IReadOnlyDictionary<string, JsonElement> Values { get; init; } = new Dictionary<string, JsonElement>(StringComparer.Ordinal);

    /// <summary>Optional submitted geometry JSON payload.</summary>
    public JsonElement? Geometry { get; init; }

    /// <summary>Submitted attachment descriptors correlated with multipart file parts.</summary>
    public IReadOnlyList<PublishedFormSubmissionAttachment> Attachments { get; init; } = [];

    /// <summary>Ordered durable repeat-row identifiers keyed by repeatable section identifier.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>>? RepeatRowIds { get; init; }

    /// <summary>Serializes this envelope into canonical camelCase JSON suitable for replay.</summary>
    public string ToJson()
        => JsonSerializer.Serialize(this, PublishedFormEnvelopeJsonContext.Default.PublishedFormSubmissionEnvelope);
}

/// <summary>Metadata describing one submitted evidence attachment part.</summary>
public sealed class PublishedFormSubmissionAttachment
{
    /// <summary>Client-generated attachment identifier correlated in the server receipt.</summary>
    public required string ClientAttachmentId { get; init; }

    /// <summary>Form attachment field identifier.</summary>
    public required string FieldId { get; init; }

    /// <summary>Multipart form part name carrying the attachment bytes.</summary>
    public required string PartName { get; init; }

    /// <summary>Original file name of the attachment.</summary>
    public string? Filename { get; init; }

    /// <summary>MIME content type of the attachment.</summary>
    public string? ContentType { get; init; }

    /// <summary>Attachment payload size in bytes, when known.</summary>
    public long? SizeBytes { get; init; }

    /// <summary>Repeatable section identifier when this attachment belongs to a repeat row.</summary>
    public string? RepeatFieldId { get; init; }

    /// <summary>Stable durable repeat-row identifier when this attachment belongs to a repeat row.</summary>
    public string? RepeatRowId { get; init; }

    /// <summary>Lowercase hexadecimal SHA-256 content digest of the attachment bytes, when known.</summary>
    public string? Sha256 { get; init; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(PublishedFormSubmissionEnvelope))]
internal sealed partial class PublishedFormEnvelopeJsonContext : JsonSerializerContext;
