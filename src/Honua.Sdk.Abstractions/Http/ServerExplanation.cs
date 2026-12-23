// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;

namespace Honua.Sdk.Abstractions.Http;

// Reads what the server said went wrong, in any of the JSON shapes the served protocols use.
internal static class ServerExplanation
{
    public static string? In(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return In(document.RootElement);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // An empty text or a null in the "error" member is not an error.
    public static bool IsError(JsonElement error) => error.ValueKind == JsonValueKind.Object || TextOf(error) is not null;

    public static string? OfError(JsonElement error)
    {
        if (error.ValueKind != JsonValueKind.Object)
        {
            return TextOf(error);
        }

        var message = Text(error, "message");
        var detail = FirstDetail(error);
        if (message is null || detail is null)
        {
            return message ?? detail;
        }

        return message.Contains(detail, StringComparison.OrdinalIgnoreCase)
            ? message
            : $"{message.TrimEnd('.', ':', ' ')}: {detail}";
    }

    private static string? In(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var hasError = root.TryGetProperty("error", out var error);
        return (hasError && error.ValueKind == JsonValueKind.Object ? OfError(error) : null)
            ?? Text(root, "message")
            ?? Text(root, "detail")
            ?? Text(root, "description")
            ?? (hasError ? TextOf(error) : null)
            ?? Text(root, "title");
    }

    private static string? FirstDetail(JsonElement error)
    {
        if (!error.TryGetProperty("details", out var details))
        {
            return null;
        }

        var lines = details.ValueKind == JsonValueKind.Array ? details.EnumerateArray().Select(TextOf) : [TextOf(details)];
        return lines.FirstOrDefault(static line => line is not null && !IsCorrelationId(line));
    }

    private static bool IsCorrelationId(string line) => line.StartsWith("CorrelationId", StringComparison.OrdinalIgnoreCase)
        || line.StartsWith("Correlation ID", StringComparison.OrdinalIgnoreCase);

    private static string? Text(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) ? TextOf(value) : null;

    private static string? TextOf(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && value.GetString()?.Trim() is { Length: > 0 } text ? text : null;
}
