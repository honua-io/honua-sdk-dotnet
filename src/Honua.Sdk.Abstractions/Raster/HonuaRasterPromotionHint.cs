// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Honua.Sdk.Coverages.Exceptions;

/// <summary>Async geoprocessing promotion target suggested for an oversized or concurrency-limited raster request.</summary>
public sealed partial record HonuaRasterPromotionHint
{
    /// <summary>Default OGC API Processes identifier for async raster promotion.</summary>
    public const string DefaultProcessId = "raster.resample";

    /// <summary>Suggested OGC API Processes identifier, when supplied or derivable from <see cref="SubmitUrl"/>.</summary>
    public string? ProcessId { get; init; }

    /// <summary>Relative or absolute OGC API Processes execution endpoint URL.</summary>
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings",
        Justification = "Mirrors the server raster promotion JSON contract, which carries relative or absolute URLs verbatim as strings.")]
    public string? SubmitUrl { get; init; }

    /// <summary>Human-readable promotion guidance returned by the server.</summary>
    public string? Guidance { get; init; }

    /// <summary>Extracts a process identifier from an OGC Processes execution URL, or returns null when absent.</summary>
    [SuppressMessage("Design", "CA1054:URI-like parameters should not be strings",
        Justification = "Accepts relative or absolute server promotion URL strings directly from JSON or GeoServices payloads.")]
    public static string? TryExtractProcessId(string? submitUrl)
    {
        if (string.IsNullOrWhiteSpace(submitUrl))
        {
            return null;
        }

        Match match = PromotionUrlRegex().Match(submitUrl);
        if (!match.Success)
        {
            return null;
        }

        string raw = Uri.UnescapeDataString(match.Groups[1].Value).Trim();
        return raw.Length > 0 ? raw : null;
    }

    [GeneratedRegex("/ogc/processes/(?:processes/)?([^/?#]+)/execution", RegexOptions.CultureInvariant)]
    private static partial Regex PromotionUrlRegex();
}
