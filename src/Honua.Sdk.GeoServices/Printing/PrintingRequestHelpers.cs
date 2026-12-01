// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;

namespace Honua.Sdk.GeoServices.Printing;

internal static class PrintingRequestHelpers
{
    internal static List<KeyValuePair<string, string>> BuildExportFormParameters(
        PrintMapRequest request,
        string? responseFormat)
    {
        ArgumentNullException.ThrowIfNull(request);
        var mapJson = ResolveMapJson(request);
        var pairs = new List<KeyValuePair<string, string>>(4)
        {
            new("Web_Map_as_JSON", mapJson),
        };

        if (request.Format is { } format)
        {
            pairs.Add(new("Format", FormatToWire(format)));
        }

        if (!string.IsNullOrWhiteSpace(request.LayoutTemplate))
        {
            pairs.Add(new("Layout_Template", request.LayoutTemplate.Trim()));
        }

        if (!string.IsNullOrWhiteSpace(responseFormat))
        {
            pairs.Add(new("f", responseFormat));
        }

        return pairs;
    }

    internal static PrintOutputParameter ToOutputParameter(PrintResultWire wire)
        => new()
        {
            ParamName = wire.ParamName,
            DataType = wire.DataType,
            Url = wire.Value?.Url,
        };

    internal static T DeserializeOrThrow<T>(string body, JsonTypeInfo<T> typeInfo, string label)
    {
        try
        {
            var parsed = JsonSerializer.Deserialize(body, typeInfo);
            if (parsed is not null)
            {
                return parsed;
            }
        }
        catch (JsonException ex)
        {
            throw new HonuaFeatureServerException(
                HttpStatusCode.InternalServerError,
                $"PrintingTools returned invalid JSON for {label}.",
                body,
                ex);
        }

        throw new HonuaFeatureServerException(
            HttpStatusCode.InternalServerError,
            $"PrintingTools returned an empty JSON payload for {label}.",
            body);
    }

    internal static PrintJobPollOptions ValidatePollOptions(PrintJobPollOptions? pollOptions)
    {
        var options = pollOptions ?? new PrintJobPollOptions();
        if (options.PollInterval <= TimeSpan.Zero || options.PollInterval.TotalMilliseconds > uint.MaxValue - 1)
        {
            throw new ArgumentOutOfRangeException(nameof(pollOptions), "PollInterval must be positive and finite.");
        }

        if (options.Timeout <= TimeSpan.Zero || options.Timeout.TotalMilliseconds > uint.MaxValue - 1)
        {
            throw new ArgumentOutOfRangeException(nameof(pollOptions), "Timeout must be positive and finite.");
        }

        if (options.MaxPolls is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pollOptions), "MaxPolls must be greater than zero when specified.");
        }

        return options;
    }

    internal readonly record struct PrintPollProgress(string JobId, int Poll, TimeSpan Elapsed);

    internal static void EnsureWithinPollBudget(PrintPollProgress progress, PrintJobPollOptions options)
    {
        if (progress.Elapsed >= options.Timeout || (options.MaxPolls.HasValue && progress.Poll >= options.MaxPolls.Value))
        {
            throw new HonuaFeatureServerException(
                HttpStatusCode.RequestTimeout,
                $"Print job '{progress.JobId}' did not complete within the configured polling budget.");
        }
    }

    internal static string EscapeServicePath(string serviceId)
    {
        if (string.IsNullOrWhiteSpace(serviceId))
        {
            throw new ArgumentException("Printing service id is required.", nameof(serviceId));
        }

        var segments = serviceId.Trim().Trim('/').Split('/');
        if (!HonuaFeatureServerClient.AreValidServiceIdSegments(segments))
        {
            throw new ArgumentException(
                "A service id must be one or more non-empty folder/name segments without '.' or '..'.",
                nameof(serviceId));
        }

        return string.Join('/', segments.Select(Uri.EscapeDataString));
    }

    internal static string? ExtractFileName(HttpResponseMessage response)
    {
        var disposition = response.Content.Headers.ContentDisposition;
        var raw = disposition?.FileNameStar ?? disposition?.FileName;
        return string.IsNullOrWhiteSpace(raw) ? null : raw.Trim('"');
    }

    internal static bool IsJsonMediaType(string? mediaType)
        => string.Equals(mediaType, "application/json", StringComparison.OrdinalIgnoreCase)
           || string.Equals(mediaType, "application/problem+json", StringComparison.OrdinalIgnoreCase);

    private static string ResolveMapJson(PrintMapRequest request)
    {
        var hasMap = request.Map is not null;
        var hasRaw = !string.IsNullOrWhiteSpace(request.RawMapJson);
        if (hasMap == hasRaw)
        {
            throw new ArgumentException(
                "PrintMapRequest must specify exactly one of Map or RawMapJson.",
                nameof(request));
        }

        return hasMap
            ? JsonSerializer.Serialize(request.Map!, PrintingJsonContext.Default.PrintMapDefinition)
            : request.RawMapJson!.Trim();
    }

    private static string FormatToWire(PrintOutputFormat format) => format switch
    {
        PrintOutputFormat.Png32 => "PNG32",
        PrintOutputFormat.Pdf => "PDF",
        PrintOutputFormat.Jpg => "JPG",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unsupported print output format."),
    };
}
