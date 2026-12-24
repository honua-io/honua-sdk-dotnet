// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;

namespace Honua.Sdk.Field.Provenance;

internal static class CanonicalText
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static void RequireOneLine(params ReadOnlySpan<string?> identifiers)
    {
        foreach (var identifier in identifiers)
        {
            if (identifier?.Any(char.IsControl) is true)
            {
                throw new ArgumentException("A signed identifier must not contain control characters.");
            }
        }
    }

    public static byte[] Encode(StringBuilder text) => Utf8.GetBytes(text.ToString());

    public static byte[]? TryRead(Func<byte[]> canonicalBytes)
    {
        try
        {
            return canonicalBytes();
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
