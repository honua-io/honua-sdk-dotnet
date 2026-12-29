// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Geometry.Vector.Internal;

// True, false, or null when a null value leaves the answer unknown.
internal delegate bool? SqlCondition(VectorPayloadFeature row);

internal delegate object? SqlOperand(VectorPayloadFeature row);

internal sealed class SqlConditionParser
{
    private const int MaximumNesting = 100;

    private readonly SqlTokens _tokens;
    private readonly FileColumns _columns;
    private int _nesting;

    private SqlConditionParser(string source, FileColumns columns)
    {
        _tokens = new SqlTokens(source);
        _columns = columns;
    }

    public static SqlCondition Parse(string source, FileColumns columns)
    {
        var parser = new SqlConditionParser(source, columns);
        var condition = parser.ParseAny();
        parser._tokens.ExpectEnd();
        return condition;
    }

    private SqlCondition ParseAny()
    {
        var conditions = new List<SqlCondition> { ParseAll() };
        while (_tokens.TryTakeWord("OR"))
        {
            conditions.Add(ParseAll());
        }

        return conditions is [var only] ? only : row => conditions.Aggregate((bool?)false, (answer, next) => answer | next(row));
    }

    private SqlCondition ParseAll()
    {
        var conditions = new List<SqlCondition> { ParseNegatable() };
        while (_tokens.TryTakeWord("AND"))
        {
            conditions.Add(ParseNegatable());
        }

        return conditions is [var only] ? only : row => conditions.Aggregate((bool?)true, (answer, next) => answer & next(row));
    }

    private SqlCondition ParseNegatable()
    {
        if (++_nesting > MaximumNesting)
        {
            throw new ArgumentException($"The condition is nested more than {MaximumNesting} levels deep.");
        }

        var condition = _tokens.TryTakeWord("NOT") ? Negate(ParseNegatable()) : ParsePredicate();
        _nesting--;
        return condition;
    }

    private SqlCondition ParsePredicate()
    {
        if (_tokens.TryTakeSymbol("("))
        {
            var inner = ParseAny();
            _tokens.ExpectSymbol(")");
            return inner;
        }

        var left = ParseOperand();
        if (_tokens.TryTakeWord("IS"))
        {
            var isNegated = _tokens.TryTakeWord("NOT");
            _tokens.ExpectWord("NULL");
            return row => left(row) is null != isNegated;
        }

        return _tokens.TryTakeWord("NOT") ? Negate(ParseRange(left)) : ParseComparison(left);
    }

    private SqlCondition ParseComparison(SqlOperand left)
    {
        if (_tokens.Current.Kind != SqlTokenKind.Symbol)
        {
            return ParseRange(left);
        }

        var token = _tokens.Take();
        Func<int, bool> accepts = token.Value switch
        {
            "=" => static order => order == 0,
            "<>" or "!=" => static order => order != 0,
            "<" => static order => order < 0,
            "<=" => static order => order <= 0,
            ">" => static order => order > 0,
            ">=" => static order => order >= 0,
            _ => throw _tokens.Unexpected(token),
        };
        return Compare(left, ParseOperand(), accepts);
    }

    private SqlCondition ParseRange(SqlOperand left)
    {
        if (_tokens.TryTakeWord("BETWEEN"))
        {
            var isAtLeast = Compare(left, ParseOperand(), static order => order >= 0);
            _tokens.ExpectWord("AND");
            var isAtMost = Compare(left, ParseOperand(), static order => order <= 0);
            return row => isAtLeast(row) & isAtMost(row);
        }

        return _tokens.TryTakeWord("LIKE") ? ParseLike(left) : ParseList(left);
    }

    private SqlCondition ParseList(SqlOperand left)
    {
        _tokens.ExpectWord("IN");
        _tokens.ExpectSymbol("(");
        var matches = new List<SqlCondition>();
        do
        {
            matches.Add(Compare(left, ParseOperand(), static order => order == 0));
        }
        while (_tokens.TryTakeSymbol(","));

        _tokens.ExpectSymbol(")");
        return row => matches.Aggregate((bool?)false, (answer, next) => answer | next(row));
    }

    private SqlCondition ParseLike(SqlOperand left)
    {
        var token = _tokens.Take();
        if (token.Kind != SqlTokenKind.Text)
        {
            throw _tokens.Unexpected(token);
        }

        var pattern = token.Value;
        return row => left(row) switch
        {
            null => null,
            string text => MatchesLikePattern(text, pattern),
            var value => throw new ArgumentException($"LIKE needs a text value, not '{value}'."),
        };
    }

    private static bool MatchesLikePattern(string text, string pattern)
    {
        var ti = 0;
        var pi = 0;
        var starPatternIndex = -1;
        var starTextIndex = 0;
        while (ti < text.Length)
        {
            if (pi < pattern.Length && pattern[pi] == '%')
            {
                starPatternIndex = pi++;
                starTextIndex = ti;
            }
            else if (pi < pattern.Length && TryMatchLikeChar(text, ref ti, pattern, ref pi))
            {
                continue;
            }
            else if (starPatternIndex >= 0)
            {
                pi = starPatternIndex + 1;
                AdvanceRune(text, ref starTextIndex);
                ti = starTextIndex;
            }
            else
            {
                return false;
            }
        }

        while (pi < pattern.Length && pattern[pi] == '%')
        {
            pi++;
        }

        return pi == pattern.Length;
    }

    private static bool TryMatchLikeChar(string text, ref int ti, string pattern, ref int pi)
    {
        if (pattern[pi] == '_')
        {
            AdvanceRune(text, ref ti);
            pi++;
            return true;
        }

        if (text[ti] != pattern[pi])
        {
            return false;
        }

        ti++;
        pi++;
        return true;
    }

    private static void AdvanceRune(string text, ref int index)
    {
        index += index + 1 < text.Length && char.IsSurrogatePair(text[index], text[index + 1]) ? 2 : 1;
    }

    private SqlOperand ParseOperand()
    {
        var token = _tokens.Take();
        switch (token.Kind)
        {
            case SqlTokenKind.Text:
                return _ => token.Value;
            case SqlTokenKind.Number:
                object number;
                try
                {
                    number = ColumnValue.ReadNumber(token.Value);
                }
                catch (FormatException ex)
                {
                    throw new ArgumentException($"Cannot read number '{token.Value}': {ex.Message}", ex);
                }

                return _ => number;
            case SqlTokenKind.Name:
                return _columns.Reader(token.Value);
            case SqlTokenKind.Word:
                return ParseWordOperand(token);
            default:
                throw _tokens.Unexpected(token);
        }
    }

    private SqlOperand ParseWordOperand(SqlToken word)
    {
        if (word.Value.ToUpperInvariant() is "DATE" or "TIMESTAMP" && _tokens.Current.Kind == SqlTokenKind.Text)
        {
            var time = ColumnValue.ReadTime(_tokens.Take().Value);
            return _ => time;
        }

        return word.Value.ToUpperInvariant() switch
        {
            "TRUE" => static _ => true,
            "FALSE" => static _ => false,
            "NULL" => static _ => null,
            _ when _tokens.TryTakeSymbol("(") => throw _tokens.Unexpected(word),
            _ => _columns.Reader(word.Value),
        };
    }

    private static SqlCondition Compare(SqlOperand left, SqlOperand right, Func<int, bool> accepts)
        => row => left(row) is { } first && right(row) is { } second ? accepts(ColumnValue.Compare(first, second)) : null;

    private static SqlCondition Negate(SqlCondition condition) => row => !condition(row);
}
