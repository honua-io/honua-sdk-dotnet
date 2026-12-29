// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Honua.Sdk.Scenes;

// A text without its percent, JSON and HTML escapes, which still knows where each character stands in the original.
internal sealed partial class UnescapedText
{
    public const string Redacted = "[redacted]";

    // Each pass removes one level of escapes that were escaped again.
    private const int MaxPasses = 8;

    private readonly string _original;
    private int[] _starts;
    private int[] _ends;

    private UnescapedText(string original)
    {
        _original = original;
        _starts = [.. Enumerable.Range(0, original.Length)];
        _ends = [.. Enumerable.Range(1, original.Length)];
        Text = original;
    }

    public string Text { get; private set; }

    public static UnescapedText Of(string original)
    {
        var text = new UnescapedText(original);
        for (var pass = 0; pass < MaxPasses && text.RemoveOneLevel(); pass++)
        {
        }

        return text;
    }

    public string Hide(IEnumerable<Capture> found, IEnumerable<Capture> foundInOriginal)
    {
        var parts = found.Where(static part => part.Length > 0).Select(part => (Start: _starts[part.Index], End: _ends[part.Index + part.Length - 1]))
            .Concat(foundInOriginal.Where(static part => part.Length > 0).Select(static part => (Start: part.Index, End: part.Index + part.Length)));
        var result = new StringBuilder();
        var written = 0;
        foreach (var (start, end) in parts.Order())
        {
            if (start >= written)
            {
                result.Append(_original, written, start - written).Append(Redacted);
            }

            written = Math.Max(written, end);
        }

        return result.Append(_original, written, _original.Length - written).ToString();
    }

    private bool RemoveOneLevel()
    {
        var text = new StringBuilder(Text.Length);
        List<int> starts = new(Text.Length), ends = new(Text.Length);
        var read = 0;
        foreach (Match escape in Escapes().Matches(Text))
        {
            var plain = Unescape(escape);
            if (plain == escape.Value)
            {
                continue;
            }

            Copy(escape.Index);
            text.Append(plain);
            starts.AddRange(Enumerable.Repeat(_starts[escape.Index], plain.Length));
            ends.AddRange(Enumerable.Repeat(_ends[escape.Index + escape.Length - 1], plain.Length));
            read = escape.Index + escape.Length;
        }

        if (read == 0)
        {
            return false;
        }

        Copy(Text.Length);
        (Text, _starts, _ends) = (text.ToString(), [.. starts], [.. ends]);
        return true;

        void Copy(int end)
        {
            text.Append(Text, read, end - read);
            starts.AddRange(_starts.AsSpan(read, end - read));
            ends.AddRange(_ends.AsSpan(read, end - read));
        }
    }

    private static string Unescape(Match escape) => escape.Value switch
    {
        ['%', ..] => Uri.UnescapeDataString(escape.Value),
        ['&', ..] => WebUtility.HtmlDecode(escape.Value),
        ['\\', 'u' or 'U' or 'x' or 'X', .. var code] => ((char)ushort.Parse(code, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToString(),
        _ => escape.Value[1..],
    };

    [GeneratedRegex(@"(?:%[0-9a-f]{2})+|\\u[0-9a-f]{4}|\\x[0-9a-f]{2}|\\[/""'\\]|&(?:#[0-9]{1,7}|#x[0-9a-f]{1,6}|[a-z]{2,6});", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Escapes();
}
