// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using System.Xml;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Export;

internal static class ExportValue
{
    // A single cell joins a list with ';', the separator spreadsheets leave intact.
    public static object? Cell(CapturedAnswers answers, FormField field)
    {
        if (FormFieldTypes.IsMedia(field.Type))
        {
            return string.Join(';', MediaOf(answers, field).Select(MediaName));
        }

        return FieldValue.Canonical(answers.Values.GetValueOrDefault(field.FieldId)) switch
        {
            IReadOnlyList<object?> items => string.Join(';', items.Select(FieldValue.Text)),
            var value => value,
        };
    }

    public static IEnumerable<FieldMediaAttachment> MediaOf(CapturedAnswers answers, FormField field)
        => answers.Media.Where(media =>
            string.IsNullOrWhiteSpace(media.FieldId)
            || string.Equals(media.FieldId, field.FieldId, StringComparison.OrdinalIgnoreCase));

    public static string MediaName(FieldMediaAttachment media) => media.FileName ?? media.AttachmentId;

    public static string NeutralizeFormula(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        var first = value[0];
        if (first is not ('=' or '+' or '-' or '@' or '\t' or '\r' or '\n'))
        {
            return value;
        }

        // Preserve signed numeric literals such as negative coordinates.
        if (first is '+' or '-'
            && double.TryParse(value, NumberStyles.Float | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _))
        {
            return value;
        }

        return "'" + value;
    }

    public static string UniqueName(string requested, HashSet<string> used)
    {
        var name = requested;
        for (var attempt = 1; !used.Add(name); attempt++)
        {
            name = attempt == 1 ? $"{requested}_rows" : string.Create(CultureInfo.InvariantCulture, $"{requested}_rows{attempt}");
        }

        return name;
    }

    // The first of two equal names keeps it, so a form field never takes the name of a record column.
    public static IReadOnlyList<string> DistinctNames(IReadOnlyList<string> names, Action<string, string> warn)
    {
        var requested = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return names.Select(NameApart).ToList();

        string NameApart(string name)
        {
            if (used.Add(name))
            {
                return name;
            }

            var distinct = NumberUntilUnused($"{name}_answer", requested);
            used.Add(distinct);
            warn(name, $"Another column has this name, so this field was exported as '{distinct}'.");
            return distinct;
        }
    }

    public static string XmlSafe(string value, Action<string> warn)
    {
        var safe = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (i + 1 < value.Length && XmlConvert.IsXmlSurrogatePair(value[i + 1], value[i]))
            {
                safe.Append(value, i++, 2);
            }
            else
            {
                safe.Append(XmlConvert.IsXmlChar(value[i]) ? value[i] : '\uFFFD');
            }
        }

        var result = safe.ToString();
        if (!string.Equals(result, value, StringComparison.Ordinal))
        {
            warn("Characters that XML does not allow were replaced.");
        }

        return result;
    }

    // Replaced characters can make two names equal, so a replaced name is numbered until it is distinct.
    public static Dictionary<string, string> XmlNames(IEnumerable<string> names, Action<string, string> warn)
    {
        var safeNames = names.Distinct(StringComparer.Ordinal)
            .Select(name => (Name: name, Safe: XmlSafe(name, message => warn(name, message))))
            .ToList();
        var used = safeNames.Where(entry => entry.Name == entry.Safe).Select(entry => entry.Name).ToHashSet(StringComparer.Ordinal);
        return safeNames.ToDictionary(entry => entry.Name, entry => entry.Name == entry.Safe ? entry.Name : NumberUntilUnused(entry.Safe, used), StringComparer.Ordinal);
    }

    private static string NumberUntilUnused(string requested, HashSet<string> used)
    {
        var name = requested;
        for (var number = 2; !used.Add(name); number++)
        {
            name = string.Create(CultureInfo.InvariantCulture, $"{requested}_{number}");
        }

        return name;
    }

    // Cuts on a whole character, so a multi-unit character is never split.
    public static string CutToFit(string value, int limit, Func<Rune, int> sizeOf)
    {
        var size = 0;
        var length = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            size += sizeOf(rune);
            if (size > limit)
            {
                return value[..length];
            }

            length += rune.Utf16SequenceLength;
        }

        return value;
    }
}
