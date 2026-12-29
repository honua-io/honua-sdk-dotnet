// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Forms;

// Gives a captured answer and the same answer reloaded from JSON one representation:
// null, bool, FieldNumber, string, or a list of these.
internal static class FieldValue
{
    private const string DateFormat = "yyyy-MM-dd";
    private const string DateTimeFormat = "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK";

    public static object? Canonical(object? value) => value switch
    {
        null or bool or string or FieldNumber => value,
        JsonElement element => FromJson(element),
        JsonNode node => FromJson(ParseNode(node)),
        sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal
            => new FieldNumber(((IFormattable)value).ToString(null, CultureInfo.InvariantCulture)),
        DateOnly date => date.ToString(DateFormat, CultureInfo.InvariantCulture),
        TimeOnly time => time.ToTimeSpan().ToString("c", CultureInfo.InvariantCulture),
        DateTime dateTime => dateTime.ToString(DateTimeFormat, CultureInfo.InvariantCulture),
        DateTimeOffset instant => instant.ToString(DateTimeFormat, CultureInfo.InvariantCulture),
        Uri uri => uri.OriginalString,
        byte[] bytes => Convert.ToBase64String(bytes),
        _ when IsObject(value) => ObjectText(value),
        IEnumerable items => items.Cast<object?>().Select(item => Canonical(RequireReadable(item))).ToArray(),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };

    public static string Text(object? value) => Canonical(value) switch
    {
        null => string.Empty,
        bool flag => flag ? "true" : "false",
        FieldNumber number => number.Text,
        IReadOnlyList<object?> items => string.Join(' ', items.Select(Text)),
        var text => (string)text,
    };

    public static bool IsMissing(object? value) => Canonical(value) switch
    {
        null => true,
        string text => string.IsNullOrWhiteSpace(text),
        IReadOnlyList<object?> items => items.Count == 0,
        _ => false,
    };

    public static bool IsNull(object? value)
        => value is null or JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined };

    public static bool TryToNumber(object? value, out double number)
    {
        switch (Canonical(value))
        {
            case FieldNumber parsed:
                number = parsed.Value;
                return double.IsFinite(number);
            case string text:
                return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && double.IsFinite(number);
            default:
                number = default;
                return false;
        }
    }

    public static void WriteJson(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case JsonElement element:
                WriteElement(writer, element);
                return;
            case JsonNode node:
                WriteElement(writer, ParseNode(node));
                return;
            case not null when MembersOf(value) is { } members:
                WriteObject(writer, members);
                return;
            case not null when ToElement(value) is { } structured:
                WriteElement(writer, structured);
                return;
            case IEnumerable items and not string and not byte[]:
                writer.WriteStartArray();
                foreach (var item in items)
                {
                    WriteJson(writer, RequireReadable(item));
                }

                writer.WriteEndArray();
                return;
            default:
                WriteScalar(writer, value);
                return;
        }
    }

    private static object? FromJson(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString(),
        JsonValueKind.Number => new FieldNumber(element.GetRawText()),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Array => element.EnumerateArray().Select(item => FromJson(item)).ToArray(),
        JsonValueKind.Object => ObjectText(element),
        _ => null,
    };

    private static bool IsObject(object value)
        => value is FieldAddressValue or FieldRecordLinkValue or FieldBarcodeValue or FieldGeoPoint
            || MembersOf(value) is not null;

    private static IEnumerable<KeyValuePair<string, object?>>? MembersOf(object value) => value switch
    {
        IDictionary members => members.Keys.Cast<object>().Select(key => KeyValuePair.Create(Text(key), members[key])),
        IEnumerable<KeyValuePair<string, object?>> members => members,
        IEnumerable<KeyValuePair<string, string?>> members => members.Select(member => KeyValuePair.Create(member.Key, (object?)member.Value)),
        _ => null,
    };

    private static object? RequireReadable(object? item)
        => item?.GetType() is { IsGenericType: true } type && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>)
            ? throw new NotSupportedException($"An answer holds entries of type {type}, which cannot be read. Hold the answer in a Dictionary<string, object?>.")
            : item;

    private static JsonElement ParseNode(JsonNode node)
    {
        using var document = JsonDocument.Parse(node.ToJsonString());
        return document.RootElement.Clone();
    }

    private static JsonElement? ToElement(object value) => value switch
    {
        FieldAddressValue address => JsonSerializer.SerializeToElement(address, FieldValueJsonContext.Default.FieldAddressValue),
        FieldRecordLinkValue link => JsonSerializer.SerializeToElement(link, FieldValueJsonContext.Default.FieldRecordLinkValue),
        FieldBarcodeValue barcode => JsonSerializer.SerializeToElement(barcode, FieldValueJsonContext.Default.FieldBarcodeValue),
        FieldGeoPoint point => JsonSerializer.SerializeToElement(point, FieldValueJsonContext.Default.FieldGeoPoint),
        _ => null,
    };

    private static string ObjectText(object value)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            WriteJson(writer, value);
        }

        var json = Encoding.UTF8.GetString(buffer.ToArray());
        return json == "{}" ? string.Empty : json;
    }

    private static void WriteObject(Utf8JsonWriter writer, IEnumerable<KeyValuePair<string, object?>> members)
    {
        writer.WriteStartObject();
        foreach (var (name, value) in members.Where(member => !IsNull(member.Value)))
        {
            writer.WritePropertyName(JsonNamingPolicy.CamelCase.ConvertName(name));
            WriteJson(writer, value);
        }

        writer.WriteEndObject();
    }

    // Serializer settings decide property casing and whether nulls are written, so neither may affect the text.
    private static void WriteElement(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var member in element.EnumerateObject().Where(member => member.Value.ValueKind != JsonValueKind.Null))
                {
                    writer.WritePropertyName(JsonNamingPolicy.CamelCase.ConvertName(member.Name));
                    WriteElement(writer, member.Value);
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                {
                    WriteElement(writer, item);
                }

                writer.WriteEndArray();
                break;
            case JsonValueKind.Undefined:
                writer.WriteNullValue();
                break;
            default:
                element.WriteTo(writer);
                break;
        }
    }

    private static void WriteScalar(Utf8JsonWriter writer, object? value)
    {
        switch (Canonical(value))
        {
            case null:
                writer.WriteNullValue();
                break;
            case bool flag:
                writer.WriteBooleanValue(flag);
                break;
            case FieldNumber number when double.IsFinite(number.Value):
                writer.WriteRawValue(number.Text);
                break;
            default:
                writer.WriteStringValue(Text(value));
                break;
        }
    }
}

// Keeps the written digits, so a reloaded number and its original parse to the same value.
internal readonly record struct FieldNumber(string Text)
{
    public double Value => double.Parse(Text, NumberStyles.Float, CultureInfo.InvariantCulture);
}

[JsonSerializable(typeof(FieldAddressValue))]
[JsonSerializable(typeof(FieldRecordLinkValue))]
[JsonSerializable(typeof(FieldBarcodeValue))]
[JsonSerializable(typeof(FieldGeoPoint))]
internal sealed partial class FieldValueJsonContext : JsonSerializerContext;
