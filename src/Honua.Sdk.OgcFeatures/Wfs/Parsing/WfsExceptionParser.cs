// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Internal.Ogc;
using Honua.Sdk.OgcFeatures.Wfs.Exceptions;

namespace Honua.Sdk.OgcFeatures.Wfs.Parsing;

internal static class WfsExceptionParser
{
    public static WfsExceptionReport? TryParse(string? body)
    {
        var parsed = OwsExceptionReportParser.TryParse(body);
        return parsed is null
            ? null
            : new WfsExceptionReport
            {
                ExceptionCode = parsed.ExceptionCode,
                ExceptionText = parsed.ExceptionText,
                Locator = parsed.Locator,
            };
    }
}
