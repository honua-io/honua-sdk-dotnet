// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Honua.Sdk.AI.Mcp.Internal;

internal static class McpSseResponseParser
{
    private const int ReadSize = 16 * 1024;

    // Stops at the answer, because a server may keep the stream open after it.
    internal static async Task<McpStreamRead> ReadAnswerAsync(Stream stream, (long Id, long MaxBytes) request, CancellationToken cancellationToken)
    {
        var events = new SseEventAssembler();
        var buffer = new byte[ReadSize];
        var total = 0L;
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > request.MaxBytes)
            {
                return new McpStreamRead(Answer: null, Exceeded: true);
            }

            foreach (var value in buffer.AsSpan(0, read))
            {
                if (events.Append(value) is { } data && IsAnswerTo(data, request.Id))
                {
                    return new McpStreamRead(data, Exceeded: false);
                }
            }
        }

        return new McpStreamRead(events.End() is { } last && IsAnswerTo(last, request.Id) ? last : null, Exceeded: false);
    }

    internal static string? FindAnyAnswer(string body)
    {
        var events = new SseEventAssembler();
        foreach (var value in Encoding.UTF8.GetBytes(body))
        {
            if (events.Append(value) is { } data && IsAnswerTo(data, id: null))
            {
                return data;
            }
        }

        return events.End() is { } last && IsAnswerTo(last, id: null) ? last : null;
    }

    // A server that could not read the request answers with an error whose id is null.
    internal static bool Answers(McpJsonRpcResponseEnvelope answer, long id) => answer.Id switch
    {
        { ValueKind: JsonValueKind.Number } sent => sent.TryGetInt64(out var number) && number == id,
        null or { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => answer.Error is not null,
        _ => false,
    };

    private static bool IsAnswerTo(string json, long? id)
    {
        try
        {
            var answer = JsonSerializer.Deserialize(json, McpJsonContext.Default.McpJsonRpcResponseEnvelope);
            return answer is not null
                && (answer.Result is not null || answer.Error is not null)
                && (id is not { } expected || Answers(answer, expected));
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private sealed class SseEventAssembler
    {
        private readonly List<byte> _line = [];
        private readonly List<string> _data = [];
        private bool _afterCarriageReturn;

        public string? Append(byte value)
        {
            var endsAnEndedLine = value == '\n' && _afterCarriageReturn;
            _afterCarriageReturn = value == '\r';
            if (endsAnEndedLine)
            {
                return null;
            }

            if (value is (byte)'\n' or (byte)'\r')
            {
                return EndLine();
            }

            _line.Add(value);
            return null;
        }

        public string? End() => EndLine() ?? EndLine();

        private string? EndLine()
        {
            var line = Encoding.UTF8.GetString(CollectionsMarshal.AsSpan(_line)).TrimStart('\uFEFF');
            _line.Clear();
            if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                _data.Add(line.Length > 5 && line[5] == ' ' ? line[6..] : line[5..]);
            }

            if (line.Length > 0 || _data.Count == 0)
            {
                return null;
            }

            var data = string.Join('\n', _data);
            _data.Clear();
            return data;
        }
    }
}

internal readonly record struct McpStreamRead(string? Answer, bool Exceeded);
