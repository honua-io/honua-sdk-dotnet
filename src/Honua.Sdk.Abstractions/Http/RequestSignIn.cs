// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Http;

// Tells the wait for a credential from the wait for an answer: a request that still waits for a credential has not reached the server.
internal static class RequestSignIn
{
    private static readonly HttpRequestOptionsKey<bool> SigningInKey = new("Honua.Sdk.SigningIn");
    private static readonly HttpRequestOptionsKey<bool> SentKey = new("Honua.Sdk.Sent");
    private static readonly HttpRequestOptionsKey<bool> ReplyLostKey = new("Honua.Sdk.ReplyLost");

    public static void StartSignIn(this HttpRequestMessage request) => request.Options.Set(SigningInKey, true);

    public static void MarkReplyLost(this HttpRequestMessage request) => request.Options.Set(ReplyLostKey, true);

    public static bool WasReplyLost(this HttpRequestMessage request) => request.Options.TryGetValue(ReplyLostKey, out var lost) && lost;

    // A server that refuses the credential has not acted on the request, but an earlier attempt whose reply was lost may have.
    public static void TakeBackSend(this HttpRequestMessage request) =>
        request.Options.Set(SentKey, request.WasReplyLost());

    public static async Task<T> SignInAsync<T>(this HttpRequestMessage request, Func<Task<T>> getCredential)
    {
        request.StartSignIn();
        try
        {
            var credential = await getCredential().ConfigureAwait(false);
            request.Options.Set(SentKey, true);
            request.Options.Set(SigningInKey, false);
            return credential;
        }
        catch (HonuaHttpException refusal) when (HttpWriteOutcome.IsWrite(request))
        {
            throw refusal.AfterPossibleCommit();
        }
    }

    public static Task SignInAsync(this HttpRequestMessage request, Func<Task> addCredential) => request.SignInAsync(async () =>
    {
        await addCredential().ConfigureAwait(false);
        return true;
    });

    public static bool IsSigningIn(this HttpRequestMessage request) =>
        request.Options.TryGetValue(SigningInKey, out var signingIn) && signingIn;

    public static bool WasSent(this HttpRequestMessage request) =>
        request.Options.TryGetValue(SentKey, out var sent) && sent;
}
