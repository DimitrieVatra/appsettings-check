using System.Globalization;
using System.Text;

namespace AppSettingsCheck;

/// <summary>The output for people.</summary>
internal static class TextReport
{
    // Up to here every key gets a line of its own. Above, neighbouring positions share one.
    private const int SingleLines = 10;

    public static string Write(CheckResult result, bool isStrict)
    {
        var text = new StringBuilder();
        foreach (Comparison comparison in result.Comparisons.Where(comparison => comparison.IsCompared && comparison.Keys is not null))
        {
            WriteKeys(text, comparison);
        }

        foreach (Finding finding in result.Findings)
        {
            WriteFinding(text, finding);
        }

        WriteAdvice(text, result, isStrict);
        WriteSummary(text, result);
        return text.ToString();
    }

    private static void WriteKeys(StringBuilder text, Comparison comparison)
    {
        Line(text, $"{Escape(comparison.EnvironmentPath)} over {Escape(comparison.BasePath)}");
        foreach (MergedKey key in comparison.Keys!)
        {
            string state = key.State switch
            {
                KeyState.New => "new",
                KeyState.Replaced => "replaced",
                KeyState.Same => "same",
                _ => "left over",
            };
            string places = (key.EnvironmentLine, key.BaseLine) switch
            {
                ({ } environmentLine, { } baseLine) => string.Create(
                    CultureInfo.InvariantCulture,
                    $"{Escape(comparison.EnvironmentPath)}:{environmentLine}, over {Escape(comparison.BasePath)}:{baseLine}"),
                ({ } environmentLine, null) => string.Create(
                    CultureInfo.InvariantCulture, $"{Escape(comparison.EnvironmentPath)}:{environmentLine}"),
                _ => string.Create(CultureInfo.InvariantCulture, $"{Escape(comparison.BasePath)}:{key.BaseLine}"),
            };
            Line(text, $"  {state,-9}  {ShowKey(key.Key)}  ({places})");
        }

        if (comparison.Keys.Count == 0)
        {
            Line(text, $"  The environment file sets no key.");
        }

        Line(text, $"");
    }

    private static void WriteFinding(StringBuilder text, Finding finding)
    {
        string line = finding.Line is { } number ? string.Create(CultureInfo.InvariantCulture, $":{number}") : string.Empty;
        string key = finding.Key is null ? string.Empty : ": " + ShowKey(finding.Key);
        Line(text, $"{Escape(finding.File)}{line}: {NameOf(finding.Level)} {finding.Code}{key}");
        WriteWrapped(text, finding.Message, "  ");

        foreach (IReadOnlyList<KeyPlace> run in FindRuns(finding.LeftOver))
        {
            KeyPlace first = run[0];
            KeyPlace last = run[^1];
            if (run.Count == 1)
            {
                Line(text, $"    {ShowKey(first.Key)}  ({Escape(first.File)}:{first.Line})");
            }
            else
            {
                Line(text, $"    {ShowKey(first.Key)} to {ShowKey(last.Key)}  ({Escape(first.File)}:{first.Line} to {last.Line})");
            }
        }

        Line(text, $"");
    }

    /// <summary>In a long result, positions that follow each other are put together. Nothing is left out.</summary>
    private static IEnumerable<IReadOnlyList<KeyPlace>> FindRuns(IReadOnlyList<KeyPlace> places)
    {
        var run = new List<KeyPlace>();
        foreach (KeyPlace place in places)
        {
            if (run.Count > 0 && (places.Count <= SingleLines || !Follows(run[^1].Key, place.Key)))
            {
                yield return run;
                run = [];
            }

            run.Add(place);
        }

        if (run.Count > 0)
        {
            yield return run;
        }
    }

    private static bool Follows(string key, string next)
    {
        int start = key.LastIndexOf(':') + 1;
        return next.LastIndexOf(':') + 1 == start
            && key.AsSpan(0, start).Equals(next.AsSpan(0, start), StringComparison.OrdinalIgnoreCase)
            && int.TryParse(key.AsSpan(start), NumberStyles.None, CultureInfo.InvariantCulture, out int position)
            && int.TryParse(next.AsSpan(start), NumberStyles.None, CultureInfo.InvariantCulture, out int nextPosition)
            && nextPosition == position + 1L;
    }

    private static void WriteAdvice(StringBuilder text, CheckResult result, bool isStrict)
    {
        Finding[] withAdvice = [.. result.Findings.Where(finding => finding.Level != FindingLevel.Error)];
        if (withAdvice.Length == 0)
        {
            return;
        }

        string key = withAdvice.Select(finding => finding.Key!).FirstOrDefault(IsPlainInEveryShell) ?? "<key>";
        Line(text, $"What you can do");
        Line(text, $"  If a merge is meant, say so: --allow {key}");
        if (Has(FindingCodes.LeftOverEntries))
        {
            Line(text, $"  If not (ASC001): write the missing positions in the environment file too, or");
            Line(text, $"  keep the list in the environment files only and take it out of the base file.");
        }

        if (Has(FindingCodes.ValueAndSection))
        {
            Line(text, $"  If not (ASC002): give the key the same form in both files.");
        }

        if (Has(FindingCodes.MixedEntry))
        {
            Line(text, $"  If not (ASC005): write these keys in the environment file too, or keep the");
            Line(text, $"  list in the environment files only.");
            if (!isStrict)
            {
                Line(text, $"  Notes do not change the exit code. With --strict they do.");
            }
        }

        Line(text, $"");

        bool Has(string code) => withAdvice.Any(finding => finding.Code == code);
    }

    private static void WriteSummary(StringBuilder text, CheckResult result)
    {
        foreach (Comparison comparison in result.Comparisons.Where(comparison => !comparison.IsCompared))
        {
            Line(text, $"Not compared: {Escape(comparison.EnvironmentPath)}, because it or its base file cannot be loaded.");
        }

        foreach (string key in result.UnusedAllows)
        {
            Line(text, $"--allow {ShowKey(key)} was not needed: there is no warning or note for this key.");
        }

        int compared = result.Comparisons.Count(comparison => comparison.IsCompared);
        string bases = result.BasePaths.Count == 1
            ? Escape(result.BasePaths[0])
            : CountOf(result.BasePaths.Count, "base file");
        string found = string.Join(", ", new[]
        {
            (Count: result.Count(FindingLevel.Error), Name: "error"),
            (Count: result.Count(FindingLevel.Warning), Name: "warning"),
            (Count: result.Count(FindingLevel.Note), Name: "note"),
        }.Where(part => part.Count > 0).Select(part => CountOf(part.Count, part.Name)));
        if (found.Length == 0)
        {
            found = "nothing to report";
        }

        string allowed = result.AllowedCount == 0
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $" ({result.AllowedCount} more allowed with --allow)");
        Line(text, result.Comparisons.Count == 0
            ? $"Read {bases}, found no environment file beside it to compare: {found}."
            : (FormattableString)$"Compared {CountOf(compared, "environment file")} with {bases}: {found}{allowed}.");
    }

    private static string NameOf(FindingLevel level) => level switch
    {
        FindingLevel.Error => "error",
        FindingLevel.Warning => "warning",
        _ => "note",
    };

    private static string CountOf(int count, string name) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} {name}{(count == 1 ? string.Empty : "s")}");

    private static bool IsPlainInEveryShell(string key) =>
        key.Length > 0 && key[0] != '-' && key.All(character => char.IsAsciiLetterOrDigit(character) || character is ':' or '.' or '_' or '-');

    private static string ShowKey(string key) => key.Length == 0 ? "\"\"" : Escape(key);

    /// <summary>
    /// A name can hold line breaks, terminal commands or marks that turn the direction of writing.
    /// They are shown as \u escapes, so that a name cannot pretend to be a line of this output.
    /// </summary>
    private static string Escape(string name)
    {
        var shown = new StringBuilder(name.Length);
        foreach (Rune rune in name.EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                shown.Append(CultureInfo.InvariantCulture, $"\\u{rune.Value:X4}");
            }
            else
            {
                shown.Append(rune);
            }
        }

        return shown.ToString();
    }

    private static void WriteWrapped(StringBuilder text, string sentence, string indent)
    {
        const int width = 78;
        int length = 0;
        foreach (string word in sentence.Split(' '))
        {
            if (length > 0 && length + 1 + word.Length > width)
            {
                text.Append('\n');
                length = 0;
            }

            text.Append(length == 0 ? indent : " ").Append(word);
            length += (length == 0 ? indent.Length : 1) + word.Length;
        }

        text.Append('\n');
    }

    private static void Line(StringBuilder text, FormattableString line) =>
        text.Append(line.ToString(CultureInfo.InvariantCulture)).Append('\n');
}
