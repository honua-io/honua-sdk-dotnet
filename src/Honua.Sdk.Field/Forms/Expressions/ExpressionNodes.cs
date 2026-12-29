// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Forms.Expressions;

/// <summary>
/// Base class for evaluable expression-tree nodes.
/// </summary>
internal abstract class ExpressionNode
{
    public abstract object? Evaluate(EvaluationScope scope, int depth);

    protected static void GuardDepth(int depth)
    {
        if (depth > ExpressionEvaluator.MaxDepth)
        {
            throw new ExpressionEvaluationException("Expression nesting is too deep.");
        }
    }
}

internal sealed class LiteralNode : ExpressionNode
{
    private readonly object? _value;

    public LiteralNode(object? value) => _value = value;

    public override object? Evaluate(EvaluationScope scope, int depth) => _value;
}

internal sealed class FieldRefNode : ExpressionNode
{
    private readonly string _name;

    public FieldRefNode(string name) => _name = name;

    public override object? Evaluate(EvaluationScope scope, int depth)
        => scope.ValueOf(_name);
}

internal sealed class UnaryNode : ExpressionNode
{
    private readonly string _op;
    private readonly ExpressionNode _operand;

    public UnaryNode(string op, ExpressionNode operand)
    {
        _op = op;
        _operand = operand;
    }

    public override object? Evaluate(EvaluationScope scope, int depth)
    {
        GuardDepth(depth);
        var value = _operand.Evaluate(scope, depth + 1);
        switch (_op)
        {
            case "-":
                return scope.TryToNumber(value, out var number) ? -number : null;
            case "!":
            case "not":
                return !EvaluationScope.ToBoolean(value);
            default:
                throw new ExpressionEvaluationException($"Unknown unary operator '{_op}'.");
        }
    }
}

internal sealed class BinaryNode : ExpressionNode
{
    private readonly string _op;
    private readonly ExpressionNode _left;
    private readonly ExpressionNode _right;

    public BinaryNode(string op, ExpressionNode left, ExpressionNode right)
    {
        _op = op;
        _left = left;
        _right = right;
    }

    // A long flat sum is a long chain of left operands, so the chain is a loop and only real nesting adds depth.
    public override object? Evaluate(EvaluationScope scope, int depth)
    {
        GuardDepth(depth);
        var chain = new Stack<BinaryNode>();
        ExpressionNode first = this;
        while (first is BinaryNode node)
        {
            chain.Push(node);
            first = node._left;
        }

        var value = first.Evaluate(scope, depth + 1);
        while (chain.TryPop(out var node))
        {
            value = node.Apply(value, scope, depth + 1);
        }

        return value;
    }

    private object? Apply(object? left, EvaluationScope scope, int depth)
    {
        // Short-circuit logical operators.
        if (_op is "and" or "&&")
        {
            return EvaluationScope.ToBoolean(left) && EvaluationScope.ToBoolean(_right.Evaluate(scope, depth));
        }

        if (_op is "or" or "||")
        {
            return EvaluationScope.ToBoolean(left) || EvaluationScope.ToBoolean(_right.Evaluate(scope, depth));
        }

        var right = _right.Evaluate(scope, depth);

        return _op switch
        {
            "+" => Add(left, right, scope),
            "-" or "*" or "/" or "%" => Arithmetic(left, right, scope),
            "=" or "==" => scope.AreEqual(left, right),
            "!=" => !scope.AreEqual(left, right),
            "<" => scope.Compare(left, right) < 0,
            "<=" => scope.Compare(left, right) <= 0,
            ">" => scope.Compare(left, right) > 0,
            ">=" => scope.Compare(left, right) >= 0,
            _ => throw new ExpressionEvaluationException($"Unknown operator '{_op}'."),
        };
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Performance",
        "CA1859:Use concrete types when possible for improved performance",
        Justification = "Add returns double for numeric sums, string for concatenation, or null.")]
    private static object? Add(object? left, object? right, EvaluationScope scope)
    {
        // Null propagates rather than silently coercing to an empty string;
        // callers wanting null-safe joining should use concat().
        if (FieldValue.Canonical(left) is null || FieldValue.Canonical(right) is null)
        {
            return null;
        }

        return FieldValue.Canonical(left) is not string && FieldValue.Canonical(right) is not string
            && scope.TryToNumber(left, out var leftNumber) && scope.TryToNumber(right, out var rightNumber)
                ? FiniteOrThrow(leftNumber + rightNumber)
                : FieldValue.Text(left) + FieldValue.Text(right);
    }

    private double? Arithmetic(object? left, object? right, EvaluationScope scope)
    {
        if (!scope.TryToNumber(left, out var leftNumber) || !scope.TryToNumber(right, out var rightNumber))
        {
            return null;
        }

        double? result = _op switch
        {
            "-" => leftNumber - rightNumber,
            "*" => leftNumber * rightNumber,
            "/" when rightNumber is not 0 => leftNumber / rightNumber,
            "%" when rightNumber is not 0 => leftNumber % rightNumber,
            _ => null,
        };
        return result is { } value ? FiniteOrThrow(value) : null;
    }

    private static double FiniteOrThrow(double value)
        => double.IsFinite(value)
            ? value
            : throw new ExpressionEvaluationException("Numeric result is outside the finite range.");
}

internal sealed class FunctionNode : ExpressionNode
{
    private readonly string _name;
    private readonly IReadOnlyList<ExpressionNode> _args;

    public FunctionNode(string name, IReadOnlyList<ExpressionNode> args)
    {
        _name = name;
        _args = args;
    }

    public override object? Evaluate(EvaluationScope scope, int depth)
    {
        GuardDepth(depth);
        return ExpressionFunctions.Invoke(_name, _args, scope, depth + 1);
    }
}
