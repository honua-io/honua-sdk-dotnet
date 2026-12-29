// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Forms.Expressions;

/// <summary>Evaluates portable form expressions against a context of field values.</summary>
public static class ExpressionEvaluator
{
    /// <summary>Maximum supported expression length, guarding against runaway input.</summary>
    public const int MaxExpressionLength = 8_000;

    /// <summary>Maximum parser/evaluator recursion depth, guarding against runaway nesting.</summary>
    public const int MaxDepth = 64;

    /// <summary>
    /// Evaluates an expression against the supplied field-value context and
    /// returns the raw object result, or <see langword="null"/> when the
    /// expression is empty, malformed, or fails to evaluate.
    /// </summary>
    public static object? Evaluate(string? expression, IReadOnlyDictionary<string, object?>? context)
        => EvaluateDetailed(expression, context).Value;

    /// <summary>
    /// Evaluates an expression and returns the value together with any diagnostic
    /// produced while tokenizing, parsing, or evaluating it.
    /// </summary>
    public static ExpressionResult EvaluateDetailed(string? expression, IReadOnlyDictionary<string, object?>? context)
        => EvaluateDetailed(expression, context, new ExpressionEvaluationOptions());

    /// <summary>Evaluates an expression with the supplied clock and time zone and returns the value with any diagnostic.</summary>
    public static ExpressionResult EvaluateDetailed(
        string? expression,
        IReadOnlyDictionary<string, object?>? context,
        ExpressionEvaluationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(expression))
        {
            return ExpressionResult.Failure("Expression is empty.");
        }

        if (expression!.Length > MaxExpressionLength)
        {
            return ExpressionResult.Failure("Expression exceeds the maximum supported length.");
        }

        try
        {
            var tokens = Tokenizer.Tokenize(expression);
            var parser = new Parser(tokens);
            var node = parser.ParseExpression();
            parser.ExpectEnd();
            var value = node.Evaluate(new EvaluationScope(context ?? EmptyContext, options), 0);
            return ExpressionResult.Success(value);
        }
        catch (ExpressionEvaluationException ex)
        {
            return ExpressionResult.Failure(ex.Message);
        }
    }

    /// <summary>
    /// Evaluates an expression and coerces the result to a boolean using truthiness
    /// rules. A failed or null evaluation yields <see langword="false"/>.
    /// </summary>
    public static bool EvaluateBoolean(string? expression, IReadOnlyDictionary<string, object?>? context)
        => EvaluationScope.ToBoolean(Evaluate(expression, context));

    internal static IReadOnlyList<string> ReadNames(string expression)
    {
        try
        {
            var tokens = Tokenizer.Tokenize(expression).ToList();
            return tokens
                .Where((token, index) => token.Type is TokenType.FieldRef || (token.Type is TokenType.Identifier && !IsCall(tokens, index)))
                .Select(token => token.Literal as string ?? token.Text).ToList();
        }
        catch (ExpressionEvaluationException)
        {
            return [];
        }
    }

    private static bool IsCall(List<Token> tokens, int index)
        => index + 1 < tokens.Count && tokens[index + 1].Type is TokenType.LeftParen;

    private static readonly IReadOnlyDictionary<string, object?> EmptyContext =
        new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Outcome of an expression evaluation.
/// </summary>
public sealed class ExpressionResult
{
    private ExpressionResult(bool succeeded, object? value, string? diagnostic)
    {
        Succeeded = succeeded;
        Value = value;
        Diagnostic = diagnostic;
    }

    /// <summary>Whether the expression evaluated without a diagnostic.</summary>
    public bool Succeeded { get; }

    /// <summary>Evaluated value, or <see langword="null"/>.</summary>
    public object? Value { get; }

    /// <summary>Diagnostic message when evaluation failed, otherwise <see langword="null"/>.</summary>
    public string? Diagnostic { get; }

    internal static ExpressionResult Success(object? value) => new(true, value, null);

    internal static ExpressionResult Failure(string diagnostic) => new(false, null, diagnostic);
}

/// <summary>
/// Legacy expression exception retained for 1.x binary compatibility.
/// </summary>
/// <remarks>
/// The evaluator reports failures through <see cref="ExpressionResult"/> and does not throw
/// this type. It is hidden from IntelliSense and is scheduled for internalization in 2.0.
/// </remarks>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class ExpressionException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="ExpressionException"/> class.</summary>
    public ExpressionException()
    {
    }

    /// <summary>Initializes a new instance with a diagnostic message.</summary>
    public ExpressionException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance with a diagnostic message and inner exception.</summary>
    public ExpressionException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Internal control-flow exception used to turn expression failures into diagnostics.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Design",
    "CA1032:Implement standard exception constructors",
    Justification = "Internal control-flow exception; only a diagnostic message is required.")]
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Design",
    "CA1064:Exceptions should be public",
    Justification = "Internal control-flow exception that is always converted to ExpressionResult.")]
internal sealed class ExpressionEvaluationException : Exception
{
    public ExpressionEvaluationException(string message)
        : base(message)
    {
    }
}
