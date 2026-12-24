// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Field.Forms;

namespace Honua.Sdk.Field.Migration;

/// <summary>Imports a GeoServices REST feature-layer schema JSON document into a portable form definition.</summary>
public static class Survey123LayerImporter
{
    /// <summary>Maps a feature-layer schema JSON document into a portable form definition.</summary>
    public static MigratedForm Import(string layerSchemaJson, string? formId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(layerSchemaJson);

        var layer = ParseLayer(layerSchemaJson);
        if (layer.ValueKind != JsonValueKind.Object
            || !layer.TryGetProperty("fields", out var fields)
            || fields.ValueKind != JsonValueKind.Array)
        {
            throw new MigrationImportException("Survey123 layer schema has no 'fields' array.");
        }

        var layerName = layer.Text("name") ?? "Survey123 Import";
        var context = new LayerImportContext(
            layer.Text("objectIdField") ?? "objectid",
            layer.Text("globalIdField") ?? "globalid");

        foreach (var fieldElement in fields.EnumerateArray())
        {
            MapField(fieldElement, context);
        }

        if (layer.Text("geometryType") is { } geometryType && MapGeometryType(geometryType) is { } geomType)
        {
            MigratedFields.InsertGeometry(context.FormFields, geomType);
        }

        var resolvedFormId = string.IsNullOrWhiteSpace(formId) ? Slug.From(layerName) : formId;
        var form = new FormDefinition
        {
            FormId = resolvedFormId,
            Name = layerName,
            Description = "Imported from a Survey123 feature layer.",
            Sections = [new FormSection { SectionId = "imported", Label = layerName, Fields = context.FormFields }],
        };

        return new MigratedForm(form, [], context.Skipped);
    }

    private static JsonElement ParseLayer(string layerSchemaJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(layerSchemaJson);
            return ResolveLayer(doc.RootElement).Clone();
        }
        catch (JsonException ex)
        {
            throw new MigrationImportException($"Survey123 layer schema is not valid JSON: {ex.Message}", ex);
        }
    }

    private static void MapField(JsonElement fieldElement, LayerImportContext context)
    {
        var name = fieldElement.Text("name");
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        if (IsSystemField(name, context.ObjectIdField, context.GlobalIdField))
        {
            context.Skipped.Add($"{name} (system field)");
            return;
        }

        var fieldTypeToken = fieldElement.Text("type");
        if (MapFieldType(fieldTypeToken) is not { } mapped)
        {
            context.Skipped.Add($"{name} ({fieldTypeToken ?? "unknown type"})");
            return;
        }

        var alias = fieldElement.Text("alias");
        var label = !string.IsNullOrWhiteSpace(alias) ? alias : name;
        var (type, choices) = ApplyDomain(fieldElement, mapped);
        var required = fieldElement.TryGetProperty("nullable", out var nl) && nl.ValueKind == JsonValueKind.False;

        var field = new FormField
        {
            FieldId = name,
            Label = label,
            Type = type,
            SourceFieldName = name,
            Required = required,
            Choices = choices,
        };
        MigratedFields.AddDistinct(context.FormFields, field, context.Skipped);
    }

    private static JsonElement ResolveLayer(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("layers", out var layers)
            && layers.ValueKind == JsonValueKind.Array
            && layers.GetArrayLength() > 0)
        {
            return layers[0];
        }

        return root;
    }

    private static (FormFieldType Type, IReadOnlyList<FieldChoice> Choices) ApplyDomain(
        JsonElement field,
        FormFieldType fallback)
    {
        if (!field.TryGetProperty("domain", out var domain) || domain.ValueKind != JsonValueKind.Object)
        {
            return (fallback, []);
        }

        var domainType = domain.Text("type");
        if (!string.Equals(domainType, "codedValue", StringComparison.OrdinalIgnoreCase)
            || !domain.TryGetProperty("codedValues", out var coded)
            || coded.ValueKind != JsonValueKind.Array)
        {
            return (fallback, []);
        }

        var choices = new List<FieldChoice>();
        foreach (var cv in coded.EnumerateArray())
        {
            var code = cv.TryGetProperty("code", out var c) ? StringifyCode(c) : null;
            if (code is null)
            {
                continue;
            }

            var name = cv.Text("name") ?? code;
            choices.Add(new FieldChoice { Value = code, Label = name });
        }

        return choices.Count > 0 ? (FormFieldType.SingleChoice, choices) : (fallback, []);
    }

    private static string? StringifyCode(JsonElement code) => code.ValueKind switch
    {
        JsonValueKind.String => code.GetString(),
        JsonValueKind.Number => code.GetRawText(),
        _ => null,
    };

    private static bool IsSystemField(string name, string? oidField, string? globalIdField)
    {
        if (string.Equals(name, oidField, StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, globalIdField, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return name.ToUpperInvariant() switch
        {
            "OBJECTID" or "FID" or "GLOBALID" or "SHAPE" or "SHAPE_LENGTH" or "SHAPE_AREA"
                or "SHAPE__LENGTH" or "SHAPE__AREA"
                or "CREATED_USER" or "CREATED_DATE" or "LAST_EDITED_USER" or "LAST_EDITED_DATE"
                or "CREATIONDATE" or "CREATOR" or "EDITDATE" or "EDITOR" => true,
            _ => false,
        };
    }

    private static FormFieldType? MapFieldType(string? fieldType) => fieldType switch
    {
        "esriFieldTypeString" or "esriFieldTypeXML" => FormFieldType.Text,
        "esriFieldTypeSmallInteger" or "esriFieldTypeInteger"
            or "esriFieldTypeBigInteger"
            or "esriFieldTypeSingle" or "esriFieldTypeDouble" => FormFieldType.Numeric,
        "esriFieldTypeDate" or "esriFieldTypeTimestampOffset" => FormFieldType.DateTime,
        "esriFieldTypeDateOnly" => FormFieldType.Date,
        "esriFieldTypeTimeOnly" => FormFieldType.Time,
        "esriFieldTypeGUID" or "esriFieldTypeGlobalID" => FormFieldType.Text,
        "esriFieldTypeBlob" or "esriFieldTypeRaster" => FormFieldType.File,
        _ => null,
    };

    private static FormFieldType? MapGeometryType(string? geometryType) => geometryType switch
    {
        "esriGeometryPoint" or "esriGeometryMultipoint" => FormFieldType.Location,
        "esriGeometryPolyline" => FormFieldType.GeoTrace,
        "esriGeometryPolygon" or "esriGeometryEnvelope" => FormFieldType.GeoShape,
        _ => null,
    };

    private sealed record LayerImportContext(string ObjectIdField, string GlobalIdField)
    {
        public List<FormField> FormFields { get; } = [];
        public List<string> Skipped { get; } = [];
    }
}
