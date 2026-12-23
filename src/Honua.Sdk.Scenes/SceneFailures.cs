// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Scenes;

internal static class SceneFailures
{
    public static HonuaHttpException Invalid(string message, Exception? innerException = null)
        => new(message, HonuaHttpFailure.InvalidResponse(innerException: innerException));

    public static HonuaHttpException Rejected(string message)
        => new(message, HonuaHttpFailure.FromClient(HonuaFailureKind.Validation, "scene_request_rejected"));

    public static HonuaHttpException Misconfigured(string message)
        => new(message, HonuaHttpFailure.FromClient(HonuaFailureKind.Configuration, "invalid_configuration"));

    public static HonuaHttpException Scrub(Exception exception, string? secretToken, string context)
    {
        var failure = HonuaHttpFailure.FromCause(exception);
        var message = HonuaSceneUriSecurity.ScrubSecret(exception.Message, secretToken);
        return new HonuaHttpException(
            exception is HonuaHttpException ? message ?? context : $"{context}: {message}",
            new HonuaHttpFailure
            {
                StatusCode = failure.StatusCode,
                ResponseBody = HonuaSceneUriSecurity.ScrubSecret(failure.ResponseBody, secretToken),
                Receipt = failure.Receipt is { } receipt ? HonuaSceneUriSecurity.ScrubReceipt(receipt, secretToken) : null,
            });
    }
}
