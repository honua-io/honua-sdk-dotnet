// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.RegularExpressions;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal enum SqlTokenKind
{
    End,
    Text,
    Number,
    Name,
    Word,
    Symbol,
}

internal readonly record struct SqlToken(SqlTokenKind Kind, string Value, int Position);

internal sealed partial class SqlTokens
{
    private readonly List<SqlToken> _tokens = [];
    private readonly string _source;
    private int _next;

    public SqlTokens(string source)
    {
        _source = source;
        var position = 0;
        while (Pattern().Match(source, position) is { Success: true } match)
        {
            _tokens.Add(ToToken(match));
            position = match.Index + match.Length;
        }

        position = source.Length - source[position..].TrimStart().Length;
        if (position < source.Length)
        {
            throw Unexpected(new SqlToken(SqlTokenKind.Symbol, source[position..][..1], position));
        }

        _tokens.Add(new SqlToken(SqlTokenKind.End, "the end", source.Length));
    }

    public SqlToken Current => _tokens[_next];

    public SqlToken Take() => _tokens[_next].Kind == SqlTokenKind.End ? _tokens[_next] : _tokens[_next++];

    public bool TryTakeWord(string word) => TryTake(SqlTokenKind.Word, word);

    public bool TryTakeSymbol(string symbol) => TryTake(SqlTokenKind.Symbol, symbol);

    public void ExpectWord(string word)
    {
        if (!TryTakeWord(word))
        {
            throw Unexpected(Current);
        }
    }

    public void ExpectSymbol(string symbol)
    {
        if (!TryTakeSymbol(symbol))
        {
            throw Unexpected(Current);
        }
    }

    public string ExpectColumn()
    {
        var token = Take();
        return token.Kind is SqlTokenKind.Name or SqlTokenKind.Word ? token.Value : throw Unexpected(token);
    }

    public void ExpectEnd()
    {
        if (Current.Kind != SqlTokenKind.End)
        {
            throw Unexpected(Current);
        }
    }

    public ArgumentException Unexpected(SqlToken token)
        => new($"Cannot read '{_source}': '{token.Value}' at position {token.Position + 1} is not expected or not supported here.");

    private bool TryTake(SqlTokenKind kind, string value)
    {
        if (Current.Kind != kind || !string.Equals(Current.Value, value, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        _next++;
        return true;
    }

    private static SqlToken ToToken(Match match)
    {
        var group = match.Groups.Values.Skip(1).Single(static candidate => candidate.Success);
        return group.Name switch
        {
            "text" => new SqlToken(SqlTokenKind.Text, group.Value[1..^1].Replace("''", "'", StringComparison.Ordinal), group.Index),
            "name" => new SqlToken(SqlTokenKind.Name, group.Value[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal), group.Index),
            "number" => new SqlToken(SqlTokenKind.Number, group.Value, group.Index),
            "word" => new SqlToken(SqlTokenKind.Word, group.Value, group.Index),
            _ => new SqlToken(SqlTokenKind.Symbol, group.Value, group.Index),
        };
    }

    [GeneratedRegex(
        """\G\s*(?:(?<text>'(?:[^']|'')*')|(?<name>"(?:[^"]|"")+")|(?<number>[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?)|(?<word>[\p{L}_][\p{L}\p{N}_.:]*)|(?<symbol><=|>=|<>|!=|[=<>(),]))""",
        RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
