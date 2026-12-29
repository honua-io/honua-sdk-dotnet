// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Xml;

namespace Honua.Sdk.Abstractions.Http;

internal sealed class HonuaResponseReader(Func<string, HonuaHttpFailure, HonuaHttpException> createException)
{
    private bool AnswersWrite { get; init; }

    private HttpResponseMessage? Refusal { get; init; }

    public static HonuaResponseReader Default { get; } = new(static (message, failure) => new HonuaHttpException(message, failure));

    public HonuaResponseReader AnswerTo(HttpRequestMessage? request) =>
        new(createException) { AnswersWrite = HttpWriteOutcome.IsWrite(request) };

    public HonuaResponseReader AnswerIn(HttpResponseMessage response) => new(createException)
    {
        AnswersWrite = HttpWriteOutcome.IsWrite(response.RequestMessage),
        Refusal = response.IsSuccessStatusCode ? null : response,
    };

    public HonuaResponseReader AnswerToWrite() => new(createException) { AnswersWrite = true };

    public T Read<T>(string body, JsonTypeInfo<T> typeInfo, string answer)
        => Interpret(body, answer, () => JsonSerializer.Deserialize(body, typeInfo));

    public JsonDocument ReadDocument(string body, string answer)
    {
        var document = Interpret(body, answer, () => JsonDocument.Parse(body));
        if (document.RootElement.ValueKind != JsonValueKind.Null)
        {
            return document;
        }

        document.Dispose();
        throw Invalid($"The {answer} is empty.", body);
    }

    public T? ReadOrDefault<T>(string body, JsonTypeInfo<T> typeInfo, string answer)
        => Attempt(body, answer, () => JsonSerializer.Deserialize(body, typeInfo));

    public T Interpret<T>(string? body, string answer, Func<T?> parse)
        => Attempt(body, answer, parse) ?? throw Invalid($"The {answer} is empty.", body);

    private T? Attempt<T>(string? body, string answer, Func<T?> parse)
    {
        try
        {
            return parse();
        }
        catch (Exception ex) when (IsUnreadable(ex))
        {
            throw Invalid($"The {answer} is not readable: {ex.Message}", body, ex);
        }
    }

    public static bool IsUnreadable(Exception exception)
        => exception is JsonException or NotSupportedException or InvalidOperationException
            or FormatException or KeyNotFoundException or InvalidDataException or XmlException;

    public HonuaHttpException Invalid(string message, string? body = null, Exception? innerException = null)
    {
        if (Refusal is { } refusal)
        {
            return createException(message, HonuaHttpFailure.FromResponse(refusal, body) with { InnerException = innerException });
        }

        var failure = HonuaHttpFailure.InvalidResponse(body, innerException);
        return createException(message, AnswersWrite ? failure.WithUnknownWriteOutcome() : failure);
    }
}
