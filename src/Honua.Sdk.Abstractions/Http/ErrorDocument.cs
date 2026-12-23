// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;

namespace Honua.Sdk.Abstractions.Http;

// An error a server sent with a success status, as an "error" envelope or as a problem document.
internal readonly record struct ErrorDocument(int? Status)
{
    private const int MaxLength = 256 * 1024;

    public static ErrorDocument? Find(HttpResponseMessage response, string? body) => Find(response, body, In);

    // Without its metadata an entity cannot be told from a problem document, so only the media type or a bare envelope marks an error.
    public static ErrorDocument? FindInsteadOfEntity(HttpResponseMessage response, string? body) =>
        IsProblemDocument(response) ? Find(response, body) : Find(response, body, static root => IsBareEnvelope(root) ? In(root) : null);

    private static bool IsProblemDocument(HttpResponseMessage response) =>
        string.Equals(response.Content.Headers.ContentType?.MediaType, "application/problem+json", StringComparison.OrdinalIgnoreCase);

    private static bool IsBareEnvelope(JsonElement root) => root.ValueKind == JsonValueKind.Object
        && root.EnumerateObject().Count() == 1
        && root.TryGetProperty("error", out var error)
        && error.ValueKind == JsonValueKind.Object
        && HasText(error, "code")
        && HasText(error, "message");

    private static ErrorDocument? Find(HttpResponseMessage response, string? body, Func<JsonElement, ErrorDocument?> read)
    {
        if (!response.IsSuccessStatusCode || body is null or { Length: > MaxLength } || !MayBeError(body))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return read(document.RootElement);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool MayBeError(string body) =>
        body.Contains("\"error\"", StringComparison.Ordinal) || body.Contains("\"status\"", StringComparison.Ordinal);

    private static ErrorDocument? In(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || IsData(root))
        {
            return null;
        }

        if (root.TryGetProperty("error", out var error) && IsEnvelope(root, error))
        {
            return new ErrorDocument(error.ValueKind == JsonValueKind.Object ? StatusOf(error, "code") : null);
        }

        return StatusOf(root, "status") is { } status && (HasText(root, "title") || HasText(root, "detail"))
            ? new ErrorDocument(status)
            : null;
    }

    // A feature or an entity can have fields of its own named "error", "status" and "title".
    private static bool IsData(JsonElement root) => root.TryGetProperty("@odata.context", out _)
        || (root.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String && type.GetString() is "Feature" or "FeatureCollection");

    private static bool IsEnvelope(JsonElement root, JsonElement error) => error.ValueKind == JsonValueKind.Object
        ? HasText(error, "message") || error.TryGetProperty("code", out _)
        : ServerExplanation.IsError(error) && root.EnumerateObject().Count() == 1;

    private static bool HasText(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String;

    private static int? StatusOf(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var value))
        {
            return null;
        }

        var text = value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText();
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var status) && status is >= 400 and < 600
            ? status
            : null;
    }
}
