// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Migration;

/// <summary>Imports Fulcrum app schemas and GeoJSON or CSV record exports into portable SDK contracts.</summary>
public static class FulcrumImporter
{
    /// <summary>Maps a Fulcrum app schema JSON document into a portable form definition.</summary>
    public static MigratedForm ImportForm(string appSchemaJson, string? formId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appSchemaJson);

        var app = ParseAppSchema(appSchemaJson);
        if (app.ValueKind != JsonValueKind.Object
            || !app.TryGetProperty("elements", out var elements)
            || elements.ValueKind != JsonValueKind.Array)
        {
            throw new MigrationImportException("Fulcrum app schema has no 'elements' array.");
        }

        var appName = app.Text("name") ?? "Fulcrum Import";
        var skipped = new List<string>();
        var fields = new List<FormField>();
        MapElements(elements, fields, skipped);
        MigratedFields.InsertGeometry(fields, FormFieldType.Location);

        var resolvedFormId = string.IsNullOrWhiteSpace(formId) ? Slug.From(appName) : formId;
        var form = new FormDefinition
        {
            FormId = resolvedFormId,
            Name = appName,
            Description = "Imported from a Fulcrum app export.",
            Sections =
            [
                new FormSection { SectionId = "imported", Label = appName, Fields = fields },
            ],
        };

        return new MigratedForm(form, [], skipped);
    }

    /// <summary>Maps a Fulcrum GeoJSON FeatureCollection or Feature into field records keyed to a form.</summary>
    public static MigratedForm ImportGeoJsonRecords(FormDefinition form, string geoJson)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentException.ThrowIfNullOrWhiteSpace(geoJson);

        var context = new ImportContext(form.FormId, FieldIds(form));
        var records = new List<FieldRecord>();
        var skipped = new List<string>();
        var root = ParseGeoJsonRoot(geoJson);
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new MigrationImportException("Fulcrum GeoJSON export is not a FeatureCollection or Feature.");
        }

        var features = root.TryGetProperty("features", out var f) && f.ValueKind == JsonValueKind.Array
            ? f.EnumerateArray()
            : Single(root);

        var index = 0;
        foreach (var feature in features)
        {
            index++;
            if (feature.ValueKind != JsonValueKind.Object
                || !feature.TryGetProperty("properties", out var props)
                || props.ValueKind != JsonValueKind.Object)
            {
                skipped.Add($"feature #{index} (no properties)");
                continue;
            }

            var record = MapGeoJsonRecord(props, context);
            if (GeoJsonGeometryReader.TryRead(feature, record) is { } reason)
            {
                skipped.Add(ExportedId(props) is { } id ? $"record {id} ({reason})" : $"feature #{index} ({reason})");
                continue;
            }

            records.Add(record);
        }

        return new MigratedForm(form, records, skipped);
    }

    /// <summary>Maps a Fulcrum CSV record export into field records keyed to a form.</summary>
    public static MigratedForm ImportCsvRecords(FormDefinition form, string csv)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentException.ThrowIfNullOrWhiteSpace(csv);

        var rows = Csv.Parse(csv);
        if (rows.Count < 2)
        {
            return new MigratedForm(form, [], rows.Count == 0 ? ["empty CSV"] : []);
        }

        var header = rows[0];
        var fieldIds = FieldIds(form);
        var records = new List<FieldRecord>();
        var skipped = new List<string>();
        var latIdx = IndexOf(header, "latitude", "lat", "_latitude");
        var lonIdx = IndexOf(header, "longitude", "lon", "lng", "_longitude");
        var idIdx = IndexOf(header, "fulcrum_id", "_record_id");

        for (var r = 1; r < rows.Count; r++)
        {
            var cells = rows[r];
            if (cells.Count == 0 || cells.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            var recordId = HasText(cells, idIdx)
                ? cells[idIdx]
                : Guid.NewGuid().ToString("n");
            var record = new FieldRecord
            {
                RecordId = recordId,
                FormId = form.FormId,
                Status = RecordStatus.Submitted,
                Location = ReadCsvPoint(cells, latIdx, lonIdx),
            };

            if (record.Location is null && (HasText(cells, latIdx) || HasText(cells, lonIdx)))
            {
                skipped.Add(HasText(cells, idIdx) ? $"record {recordId} (unreadable coordinates)" : $"row #{r} (unreadable coordinates)");
                continue;
            }

            CopyCsvValues(header, cells, new CsvRowTarget(fieldIds, record));
            records.Add(record);
        }

        return new MigratedForm(form, records, skipped);
    }

    private static JsonElement ParseAppSchema(string appSchemaJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(appSchemaJson);
            return ResolveApp(doc.RootElement).Clone();
        }
        catch (JsonException ex)
        {
            throw new MigrationImportException($"Fulcrum app schema is not valid JSON: {ex.Message}", ex);
        }
    }

    private static JsonElement ParseGeoJsonRoot(string geoJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(geoJson);
            return doc.RootElement.Clone();
        }
        catch (JsonException ex)
        {
            throw new MigrationImportException($"Fulcrum GeoJSON export is not valid JSON: {ex.Message}", ex);
        }
    }

    private static string? ExportedId(JsonElement props) => props.Text("fulcrum_id") ?? props.Text("_record_id");

    private static FieldRecord MapGeoJsonRecord(JsonElement props, ImportContext context)
    {
        var record = new FieldRecord
        {
            RecordId = ExportedId(props) ?? Guid.NewGuid().ToString("n"),
            FormId = context.FormId,
            Status = RecordStatus.Submitted,
        };

        foreach (var prop in props.EnumerateObject())
        {
            if (IsFulcrumSystemColumn(prop.Name) || !context.FieldIds.Contains(prop.Name))
            {
                continue;
            }

            record.Values[prop.Name] = JsonValueConverter.ToClrValue(prop.Value);
        }

        return record;
    }

    private static void CopyCsvValues(
        IReadOnlyList<string> header,
        IReadOnlyList<string> cells,
        CsvRowTarget target)
    {
        for (var c = 0; c < header.Count && c < cells.Count; c++)
        {
            var column = header[c];
            if (IsFulcrumSystemColumn(column) || !target.FieldIds.Contains(column))
            {
                continue;
            }

            var raw = cells[c];
            if (!string.IsNullOrEmpty(raw))
            {
                target.Record.Values[column] = raw;
            }
        }
    }

    private static void MapElements(JsonElement elements, List<FormField> fields, List<string> skipped)
    {
        foreach (var element in elements.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var dataName = element.Text("data_name") ?? element.Text("key");
            var elementType = element.Text("type");

            if (string.Equals(elementType, "Section", StringComparison.OrdinalIgnoreCase)
                || string.Equals(elementType, "Repeatable", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrWhiteSpace(dataName))
                {
                    skipped.Add($"{dataName} ({elementType} flattened)");
                }

                if (element.TryGetProperty("elements", out var children) && children.ValueKind == JsonValueKind.Array)
                {
                    MapElements(children, fields, skipped);
                }

                continue;
            }

            if (string.IsNullOrWhiteSpace(dataName))
            {
                continue;
            }

            if (MapFulcrumType(elementType) is not { } fieldType)
            {
                skipped.Add($"{dataName} ({elementType ?? "unknown type"})");
                continue;
            }

            var field = new FormField
            {
                FieldId = dataName,
                Label = element.Text("label") ?? dataName,
                Type = fieldType,
                SourceFieldName = dataName,
                Required = element.TryGetProperty("required", out var req) && req.ValueKind == JsonValueKind.True,
                Choices = ReadChoices(element),
            };
            MigratedFields.AddDistinct(fields, field, skipped);
        }
    }

    private static List<FieldChoice> ReadChoices(JsonElement element)
    {
        if (!element.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var result = new List<FieldChoice>();
        foreach (var choice in choices.EnumerateArray())
        {
            var value = choice.Text("value");
            if (string.IsNullOrEmpty(value))
            {
                continue;
            }

            result.Add(new FieldChoice { Value = value, Label = choice.Text("label") ?? value });
        }

        return result;
    }

    private static FormFieldType? MapFulcrumType(string? type) => type switch
    {
        "TextField" or "TextArea" or "TextAreaField" => FormFieldType.Text,
        "CalculatedField" => FormFieldType.Calculated,
        "ChoiceField" => FormFieldType.SingleChoice,
        "ClassificationField" => FormFieldType.Classification,
        "YesNoField" => FormFieldType.YesNo,
        "DateTimeField" or "DateField" => FormFieldType.DateTime,
        "TimeField" => FormFieldType.Time,
        "PhotoField" => FormFieldType.Photo,
        "VideoField" => FormFieldType.Video,
        "AudioField" => FormFieldType.Audio,
        "SignatureField" => FormFieldType.Signature,
        "BarcodeField" => FormFieldType.Barcode,
        "AddressField" => FormFieldType.Address,
        "HyperlinkField" => FormFieldType.Hyperlink,
        "RecordLinkField" => FormFieldType.RecordLink,
        "IntegerField" or "DecimalField" or "NumericField" => FormFieldType.Numeric,
        _ => null,
    };

    private static JsonElement ResolveApp(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty("form", out var form) && form.ValueKind == JsonValueKind.Object)
            {
                return form;
            }

            if (root.TryGetProperty("app", out var app) && app.ValueKind == JsonValueKind.Object)
            {
                return app;
            }
        }

        return root;
    }

    private static HashSet<string> FieldIds(FormDefinition form)
        => form.Sections.SelectMany(s => s.Fields).Select(f => f.FieldId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static bool IsFulcrumSystemColumn(string name) => name.ToUpperInvariant() switch
    {
        "FULCRUM_ID" or "_RECORD_ID" or "_PROJECT" or "_ASSIGNED_TO" or "_STATUS"
            or "_LATITUDE" or "_LONGITUDE" or "LATITUDE" or "LONGITUDE"
            or "_CREATED_AT" or "_UPDATED_AT" or "_CREATED_BY" or "_UPDATED_BY"
            or "_VERSION" or "_CHANGESET_ID" or "_GEOMETRY" or "GEOMETRY" => true,
        _ => false,
    };

    private static FieldGeoPoint? ReadCsvPoint(IReadOnlyList<string> cells, int latIdx, int lonIdx)
    {
        if (latIdx < 0 || lonIdx < 0 || latIdx >= cells.Count || lonIdx >= cells.Count)
        {
            return null;
        }

        if (double.TryParse(cells[latIdx], NumberStyles.Float, CultureInfo.InvariantCulture, out var lat)
            && double.TryParse(cells[lonIdx], NumberStyles.Float, CultureInfo.InvariantCulture, out var lon)
            && double.IsFinite(lat) && double.IsFinite(lon))
        {
            return new FieldGeoPoint(lat, lon);
        }

        return null;
    }

    private static bool HasText(IReadOnlyList<string> cells, int index)
        => index >= 0 && index < cells.Count && !string.IsNullOrWhiteSpace(cells[index]);

    private static int IndexOf(IReadOnlyList<string> header, params string[] candidates)
    {
        for (var i = 0; i < header.Count; i++)
        {
            if (candidates.Any(c => string.Equals(header[i], c, StringComparison.OrdinalIgnoreCase)))
            {
                return i;
            }
        }

        return -1;
    }

    private static IEnumerable<JsonElement> Single(JsonElement element)
    {
        yield return element;
    }

    private sealed record ImportContext(string FormId, HashSet<string> FieldIds);

    private sealed record CsvRowTarget(HashSet<string> FieldIds, FieldRecord Record);
}
