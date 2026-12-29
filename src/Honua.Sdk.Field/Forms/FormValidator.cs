// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.RegularExpressions;
using Honua.Sdk.Field.Forms.Expressions;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Forms;

/// <summary>
/// Validates a <see cref="FieldRecord"/> against a <see cref="FormDefinition"/>.
/// </summary>
public static class FormValidator
{
    private static readonly TimeSpan RegexEvaluationTimeout = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Validates every visible field in a form, including each captured row of a
    /// repeatable section.
    /// </summary>
    public static FormValidationResult Validate(FormDefinition form, FieldRecord record)
        => Validate(form, record, new ExpressionEvaluationOptions());

    /// <summary>Validates every visible field in a form, evaluating rules with the supplied clock and time zone.</summary>
    public static FormValidationResult Validate(FormDefinition form, FieldRecord record, ExpressionEvaluationOptions options)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(options);

        var errors = new List<FormValidationError>();
        var recordAnswers = CapturedAnswers.OfRecord(record, form.Sections.Where(section => !section.Repeatable).SelectMany(section => section.Fields).ToList());

        foreach (var section in form.Sections)
        {
            if (!section.Repeatable)
            {
                ValidateSection(errors, section, recordAnswers, new RuleScope(record.Values, options));
                continue;
            }

            foreach (var row in CapturedAnswers.OfRepeatRows(section, record))
            {
                ValidateSection(errors, section, row, new RuleScope(row.WithParentAnswers(section, record), options));
            }
        }

        return new FormValidationResult(errors);
    }

    private static void ValidateSection(
        List<FormValidationError> errors,
        FormSection section,
        CapturedAnswers answers,
        RuleScope rules)
    {
        foreach (var field in section.Fields)
        {
            var fieldErrors = new List<FormValidationError>();
            ValidateField(fieldErrors, field, answers, rules);
            errors.AddRange(fieldErrors.Select(error => error with { FieldId = answers.PathPrefix + error.FieldId }));
        }
    }

    private static void ValidateField(
        List<FormValidationError> errors,
        FormField field,
        CapturedAnswers answers,
        RuleScope rules)
    {
        if (!IsVisible(errors, field, rules))
        {
            return;
        }

        answers.Values.TryGetValue(field.FieldId, out var rawValue);
        var mediaCount = CountMedia(answers.Media, field);
        var isAnswered = !FieldValue.IsMissing(rawValue);

        if (isAnswered)
        {
            ValidateType(errors, field, rawValue);
            ValidateRules(errors, field, rawValue);
        }

        ReportUnusableCalculation(errors, field, rules);
        ValidateConstraintExpression(errors, field, rawValue, rules);

        if (isAnswered || mediaCount > 0)
        {
            ValidateMediaRules(errors, field, mediaCount);
        }
        else if (field.Required)
        {
            errors.Add(new FormValidationError(field.FieldId, $"{field.Label} is required."));
        }
    }

    // A relevance rule that cannot be evaluated leaves the field visible, so its other checks still apply.
    private static bool IsVisible(List<FormValidationError> errors, FormField field, RuleScope rules)
    {
        // A boolean relevance expression, when present, supersedes the single-comparison rule.
        if (string.IsNullOrWhiteSpace(field.RelevanceExpression))
        {
            return field.VisibilityRule is null || Matches(field.VisibilityRule, rules);
        }

        var relevance = rules.Evaluate(field.RelevanceExpression);
        if (!relevance.Succeeded)
        {
            errors.Add(UnusableRule(field, "relevance rule", relevance));
            return true;
        }

        return EvaluationScope.ToBoolean(relevance.Value);
    }

    private static bool Matches(FieldVisibilityRule rule, RuleScope rules)
    {
        var actual = rules.Values.GetValueOrDefault(rule.DependsOnFieldId);
        var order = OrderOf(actual, rule.MatchValue, rules.Options.EffectiveTimeZone);

        return rule.Operator switch
        {
            ComparisonOperator.Equals => order is 0 || AreEqual(actual, rule.MatchValue),
            ComparisonOperator.NotEquals => order is not 0 && !AreEqual(actual, rule.MatchValue),
            ComparisonOperator.GreaterThan => order > 0,
            ComparisonOperator.GreaterThanOrEqual => order >= 0,
            ComparisonOperator.LessThan => order < 0,
            ComparisonOperator.LessThanOrEqual => order <= 0,
            ComparisonOperator.Contains => FieldValue.Text(actual).Contains(FieldValue.Text(rule.MatchValue), StringComparison.OrdinalIgnoreCase),
            ComparisonOperator.IsEmpty => FieldValue.IsMissing(actual),
            ComparisonOperator.IsNotEmpty => !FieldValue.IsMissing(actual),
            ComparisonOperator.In => ItemsOf(actual).Any(item => ItemsOf(rule.MatchValue).Any(allowed => AreEqual(item, allowed))),
            _ => true,
        };
    }

    // Null when the values have no order: at least one is neither a date, a time nor a number.
    private static int? OrderOf(object? actual, object? expected, TimeZoneInfo timeZone)
        => DateOrTimeOrder.Compare(actual, expected, timeZone)
            ?? (FieldValue.TryToNumber(actual, out var left) && FieldValue.TryToNumber(expected, out var right) ? left.CompareTo(right) : null);

    private static IReadOnlyList<object?> ItemsOf(object? value) => FieldValue.Canonical(value) switch
    {
        null => [],
        IReadOnlyList<object?> items => items,
        var single => [single],
    };

    private static void ReportUnusableCalculation(List<FormValidationError> errors, FormField field, RuleScope rules)
    {
        if (!string.IsNullOrWhiteSpace(field.CalculatedExpression)
            && rules.Evaluate(field.CalculatedExpression) is { Succeeded: false } calculation)
        {
            errors.Add(UnusableRule(field, "calculation", calculation));
        }
    }

    private static FormValidationError UnusableRule(FormField field, string rule, ExpressionResult result)
        => new(field.FieldId, $"{field.Label} has a {rule} that cannot be evaluated: {result.Diagnostic}");

    private static void ValidateType(List<FormValidationError> errors, FormField field, object? rawValue)
    {
        switch (field.Type)
        {
            case FormFieldType.Numeric when !FieldValue.TryToNumber(rawValue, out _):
                errors.Add(new FormValidationError(field.FieldId, $"{field.Label} must be numeric."));
                break;
            case FormFieldType.YesNo when !IsBoolean(rawValue):
                errors.Add(new FormValidationError(field.FieldId, $"{field.Label} must be true/false."));
                break;
            case FormFieldType.SingleChoice when field.Choices.Count > 0 && !ContainsChoice(field, rawValue):
                errors.Add(new FormValidationError(field.FieldId, $"{field.Label} must match an allowed choice."));
                break;
            case FormFieldType.MultipleChoice when FieldValue.Canonical(rawValue) is not IReadOnlyList<object?>:
                errors.Add(new FormValidationError(field.FieldId, $"{field.Label} must provide a list of choices."));
                break;
            case FormFieldType.MultipleChoice when field.Choices.Count > 0 && FieldValue.Canonical(rawValue) is IReadOnlyList<object?> selected && !AllChoicesAllowed(field, selected):
                errors.Add(new FormValidationError(field.FieldId, $"{field.Label} contains a value outside the allowed choices."));
                break;
            case FormFieldType.Hyperlink when !Uri.TryCreate(FieldValue.Text(rawValue), UriKind.Absolute, out _):
                errors.Add(new FormValidationError(field.FieldId, $"{field.Label} must be a valid URL."));
                break;
            case FormFieldType.Date when !DateOnly.TryParse(FieldValue.Text(rawValue), CultureInfo.InvariantCulture, DateTimeStyles.None, out _):
                errors.Add(new FormValidationError(field.FieldId, $"{field.Label} must be a date."));
                break;
            case FormFieldType.Time when !TimeOnly.TryParse(FieldValue.Text(rawValue), CultureInfo.InvariantCulture, DateTimeStyles.None, out _):
                errors.Add(new FormValidationError(field.FieldId, $"{field.Label} must be a time."));
                break;
            case FormFieldType.DateTime when !DateTimeOffset.TryParse(FieldValue.Text(rawValue), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _):
                errors.Add(new FormValidationError(field.FieldId, $"{field.Label} must be a date/time."));
                break;
        }
    }

    private static void ValidateRules(List<FormValidationError> errors, FormField field, object? rawValue)
    {
        var text = FieldValue.Text(rawValue);

        if (!string.IsNullOrWhiteSpace(field.Validation.RegexPattern) &&
            !IsRegexMatch(text, field.Validation.RegexPattern!, out var regexErrorMessage))
        {
            errors.Add(new FormValidationError(field.FieldId, regexErrorMessage ?? $"{field.Label} does not match the required format."));
        }

        if (field.Validation.MinLength is { } minLength && text.Length < minLength)
        {
            errors.Add(new FormValidationError(field.FieldId, $"{field.Label} must be at least {minLength} character(s)."));
        }

        if (field.Validation.MaxLength is { } maxLength && text.Length > maxLength)
        {
            errors.Add(new FormValidationError(field.FieldId, $"{field.Label} must be at most {maxLength} character(s)."));
        }

        if (FieldValue.TryToNumber(rawValue, out var numericValue))
        {
            if (field.Validation.MinNumericValue is { } min && numericValue < min)
            {
                errors.Add(new FormValidationError(field.FieldId, $"{field.Label} must be >= {min}."));
            }

            if (field.Validation.MaxNumericValue is { } max && numericValue > max)
            {
                errors.Add(new FormValidationError(field.FieldId, $"{field.Label} must be <= {max}."));
            }
        }
    }

    private static void ValidateConstraintExpression(
        List<FormValidationError> errors,
        FormField field,
        object? rawValue,
        RuleScope rules)
    {
        if (string.IsNullOrWhiteSpace(field.Validation.ConstraintExpression))
        {
            return;
        }

        var constraint = rules.WithSelf(rawValue).Evaluate(field.Validation.ConstraintExpression);
        if (!constraint.Succeeded)
        {
            errors.Add(UnusableRule(field, "constraint", constraint));
        }
        else if (!FieldValue.IsMissing(rawValue) && !EvaluationScope.ToBoolean(constraint.Value))
        {
            errors.Add(new FormValidationError(
                field.FieldId,
                field.Validation.ConstraintMessage ?? $"{field.Label} does not satisfy its constraint."));
        }
    }

    private static void ValidateMediaRules(List<FormValidationError> errors, FormField field, int mediaCount)
    {
        if (field.Validation.MinMediaCount is { } minMedia && mediaCount < minMedia)
        {
            errors.Add(new FormValidationError(field.FieldId, $"{field.Label} requires at least {minMedia} media item(s)."));
        }

        if (field.Validation.MaxMediaCount is { } maxMedia && mediaCount > maxMedia)
        {
            errors.Add(new FormValidationError(field.FieldId, $"{field.Label} allows at most {maxMedia} media item(s)."));
        }
    }

    private static int CountMedia(IEnumerable<FieldMediaAttachment> media, FormField field)
    {
        if (!IsMediaField(field.Type))
        {
            return 0;
        }

        return media.Count(item =>
            string.Equals(item.FieldId, field.FieldId, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsMediaField(FormFieldType fieldType)
        => fieldType is FormFieldType.Photo or FormFieldType.Video or FormFieldType.Audio or FormFieldType.Signature or FormFieldType.Sketch or FormFieldType.File;

    private static bool ContainsChoice(FormField field, object? rawValue)
    {
        var value = FieldValue.Text(rawValue);
        return field.Choices.Any(choice => string.Equals(choice.Value, value, StringComparison.OrdinalIgnoreCase));
    }

    private static bool AllChoicesAllowed(FormField field, IReadOnlyList<object?> selected)
        => selected.All(value => field.Choices.Any(choice => string.Equals(choice.Value, FieldValue.Text(value), StringComparison.OrdinalIgnoreCase)));

    private static bool IsBoolean(object? value)
        => FieldValue.Canonical(value) is bool || bool.TryParse(FieldValue.Text(value), out _);

    private static bool AreEqual(object? left, object? right)
        => FieldValue.TryToNumber(left, out var leftNumber) && FieldValue.TryToNumber(right, out var rightNumber)
            ? Math.Abs(leftNumber - rightNumber) < 0.000001
            : string.Equals(FieldValue.Text(left), FieldValue.Text(right), StringComparison.OrdinalIgnoreCase);

    private static bool IsRegexMatch(string input, string pattern, out string? errorMessage)
    {
        errorMessage = null;

        try
        {
            return Regex.IsMatch(input, pattern, RegexOptions.None, RegexEvaluationTimeout);
        }
        catch (ArgumentException)
        {
            errorMessage = "Validation pattern is invalid.";
            return false;
        }
        catch (RegexMatchTimeoutException)
        {
            errorMessage = "Validation pattern timed out.";
            return false;
        }
    }

    private readonly record struct RuleScope(Dictionary<string, object?> Values, ExpressionEvaluationOptions Options)
    {
        public ExpressionResult Evaluate(string expression)
            => ExpressionEvaluator.EvaluateDetailed(expression, Values, Options);

        public RuleScope WithSelf(object? value)
            => this with
            {
                Values = new Dictionary<string, object?>(Values, StringComparer.OrdinalIgnoreCase)
                {
                    [Tokenizer.SelfReferenceKey] = value,
                },
            };
    }
}

/// <summary>
/// Result of validating a field record.
/// </summary>
public sealed class FormValidationResult
{
    /// <summary>
    /// Initializes a validation result.
    /// </summary>
    public FormValidationResult(IReadOnlyList<FormValidationError> errors)
    {
        Errors = errors;
    }

    /// <summary>Validation errors. Empty means the record is valid.</summary>
    public IReadOnlyList<FormValidationError> Errors { get; }

    /// <summary>Whether no validation errors were found.</summary>
    public bool IsValid => Errors.Count == 0;
}

/// <summary>
/// Field-level validation error.
/// </summary>
public sealed record FormValidationError(string FieldId, string Message);
