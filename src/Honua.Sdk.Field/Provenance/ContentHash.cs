// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Security.Cryptography;

namespace Honua.Sdk.Field.Provenance;

/// <summary>Computes and compares lowercase-hex SHA-256 content digests for provenance manifests.</summary>
public static class ContentHash
{
    /// <summary>Computes the 64-character lowercase-hex SHA-256 digest of a byte buffer.</summary>
    public static string Sha256Hex(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return Convert.ToHexStringLower(SHA256.HashData(content));
    }

    /// <summary>Returns whether a byte buffer matches an expected SHA-256 hex digest.</summary>
    public static bool Matches(byte[] content, string? expectedHex)
        => !string.IsNullOrEmpty(expectedHex)
            && string.Equals(Sha256Hex(content), expectedHex, StringComparison.OrdinalIgnoreCase);
}
