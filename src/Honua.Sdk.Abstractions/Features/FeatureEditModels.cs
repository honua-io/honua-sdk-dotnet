// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.Abstractions.Features;

/// <summary>
/// Provider edit capabilities exposed through the shared feature edit abstraction.
/// </summary>
public sealed record FeatureEditCapabilities
{
    /// <summary>Whether the provider supports adding features.</summary>
    public bool SupportsAdds { get; init; }

    /// <summary>Whether the provider supports updating features.</summary>
    public bool SupportsUpdates { get; init; }

    /// <summary>Whether the provider supports deleting features.</summary>
    public bool SupportsDeletes { get; init; }

    /// <summary>Whether the provider supports rollback-on-failure edit batches.</summary>
    public bool SupportsRollbackOnFailure { get; init; }

    /// <summary>Whether structured editing-rule metadata can be discovered.</summary>
    public bool SupportsEditingRuleMetadata { get; init; }

    /// <summary>Whether edit validation can run without committing edits.</summary>
    public bool SupportsValidateOnly { get; init; }

    /// <summary>Whether contingent value metadata is advertised.</summary>
    public bool SupportsContingentValues { get; init; }

    /// <summary>Whether attribute rule metadata is advertised.</summary>
    public bool SupportsAttributeRules { get; init; }

    /// <summary>Whether branch or version-aware edit sessions are supported.</summary>
    public bool SupportsVersionedEditSessions { get; init; }

    /// <summary>Native protocol surface used by the provider, when useful for diagnostics.</summary>
    public string? NativeSurface { get; init; }

    /// <summary>Reason edits are unsupported when no edit operation is available.</summary>
    public string? UnsupportedReason { get; init; }
}

/// <summary>Provider-neutral edit request for add, update, and delete operations.</summary>
public sealed record FeatureEditRequest
{
    /// <summary>Provider-specific source identifiers.</summary>
    public FeatureSource Source { get; init; } = new();

    /// <summary>Features to add.</summary>
    public IReadOnlyList<FeatureEditFeature> Adds { get; init; } = [];

    /// <summary>Features to update, each with an ID. An update changes only the attributes it lists, and the geometry only when it has one.</summary>
    public IReadOnlyList<FeatureEditFeature> Updates { get; init; } = [];

    /// <summary>String feature identifiers to delete.</summary>
    public IReadOnlyList<string> DeleteIds { get; init; } = [];

    /// <summary>Numeric object identifiers to delete.</summary>
    public IReadOnlyList<long> DeleteObjectIds { get; init; } = [];

    /// <summary>Whether the provider should roll back all edits if any individual edit fails.</summary>
    public bool RollbackOnFailure { get; init; } = true;

    /// <summary>Whether the provider should force writes that would otherwise be rejected by conflict detection.</summary>
    public bool ForceWrite { get; init; }

    /// <summary>Edit session context for version-aware providers.</summary>
    public FeatureEditSession? Session { get; init; }

    /// <summary>Whether the provider should validate the edit batch without committing it.</summary>
    public bool ValidateOnly { get; init; }

    internal void ThrowIfSession(string operations)
    {
        if (Session is not null)
        {
            throw new NotSupportedException($"{operations} always go to the default version and do not support an edit session.");
        }
    }

    internal void ThrowIfValidateOnly(string operations)
    {
        if (ValidateOnly)
        {
            throw new NotSupportedException($"{operations} do not support validate-only execution.");
        }
    }
}

/// <summary>
/// Provider-neutral feature payload used by add and update edit operations.
/// </summary>
public sealed record FeatureEditFeature
{
    /// <summary>Provider feature identifier, when available.</summary>
    public string? Id { get; init; }

    /// <summary>Provider object identifier, when available.</summary>
    public long? ObjectId { get; init; }

    /// <summary>Feature attributes/properties as JSON values. In an update, a JSON null clears the attribute and an attribute left out keeps its value.</summary>
    public IReadOnlyDictionary<string, JsonElement> Attributes { get; init; } =
        new Dictionary<string, JsonElement>();

    /// <summary>Feature geometry as a provider-native JSON object. In an update, a missing value keeps the geometry, and a JSON null clears it or raises NotSupportedException.</summary>
    public JsonElement? Geometry { get; init; }

    /// <summary>Builds an edit feature payload from plain .NET attribute values without manual <see cref="JsonElement"/> wrapping.</summary>
    public static FeatureEditFeature FromAttributes(
        IReadOnlyDictionary<string, object?> attributes,
        JsonElement? geometry = null,
        string? id = null,
        long? objectId = null)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        var jsonAttributes = new Dictionary<string, JsonElement>(attributes.Count, StringComparer.Ordinal);
        foreach (var (key, value) in attributes)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(key, nameof(attributes));
            jsonAttributes[key] = ToJsonElement(value, key);
        }

        return new FeatureEditFeature
        {
            Id = id,
            ObjectId = objectId,
            Attributes = jsonAttributes,
            Geometry = geometry,
        };
    }

    private static JsonElement ToJsonElement(object? value, string attributeName)
    {
        if (value is JsonElement element)
        {
            return element.Clone();
        }

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            switch (value)
            {
                case null: writer.WriteNullValue(); break;
                case bool b: writer.WriteBooleanValue(b); break;
                case int i: writer.WriteNumberValue(i); break;
                case long l: writer.WriteNumberValue(l); break;
                case float f when float.IsFinite(f): writer.WriteNumberValue(f); break;
                case double d when double.IsFinite(d): writer.WriteNumberValue(d); break;
                case float or double: throw new ArgumentException($"Attribute '{attributeName}' must be a finite number.", nameof(value));
                case decimal m: writer.WriteNumberValue(m); break;
                case string s: writer.WriteStringValue(s); break;
                case DateTimeOffset dto: writer.WriteStringValue(dto); break;
                case DateOnly date: writer.WriteStringValue(date.ToString("O", System.Globalization.CultureInfo.InvariantCulture)); break;
                case Guid guid: writer.WriteStringValue(guid); break;
                default: throw new ArgumentException($"Unsupported plain attribute value type '{value.GetType().Name}' for '{attributeName}'.", nameof(value));
            }
        }

        using var doc = JsonDocument.Parse(buffer.GetBuffer().AsMemory(0, (int)buffer.Length));
        return doc.RootElement.Clone();
    }
}

/// <summary>
/// Provider-neutral response from applying a batch of feature edits.
/// </summary>
public sealed record FeatureEditResponse
{
    /// <summary>Provider name that handled the edit request.</summary>
    public string ProviderName { get; init; } = string.Empty;

    /// <summary>Results for add operations.</summary>
    public IReadOnlyList<FeatureEditResult> AddResults { get; init; } = [];

    /// <summary>Results for update operations.</summary>
    public IReadOnlyList<FeatureEditResult> UpdateResults { get; init; } = [];

    /// <summary>Results for delete operations.</summary>
    public IReadOnlyList<FeatureEditResult> DeleteResults { get; init; } = [];

    /// <summary>Top-level error when the provider rejects the whole edit batch.</summary>
    public FeatureEditError? Error { get; init; }

    /// <summary>Validation findings returned with the edit response.</summary>
    public IReadOnlyList<FeatureEditValidationResult> ValidationResults { get; init; } = [];

    /// <summary>Whether the whole edit batch and all reported item results succeeded.</summary>
    public bool Succeeded =>
        Error is null &&
        ValidationResults.All(result => !result.BlocksApply) &&
        AddResults.All(result => result.Succeeded) &&
        UpdateResults.All(result => result.Succeeded) &&
        DeleteResults.All(result => result.Succeeded);
}

/// <summary>
/// Provider-neutral outcome of a single feature edit operation.
/// </summary>
public sealed record FeatureEditResult
{
    /// <summary>Provider feature identifier, when available.</summary>
    public string? Id { get; init; }

    /// <summary>Provider object identifier, when available.</summary>
    public long? ObjectId { get; init; }

    /// <summary>Whether the individual edit operation succeeded.</summary>
    public bool Succeeded { get; init; }

    /// <summary>What is known about the edit: applied, rejected, sent without a readable answer, or never sent.</summary>
    [JsonIgnore]
    public FeatureEditOutcome Outcome => this switch
    {
        { Succeeded: true } => FeatureEditOutcome.Succeeded,
        { Error.NotSent: true } => FeatureEditOutcome.NotSent,
        { Error.CommitUnknown: true } => FeatureEditOutcome.Unknown,
        _ => FeatureEditOutcome.Rejected,
    };

    /// <summary>Error details when the individual edit operation failed.</summary>
    public FeatureEditError? Error { get; init; }
}

/// <summary>What is known about one edit after the call returns.</summary>
public enum FeatureEditOutcome
{
    /// <summary>The edit was sent, but no answer shows whether the server applied it.</summary>
    Unknown,

    /// <summary>The server applied the edit.</summary>
    Succeeded,

    /// <summary>The server refused the edit.</summary>
    Rejected,

    /// <summary>The edit never reached the server, so it is safe to send again.</summary>
    NotSent,
}

/// <summary>
/// Provider-neutral edit error details.
/// </summary>
public sealed record FeatureEditError
{
    /// <summary>Whether the provider could not confirm if the edit committed.</summary>
    public bool CommitUnknown { get; init; }

    /// <summary>Whether no answer about the edit arrived, for example because the reply was lost; the offline engine then counts no attempt.</summary>
    public bool Unanswered { get; init; }

    /// <summary>Whether the edit never reached the server, so it is safe to send again.</summary>
    public bool NotSent { get; init; }

    /// <summary>Provider-specific error code, when available.</summary>
    public int? Code { get; init; }

    /// <summary>Error message.</summary>
    public string Message { get; init; } = string.Empty;

    /// <summary>Additional provider-specific error details, when available.</summary>
    public string? Details { get; init; }
}
