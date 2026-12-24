// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Honua.Sdk.Field.Forms;

/// <summary>A published server form version and its capture, offline, and submission metadata.</summary>
public sealed class PublishedFormPackage
{
    private readonly Dictionary<string, RepeatBounds> _repeatBounds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, object?> _defaults = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<string, JsonElement>> _choiceCodes = new(StringComparer.OrdinalIgnoreCase);

    private PublishedFormPackage(JsonElement package, string formId, int version, string envelopeJson)
    {
        Version = version;
        EnvelopeJson = envelopeJson;
        RequiresGeometry = package.Property("submitPolicy").Property("requiresGeometry").ValueKind != JsonValueKind.False;
        OfflineEnabled = package.Property("offlinePolicy").Property("enabled").ValueKind == JsonValueKind.True;

        var attachmentPolicy = package.Property("attachmentPolicy").Property("fields").Items()
            .ToDictionary(field => field.RequiredText("fieldId"), StringComparer.OrdinalIgnoreCase);
        var fields = package.Property("fields").Items()
            .ToDictionary(field => field.RequiredText("fieldId"), StringComparer.OrdinalIgnoreCase);

        if (string.Equals(package.Text("expressionLanguage"), "xlsform", StringComparison.Ordinal))
        {
            Expressions = new PublishedXlsFormExpressions(
                fields.Values
                    .Where(IsMultipleChoiceField)
                    .Select(field => field.RequiredText("fieldId")),
                fields.Keys);
        }

        Definition = new FormDefinition
        {
            FormId = formId,
            Name = package.Text("title") ?? formId,
            Version = Version.ToString(CultureInfo.InvariantCulture),
            Sections = BuildSections(package, fields, attachmentPolicy),
        };
    }

    /// <summary>The mapped portable form definition.</summary>
    public FormDefinition Definition { get; }

    /// <summary>The immutable package version selected by the server.</summary>
    public int Version { get; }

    /// <summary>Whether the package submission policy requires geometry.</summary>
    public bool RequiresGeometry { get; }

    /// <summary>Whether the server permits offline use of this version.</summary>
    public bool OfflineEnabled { get; }

    /// <summary>The raw published package envelope JSON.</summary>
    public string EnvelopeJson { get; }

    /// <summary>Repeat instance bounds keyed by repeatable section identifier.</summary>
    public IReadOnlyDictionary<string, RepeatBounds> RepeatBounds => _repeatBounds;

    /// <summary>Default field values keyed by field identifier.</summary>
    public IReadOnlyDictionary<string, object?> Defaults => _defaults;

    /// <summary>Published XLSForm expression adapter when the package uses XLSForm expressions.</summary>
    public PublishedXlsFormExpressions? Expressions { get; }

    /// <summary>Parses a published form package envelope JSON payload for the requested form identifier.</summary>
    public static PublishedFormPackage Parse(string formId, string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(formId);
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using var document = JsonDocument.Parse(json);
            var envelope = document.RootElement;
            var package = envelope.Property("package");
            if (!IsValidEnvelope(formId, envelope, package))
            {
                throw new FormPackageException("The server response did not contain the requested published form version.");
            }

            return new PublishedFormPackage(package, envelope.RequiredText("formId"), envelope.Property("version").GetInt32(), json);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException or KeyNotFoundException)
        {
            throw new FormPackageException("The published form package is malformed.", ex);
        }
    }

    /// <summary>Reopens a cached published version when the file exists and permits offline use.</summary>
    public static PublishedFormPackage? LoadCached(string formId, string cachePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(formId);
        ArgumentException.ThrowIfNullOrWhiteSpace(cachePath);
        if (!File.Exists(cachePath))
        {
            return null;
        }

        var package = Parse(formId, File.ReadAllText(cachePath));
        return package.OfflineEnabled ? package : null;
    }

    /// <summary>Resolves UI choice tokens back to their original JSON values for submission.</summary>
    public object? GetValueForSubmission(string fieldId, object? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fieldId);
        if (!_choiceCodes.TryGetValue(fieldId, out var codes))
        {
            return value;
        }

        object Resolve(string code) => codes.TryGetValue(code, out var raw) ? raw : code;
        return value switch
        {
            string code => Resolve(code),
            IEnumerable<string> selected => selected.Select(Resolve).ToArray(),
            JsonElement { ValueKind: JsonValueKind.String } json => Resolve(json.GetString()!),
            JsonElement { ValueKind: JsonValueKind.Array } json => json.EnumerateArray()
                .Select(item => item.ValueKind == JsonValueKind.String ? Resolve(item.GetString()!) : item).ToArray(),
            _ => value,
        };
    }

    private static bool IsValidEnvelope(string formId, JsonElement envelope, JsonElement package)
        => string.Equals(formId, envelope.Text("formId"), StringComparison.OrdinalIgnoreCase)
            && string.Equals(envelope.Text("status"), "published", StringComparison.Ordinal)
            && envelope.Property("version").Integer() is > 0
            && string.Equals(package.Text("schemaVersion"), "honua.form-package.v1", StringComparison.Ordinal)
            && string.Equals(formId, package.Text("formId"), StringComparison.OrdinalIgnoreCase);

    private static bool IsMultipleChoiceField(JsonElement field)
    {
        var type = field.Text("type");
        return string.Equals(type, "multichoice", StringComparison.OrdinalIgnoreCase)
            || string.Equals(type, "multiplechoice", StringComparison.OrdinalIgnoreCase);
    }

    private List<FormSection> BuildSections(
        JsonElement package,
        Dictionary<string, JsonElement> fields,
        Dictionary<string, JsonElement> attachmentPolicy)
    {
        var context = new SectionBuildContext(fields, attachmentPolicy, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        var sections = new List<FormSection>();

        foreach (var section in package.Property("sections").Items())
        {
            sections.Add(BuildSection(section, context));
        }

        var remaining = fields
            .Where(pair => !context.Assigned.Contains(pair.Key))
            .Select(pair => MapField(pair.Value, attachmentPolicy))
            .ToArray();
        if (remaining.Length > 0)
        {
            sections.Add(new FormSection
            {
                SectionId = UniqueFallbackSectionId(sections),
                Label = "Fields",
                Fields = remaining,
            });
        }

        return sections;
    }

    private FormSection BuildSection(JsonElement section, SectionBuildContext context)
    {
        var sectionId = section.RequiredText("sectionId");
        var repeatable = section.Property("repeatable").ValueKind == JsonValueKind.True;
        if (repeatable)
        {
            _repeatBounds.Add(sectionId, new RepeatBounds(
                section.Property("minInstances").Integer(),
                section.Property("maxInstances").Integer()));
        }

        var fieldIds = section.Property("fieldIds").Items().Select(id => id.GetString()!).ToArray();
        if (fieldIds.Length == 0)
        {
            fieldIds = context.Fields
                .Where(pair => string.Equals(pair.Value.Text("sectionId"), sectionId, StringComparison.OrdinalIgnoreCase))
                .Select(pair => pair.Key)
                .ToArray();
        }

        return new FormSection
        {
            SectionId = sectionId,
            Label = section.Text("label") ?? sectionId,
            Repeatable = repeatable,
            Fields = fieldIds.Where(context.Assigned.Add).Select(id => MapField(context.Fields[id], context.AttachmentPolicy)).ToArray(),
        };
    }

    private sealed record SectionBuildContext(
        Dictionary<string, JsonElement> Fields,
        Dictionary<string, JsonElement> AttachmentPolicy,
        HashSet<string> Assigned);

    private static string UniqueFallbackSectionId(List<FormSection> sections)
    {
        var builder = new StringBuilder("fields");
        while (sections.Any(section => string.Equals(section.SectionId, builder.ToString(), StringComparison.OrdinalIgnoreCase)))
        {
            builder.Append('_');
        }

        return builder.ToString();
    }

    private FormField MapField(JsonElement field, IReadOnlyDictionary<string, JsonElement> attachmentPolicy)
    {
        var fieldId = field.RequiredText("fieldId");
        var domain = field.Property("domain");
        var (codes, choices) = ReadChoices(domain);
        if (codes.Count > 0)
        {
            _choiceCodes.Add(fieldId, codes);
        }

        RecordDefault(field, fieldId, codes);

        var policy = attachmentPolicy.GetValueOrDefault(fieldId);
        var required = field.Property("required").ValueKind == JsonValueKind.True
            || policy.Property("required").ValueKind == JsonValueKind.True;
        var calculatedExpression = CompileExpression(field, "calculatedExpression", fieldId);
        var type = ResolveFieldType(field, policy, calculatedExpression);

        return new FormField
        {
            FieldId = fieldId,
            Label = field.Text("label") ?? fieldId,
            HelpText = field.Text("hint"),
            SourceFieldName = field.Text("targetField"),
            Type = type,
            Required = required,
            Choices = choices,
            VisibilityRule = MapVisibility(field.Property("visibility"), fieldId),
            RelevanceExpression = CompileExpression(field, "relevanceExpression", fieldId),
            CalculatedExpression = calculatedExpression,
            Validation = new FieldValidationRule
            {
                MinNumericValue = domain.Property("min").Number(),
                MaxNumericValue = domain.Property("max").Number(),
                MinMediaCount = FormFieldTypes.IsMedia(type) && required ? 1 : null,
                MaxMediaCount = policy.Property("maxCount").Integer(),
                ConstraintExpression = CompileExpression(field, "constraintExpression", fieldId),
                ConstraintMessage = field.Text("constraintMessage"),
            },
        };
    }

    private string? CompileExpression(JsonElement field, string property, string fieldId)
        => Expressions is null ? field.Text(property) : Expressions.Compile(field.Text(property), fieldId);

    private static (Dictionary<string, JsonElement> Codes, List<FieldChoice> Choices) ReadChoices(JsonElement domain)
    {
        var codes = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        var choices = new List<FieldChoice>();
        foreach (var choice in domain.Property("choices").Items())
        {
            var code = choice.Property("code");
            var token = UniqueChoiceToken(code, codes);
            codes.Add(token, code.Clone());
            choices.Add(new FieldChoice { Value = token, Label = choice.Text("label") ?? token });
        }

        return (codes, choices);
    }

    private static string UniqueChoiceToken(JsonElement code, Dictionary<string, JsonElement> existing)
    {
        var token = code.ValueKind == JsonValueKind.String ? code.GetString()! : code.GetRawText();
        if (!existing.ContainsKey(token))
        {
            return token;
        }

        var raw = code.GetRawText();
        if (!existing.ContainsKey(raw))
        {
            return raw;
        }

        var typed = $"{code.ValueKind}:{raw}";
        var suffix = 1;
        while (existing.ContainsKey(typed))
        {
            typed = $"{code.ValueKind}:{raw}:{suffix++}";
        }

        return typed;
    }

    private void RecordDefault(JsonElement field, string fieldId, Dictionary<string, JsonElement> codes)
    {
        var defaultValue = field.Property("defaultValue");
        if (defaultValue.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return;
        }

        string? ChoiceToken(JsonElement value) => codes.FirstOrDefault(pair => JsonElement.DeepEquals(pair.Value, value)).Key;
        _defaults[fieldId] = codes.Count == 0
            ? ToValue(defaultValue)
            : defaultValue.ValueKind == JsonValueKind.Array
                ? defaultValue.Items().Select(ChoiceToken).OfType<string>().ToArray()
                : ChoiceToken(defaultValue);
    }

    private static FormFieldType ResolveFieldType(JsonElement field, JsonElement policy, string? calculatedExpression)
    {
        if (calculatedExpression is not null)
        {
            return FormFieldType.Calculated;
        }

        var mediaTypes = policy.Property("allowedContentTypes").Items()
            .Select(item => item.GetString())
            .OfType<string>()
            .ToArray();

        return (field.Text("type") ?? string.Empty).ToUpperInvariant() switch
        {
            "CHOICE" or "SINGLECHOICE" => FormFieldType.SingleChoice,
            "MULTICHOICE" or "MULTIPLECHOICE" => FormFieldType.MultipleChoice,
            "ATTACHMENT" or "MEDIA" => ResolveMediaType(mediaTypes),
            "GEOMETRY" => FormFieldType.Location,
            var token => FormPackageClient.MapType(token),
        };
    }

    private static FormFieldType ResolveMediaType(string[] types)
    {
        if (types.Length > 0 && types.All(type => type.StartsWith("image/", StringComparison.OrdinalIgnoreCase)))
        {
            return FormFieldType.Photo;
        }

        if (types.Length > 0 && types.All(type => type.StartsWith("video/", StringComparison.OrdinalIgnoreCase)))
        {
            return FormFieldType.Video;
        }

        return types.Length > 0 && types.All(type => type.StartsWith("audio/", StringComparison.OrdinalIgnoreCase))
            ? FormFieldType.Audio
            : FormFieldType.File;
    }

    private static FieldVisibilityRule? MapVisibility(JsonElement rule, string fieldId)
    {
        if (rule.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return new FieldVisibilityRule
        {
            DependsOnFieldId = rule.RequiredText("dependsOnFieldId"),
            Operator = MapOperator(rule.Text("operator"), fieldId),
            MatchValue = ToValue(rule.Property("value")),
        };
    }

    private static ComparisonOperator MapOperator(string? name, string fieldId) => name?.ToUpperInvariant() switch
    {
        "EQUALS" => ComparisonOperator.Equals,
        "NOTEQUALS" => ComparisonOperator.NotEquals,
        "GT" => ComparisonOperator.GreaterThan,
        "GTE" => ComparisonOperator.GreaterThanOrEqual,
        "LT" => ComparisonOperator.LessThan,
        "LTE" => ComparisonOperator.LessThanOrEqual,
        "CONTAINS" => ComparisonOperator.Contains,
        "ISEMPTY" => ComparisonOperator.IsEmpty,
        "ISNOTEMPTY" => ComparisonOperator.IsNotEmpty,
        "IN" => ComparisonOperator.In,
        _ => throw new FormPackageException($"The visibility rule of field '{fieldId}' uses the operator '{name}', which this SDK version does not support."),
    };

    private static object? ToValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        JsonValueKind.String => value.GetString(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number when value.TryGetInt64(out var number) => number,
        JsonValueKind.Number => value.GetDouble(),
        _ => value.Clone(),
    };
}
