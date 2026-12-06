// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Geometry;
using Honua.Sdk.OgcFeatures.Streaming.Exceptions;

namespace Honua.Sdk.OgcFeatures.Streaming;

internal static class FeatureStreamWireTranslator
{
    public const string ProviderName = "honua-feature-stream";
    public const string DefaultSubscriptionId = "default";
    private const string CursorPrefix = "features:";
    private const string StreamEndpointPath = "api/v1/streaming/features";

    public static string FormatCursor(long generation)
        => string.Concat(CursorPrefix, generation.ToString(CultureInfo.InvariantCulture));

    public static bool TryParseCursor(string? cursor, out long generation)
    {
        generation = 0;
        if (string.IsNullOrWhiteSpace(cursor))
        {
            return false;
        }

        var trimmed = cursor.Trim();
        if (trimmed.StartsWith(CursorPrefix, StringComparison.Ordinal))
        {
            return long.TryParse(
                trimmed.AsSpan(CursorPrefix.Length),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out generation);
        }

        return false;
    }

    public static string? ResolveResumeCursor(string? resumeToken, long? sequenceNumber)
    {
        if (!string.IsNullOrWhiteSpace(resumeToken))
        {
            var trimmed = resumeToken.Trim();
            if (trimmed.StartsWith(CursorPrefix, StringComparison.Ordinal))
            {
                return trimmed;
            }

            if (long.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
            {
                return FormatCursor(parsed);
            }

            return trimmed;
        }

        return sequenceNumber.HasValue && sequenceNumber.Value >= 0
            ? FormatCursor(sequenceNumber.Value)
            : null;
    }

    public static Uri BuildWebSocketUri(Uri baseAddress, string? clientLabel, string? cursor)
    {
        var builder = new UriBuilder(baseAddress)
        {
            Scheme = string.Equals(baseAddress.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                ? "wss"
                : "ws",
        };

        var basePath = builder.Path.TrimEnd('/');
        builder.Path = string.IsNullOrEmpty(basePath)
            ? "/" + StreamEndpointPath
            : basePath + "/" + StreamEndpointPath;

        builder.Query = BuildConnectQuery(clientLabel, cursor);
        return builder.Uri;
    }

    public static FeatureStreamControlFrame ToSubscribeControlFrame(
        FeatureStreamSubscribeRequest request,
        string? resumeCursorOverride)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.SubscriptionId);

        var filterLang = ResolveFilterLanguage(request.Filter, request.FilterLanguage);
        var cursor = resumeCursorOverride
            ?? ResolveResumeCursor(request.StartAfterSequenceToken, request.StartAfterSequenceNumber);

        return new FeatureStreamControlFrame
        {
            Type = "subscribe",
            SubscriptionId = request.SubscriptionId.Trim(),
            ServiceId = string.IsNullOrWhiteSpace(request.Source.ServiceId) ? null : request.Source.ServiceId.Trim(),
            LayerId = request.Source.LayerId,
            Bbox = request.Bbox is null
                ? null
                : [request.Bbox.MinX, request.Bbox.MinY, request.Bbox.MaxX, request.Bbox.MaxY],
            BboxCrs = string.IsNullOrWhiteSpace(request.Bbox?.Crs)
                ? null
                : LatitudeFirstGeographicCrs.ToLongitudeFirstRequestCrs(request.Bbox.Crs.Trim()),
            Filter = string.IsNullOrWhiteSpace(request.Filter) ? null : request.Filter.Trim(),
            FilterLang = filterLang,
            Datetime = FormatTimeFilter(request.TimeFilter),
            Cursor = cursor,
        };
    }

    public static FeatureStreamControlFrame ToUnsubscribeControlFrame(string subscriptionId)
        => new()
        {
            Type = "unsubscribe",
            SubscriptionId = subscriptionId.Trim(),
        };

    public static FeatureStreamControlFrame CreatePingControlFrame()
        => new() { Type = "ping" };

    public static IReadOnlyList<FeatureStreamEvent> TranslateIncomingFrame(string json, string? connectionId)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty("type", out var typeProp) ||
            typeProp.ValueKind != JsonValueKind.String)
        {
            return [];
        }

        return typeProp.GetString()?.ToUpperInvariant() switch
        {
            "FEATURE-CHANGE" => TranslateFeatureChange(json, connectionId),
            "HEARTBEAT" => TranslateHeartbeat(json, connectionId),
            "STATUS" => TranslateStatus(json, connectionId),
            "ERROR" => TranslateError(json, connectionId),
            "RESET" => TranslateReset(json, connectionId),
            "SNAPSHOT-FEATURE" => FeatureStreamSnapshotTranslator.TranslateSnapshotFeature(json, connectionId),
            "SNAPSHOT-END" => FeatureStreamSnapshotTranslator.TranslateSnapshotEnd(json, connectionId),
            "SNAPSHOT" => FeatureStreamSnapshotTranslator.TranslateSnapshotBatch(json, connectionId),
            _ => [],
        };
    }

    private static string BuildConnectQuery(string? clientLabel, string? cursor)
    {
        var query = new StringBuilder();
        AppendQueryParam(query, "clientLabel", clientLabel);
        AppendQueryParam(query, "cursor", cursor);
        return query.ToString();
    }

    private static void AppendQueryParam(StringBuilder query, string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        if (query.Length > 0)
        {
            query.Append('&');
        }

        query.Append(Uri.EscapeDataString(name));
        query.Append('=');
        query.Append(Uri.EscapeDataString(value.Trim()));
    }

    private static string? ResolveFilterLanguage(string? filter, FeatureFilterLanguage language)
    {
        if (string.IsNullOrWhiteSpace(filter))
        {
            return null;
        }

        return language switch
        {
            FeatureFilterLanguage.ProviderDefault or FeatureFilterLanguage.Cql2Text => "cql2-text",
            _ => throw new HonuaFeatureStreamException(
                $"Feature stream subscriptions support CQL2 text filters; filter language '{language}' is not supported.",
                "unsupported-filter-language"),
        };
    }

    private static string? FormatTimeFilter(FeatureTimeFilter? timeFilter)
    {
        if (timeFilter is null)
        {
            return null;
        }

        var start = timeFilter.Start.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        if (!timeFilter.End.HasValue)
        {
            return start;
        }

        var end = timeFilter.End.Value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        return string.Concat(start, "/", end);
    }

    private static IReadOnlyList<FeatureStreamEvent> TranslateFeatureChange(string json, string? connectionId)
    {
        var frame = JsonSerializer.Deserialize(json, FeatureStreamJsonContext.Default.WireFeatureChangeFrame);
        if (frame is null)
        {
            return [];
        }

        var resumeToken = string.IsNullOrWhiteSpace(frame.ResumeCursor)
            ? FormatCursor(frame.Cursor)
            : frame.ResumeCursor;

        return
        [
            new FeatureStreamEvent
            {
                ProviderName = ProviderName,
                ConnectionId = connectionId,
                SubscriptionId = frame.SubscriptionId ?? DefaultSubscriptionId,
                Source = new FeatureSource { ServiceId = frame.ServiceId, LayerId = frame.LayerId },
                Kind = ParseOperationKind(frame.Operation),
                FeatureId = string.IsNullOrEmpty(frame.FeatureId) ? null : frame.FeatureId,
                ObjectId = frame.ObjectId,
                Timestamp = frame.Timestamp,
                SequenceNumber = frame.Sequence.HasValue ? frame.Sequence.Value : frame.Cursor,
                SequenceToken = frame.EventId,
                ResumeToken = resumeToken,
                Attributes = CloneAttributes(frame.Attributes),
                Geometry = frame.Geometry.HasValue ? frame.Geometry.Value.Clone() : null,
            },
        ];
    }

    private static IReadOnlyList<FeatureStreamEvent> TranslateHeartbeat(string json, string? connectionId)
    {
        var frame = JsonSerializer.Deserialize(json, FeatureStreamJsonContext.Default.WireHeartbeatFrame);
        var timestamp = frame?.Timestamp ?? DateTimeOffset.UtcNow;

        return
        [
            new FeatureStreamEvent
            {
                ProviderName = ProviderName,
                ConnectionId = connectionId,
                SubscriptionId = DefaultSubscriptionId,
                Kind = FeatureStreamEventKind.Heartbeat,
                Timestamp = timestamp,
            },
        ];
    }

    private static IReadOnlyList<FeatureStreamEvent> TranslateStatus(string json, string? connectionId)
    {
        var frame = JsonSerializer.Deserialize(json, FeatureStreamJsonContext.Default.WireStatusFrame);
        if (frame is null || string.IsNullOrWhiteSpace(frame.Status))
        {
            return [];
        }

        var kind = frame.Status.ToUpperInvariant() switch
        {
            "SUBSCRIBED" => FeatureStreamEventKind.Subscribed,
            "UNSUBSCRIBED" => FeatureStreamEventKind.Unsubscribed,
            "OK" => FeatureStreamEventKind.Heartbeat,
            "ERROR" => FeatureStreamEventKind.Error,
            _ => FeatureStreamEventKind.Unknown,
        };

        if (kind == FeatureStreamEventKind.Unknown)
        {
            return [];
        }

        return
        [
            new FeatureStreamEvent
            {
                ProviderName = ProviderName,
                ConnectionId = frame.SessionId?.ToString() ?? connectionId,
                SubscriptionId = frame.SubscriptionId ?? DefaultSubscriptionId,
                Kind = kind,
                Timestamp = frame.Timestamp == default ? DateTimeOffset.UtcNow : frame.Timestamp,
                SequenceNumber = frame.Cursor,
                ResumeToken = frame.Cursor.HasValue ? FormatCursor(frame.Cursor.Value) : null,
                Error = kind == FeatureStreamEventKind.Error
                    ? new FeatureEditError { Message = frame.Message ?? "Stream error." }
                    : null,
            },
        ];
    }

    private static IReadOnlyList<FeatureStreamEvent> TranslateError(string json, string? connectionId)
    {
        var frame = JsonSerializer.Deserialize(json, FeatureStreamJsonContext.Default.WireErrorFrame);
        if (frame is null)
        {
            return [];
        }

        return
        [
            new FeatureStreamEvent
            {
                ProviderName = ProviderName,
                ConnectionId = connectionId,
                SubscriptionId = frame.SubscriptionId ?? DefaultSubscriptionId,
                Kind = FeatureStreamEventKind.Error,
                Timestamp = DateTimeOffset.UtcNow,
                Error = new FeatureEditError
                {
                    Message = frame.Message ?? "Stream error.",
                    Details = frame.Code,
                },
            },
        ];
    }

    private static IReadOnlyList<FeatureStreamEvent> TranslateReset(string json, string? connectionId)
    {
        var frame = JsonSerializer.Deserialize(json, FeatureStreamJsonContext.Default.WireResetFrame);
        if (frame is null)
        {
            return [];
        }

        return
        [
            new FeatureStreamEvent
            {
                ProviderName = ProviderName,
                ConnectionId = connectionId,
                SubscriptionId = DefaultSubscriptionId,
                Kind = FeatureStreamEventKind.Error,
                Timestamp = DateTimeOffset.UtcNow,
                ResumeToken = frame.Head,
                SequenceNumber = TryParseCursor(frame.Head, out var head) ? head : null,
                Error = new FeatureEditError
                {
                    Message = $"Stream cursor reset ({frame.Reason ?? "reset"}); head cursor is {frame.Head}.",
                    Details = frame.Reason,
                },
            },
        ];
    }

    private static FeatureStreamEventKind ParseOperationKind(string? operation)
        => operation?.ToUpperInvariant() switch
        {
            "INSERT" => FeatureStreamEventKind.Insert,
            "UPDATE" => FeatureStreamEventKind.Update,
            "DELETE" => FeatureStreamEventKind.Delete,
            _ => FeatureStreamEventKind.Unknown,
        };

    internal static Dictionary<string, JsonElement> CloneAttributes(Dictionary<string, JsonElement>? attributes)
    {
        if (attributes is null || attributes.Count == 0)
        {
            return new Dictionary<string, JsonElement>();
        }

        var copy = new Dictionary<string, JsonElement>(attributes.Count, StringComparer.Ordinal);
        foreach (var (key, value) in attributes)
        {
            copy[key] = value.Clone();
        }

        return copy;
    }
}
