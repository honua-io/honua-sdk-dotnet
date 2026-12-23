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
        var failed = exception as HonuaHttpException;
        var receipt = (exception as HonuaException)?.FailureReceipt ?? HonuaHttpFailure.FromTransport(exception).Receipt!;
        var message = HonuaSceneUriSecurity.ScrubSecret(exception.Message, secretToken);
        return new HonuaHttpException(
            failed is null ? $"{context}: {message}" : message ?? context,
            new HonuaHttpFailure
            {
                StatusCode = failed?.StatusCode,
                ResponseBody = HonuaSceneUriSecurity.ScrubSecret(failed?.ResponseBody, secretToken),
                Receipt = HonuaSceneUriSecurity.ScrubReceipt(receipt, secretToken),
            });
    }
}
