// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;

namespace Honua.Sdk.AI.Mcp.Internal;

internal static class McpSseResponseParser
{
    private enum SseMatchKind
    {
        None,
        FallbackResponse,
        ExactIdResponse,
    }

    internal static string? ExtractResponsePayload(string sseBody, long? expectedId)
    {
        string? fallbackResponse = null;
        foreach (var eventData in EnumerateEvents(sseBody))
        {
            var match = ClassifyResponse(eventData, expectedId);
            if (match == SseMatchKind.ExactIdResponse)
            {
                return eventData;
            }

            if (match == SseMatchKind.FallbackResponse)
            {
                fallbackResponse ??= eventData;
            }
        }

        return fallbackResponse;
    }

    private static IEnumerable<string> EnumerateEvents(string sseBody)
    {
        var dataLines = new List<string>();
        using var reader = new StringReader(sseBody);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.Length == 0)
            {
                if (dataLines.Count > 0)
                {
                    yield return string.Join('\n', dataLines);
                    dataLines.Clear();
                }

                continue;
            }

            if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                dataLines.Add(line.Length > 5 && line[5] == ' ' ? line[6..] : line[5..]);
            }
        }

        if (dataLines.Count > 0)
        {
            yield return string.Join('\n', dataLines);
        }
    }

    private static SseMatchKind ClassifyResponse(string json, long? expectedId)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return SseMatchKind.None;
            }

            if (!root.TryGetProperty("result", out _) && !root.TryGetProperty("error", out _))
            {
                return SseMatchKind.None;
            }

            if (expectedId.HasValue
                && root.TryGetProperty("id", out var idEl)
                && idEl.ValueKind == JsonValueKind.Number
                && idEl.TryGetInt64(out var numericId)
                && numericId == expectedId.Value)
            {
                return SseMatchKind.ExactIdResponse;
            }

            return SseMatchKind.FallbackResponse;
        }
        catch (JsonException)
        {
            return SseMatchKind.None;
        }
    }
}
