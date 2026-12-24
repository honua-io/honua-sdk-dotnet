// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;

namespace Honua.Sdk.Abstractions.Http;

internal static class HttpWriteOutcome
{
    private static readonly HttpRequestOptionsKey<bool> ReadOnlyKey = new("Honua.Sdk.ReadOnlyRequest");

    public static void MarkRead(this HttpRequestMessage request) => request.Options.Set(ReadOnlyKey, true);

    public static async Task<HttpResponseMessage> PostReadAsync(
        this HttpClient http, Uri uri, HttpContent content, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, uri) { Content = content };
        request.MarkRead();
        return await http.SendOrFailAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public static bool IsWrite(HttpRequestMessage? request) =>
        request is not null
        && request.Method != HttpMethod.Get
        && request.Method != HttpMethod.Head
        && request.Method != HttpMethod.Options
        && request.Method != HttpMethod.Trace
        && !(request.Options.TryGetValue(ReadOnlyKey, out var readOnly) && readOnly)
        && (request.WasSent() || !request.IsSigningIn());

    public static bool MayHaveCommitted(HttpRequestMessage? request, int status) =>
        IsWrite(request) && LeavesOutcomeUnknown(status);

    public static bool EarlierReplyWasLost(HttpRequestMessage? request) => request?.WasReplyLost() == true && IsWrite(request);

    public static bool LeavesOutcomeUnknown(int status) =>
        status is >= 200 and < 300 or (int)HttpStatusCode.RequestTimeout or >= 500 and not (int)HttpStatusCode.NotImplemented;
}
