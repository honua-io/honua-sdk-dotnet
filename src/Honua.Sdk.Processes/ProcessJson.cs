// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Processes.Exceptions;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.Processes;

internal static class ProcessJson
{
    private const string RawOutputId = "output";

    internal static JsonElement Object(params (string Name, string Value)[] members)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var (name, value) in members)
            {
                writer.WriteString(name, value);
            }

            writer.WriteEndObject();
        }

        return JsonElement.Parse(buffer.WrittenSpan);
    }

    internal static HonuaProcessResults ToResults(HonuaProcessExecutionResponse response)
    {
        if (response.Document is { } document)
        {
            return document;
        }

        var mediaType = response.MediaType ?? "application/octet-stream";
        if (!IsJson(mediaType))
        {
            return SingleOutput(ToValue(response.RawContent, mediaType));
        }

        var content = ParseJson(response.RawContent);
        return content.ValueKind == JsonValueKind.Object
            ? new HonuaProcessResults
            {
                Outputs = content.EnumerateObject().ToDictionary(member => member.Name, member => member.Value, StringComparer.Ordinal)
            }
            : SingleOutput(content);
    }

    private static HonuaProcessResults SingleOutput(JsonElement value) =>
        new() { Outputs = new Dictionary<string, JsonElement>(StringComparer.Ordinal) { [RawOutputId] = value } };

    private static JsonElement ToValue(ReadOnlyMemory<byte> content, string mediaType) =>
        mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase)
            ? Object(("value", Encoding.UTF8.GetString(content.Span)), ("mediaType", mediaType))
            : Object(("value", Convert.ToBase64String(content.Span)), ("mediaType", mediaType), ("encoding", "base64"));

    private static bool IsJson(string mediaType) =>
        MediaTypeHeaderValue.TryParse(mediaType, out var parsed) && parsed.MediaType is { } name &&
        (name.Equals("application/json", StringComparison.OrdinalIgnoreCase) || name.EndsWith("+json", StringComparison.OrdinalIgnoreCase));

    private static JsonElement ParseJson(ReadOnlyMemory<byte> content)
    {
        try
        {
            return JsonElement.Parse(content.Span);
        }
        catch (JsonException error)
        {
            throw new HonuaProcessesException(
                "Raw process results are labelled as JSON but could not be parsed.",
                HonuaHttpFailure.InvalidResponse(innerException: error));
        }
    }
}
