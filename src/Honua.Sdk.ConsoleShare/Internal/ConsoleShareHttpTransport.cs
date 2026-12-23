// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.ConsoleShare.Internal;

internal sealed record ConsoleShareJsonRequest<T>
    where T : class
{
    public required HttpRequestMessage Message { get; init; }
    public required JsonTypeInfo<T> TypeInfo { get; init; }
    public required string Operation { get; init; }
    public string PayloadLabel { get; init; } = "response envelope";
}

internal sealed class ConsoleShareHttpTransport(HttpClient http, string defaultErrorMessage)
{
    public async Task<T> SendForJsonAsync<T>(
        ConsoleShareJsonRequest<T> request,
        CancellationToken cancellationToken)
        where T : class
    {
        request.Message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using HttpResponseMessage response = await http.SendOrFailAsync(request.Message, cancellationToken).ConfigureAwait(false);
        string body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);

        HttpProblemResponse.EnsureSuccess(response, body, defaultErrorMessage);
        return HonuaResponseReader.Default.AnswerTo(request.Message)
            .Read(body, request.TypeInfo, $"{request.Operation} {request.PayloadLabel}");
    }

    public async Task SendForNoContentAsync(HttpRequestMessage message, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await http.SendOrFailAsync(message, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            string body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
            throw HttpProblemResponse.CreateException(response, body, defaultErrorMessage);
        }
    }

    public static StringContent JsonContent<T>(T value, JsonTypeInfo<T> typeInfo)
    {
        string json = JsonSerializer.Serialize(value, typeInfo);
        return new StringContent(json, Encoding.UTF8, "application/json");
    }
}
