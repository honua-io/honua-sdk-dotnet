// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Honua.Sdk.ConsoleShare.Exceptions;
using Honua.Sdk.ConsoleShare.Models;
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

        using HttpResponseMessage response = await http.SendAsync(request.Message, cancellationToken).ConfigureAwait(false);
        string body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw CreateApiException(response, body);
        }

        return DeserializeRequired(body, request);
    }

    public async Task SendForNoContentAsync(HttpRequestMessage message, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await http.SendAsync(message, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            string body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
            throw CreateApiException(response, body);
        }
    }

    public HonuaConsoleShareApiException CreateApiException(HttpResponseMessage response, string body)
    {
        HonuaFailureReceipt receipt = HonuaFailureReceiptFactory.FromHttpResponse(response, body);
        ConsoleShareProblem? problem = TryParseProblem(body);
        if (problem is not null)
        {
            string message = problem.Detail ?? problem.Title ?? defaultErrorMessage;
            return new HonuaConsoleShareApiException(response.StatusCode, message, body, problem.Title, problem.Detail)
                .WithFailureReceipt(receipt);
        }

        return new HonuaConsoleShareApiException(response.StatusCode, defaultErrorMessage, body)
            .WithFailureReceipt(receipt);
    }

    public static StringContent JsonContent<T>(T value, JsonTypeInfo<T> typeInfo)
    {
        string json = JsonSerializer.Serialize(value, typeInfo);
        return new StringContent(json, Encoding.UTF8, "application/json");
    }

    private static T DeserializeRequired<T>(string body, ConsoleShareJsonRequest<T> request)
        where T : class
    {
        T? value;
        try
        {
            value = JsonSerializer.Deserialize(body, request.TypeInfo);
        }
        catch (JsonException ex)
        {
            throw new HonuaConsoleShareContractException(
                $"Failed to deserialize the {request.Operation} {request.PayloadLabel}.",
                request.Operation,
                body,
                ex);
        }

        return value
            ?? throw new HonuaConsoleShareContractException(
                $"Server returned an empty {request.Operation} {request.PayloadLabel}.",
                request.Operation,
                body);
    }

    private static ConsoleShareProblem? TryParseProblem(string body)
    {
        try
        {
            return JsonSerializer.Deserialize(body, ConsoleShareJsonContext.Default.ConsoleShareProblem);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
