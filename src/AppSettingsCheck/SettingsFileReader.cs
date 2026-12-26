using System.Globalization;
using System.Text;
using System.Text.Json;

namespace AppSettingsCheck;

/// <summary>
/// Reads a file by the rules of Microsoft.Extensions.Configuration.Json (.NET 10): comments and trailing commas
/// are fine, a byte order mark decides the encoding, 64 levels are the limit, names are compared without case.
/// The messages of the JSON reader are never passed on, because they quote the file.
/// </summary>
internal sealed class SettingsFileReader
{
    private const string Hidden = " The text is not shown here, because it may hold a secret.";

    // The depth is left at the default of 64, as .NET configuration does.
    private static readonly JsonReaderOptions Options = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly SettingsNode root = new(parent: null, segment: string.Empty, line: 1);
    private readonly List<SettingsProblem> problems = [];
    private readonly List<OpenElement> open = [];

    private SettingsFileReader()
    {
    }

    /// <param name="path">The file to read.</param>
    /// <param name="shownPath">The path to use in messages.</param>
    public static SettingsFile Read(string path, string shownPath)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Read(stream, shownPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            var reader = new SettingsFileReader();
            reader.Refuse("This file cannot be opened. It may be locked, or the right to read it is missing.", line: null);
            return new SettingsFile(shownPath, reader.root, reader.problems);
        }
    }

    /// <param name="stream">The content of the file.</param>
    /// <param name="shownPath">The path to use in messages.</param>
    public static SettingsFile Read(Stream stream, string shownPath)
    {
        // The same StreamReader that .NET uses: it recognises UTF-8, UTF-16 and UTF-32 by their mark and
        // replaces broken bytes. Without a mark, UTF-16 is read as UTF-8 and then refused, there as here.
        using var text = new StreamReader(stream);
        var reader = new SettingsFileReader();
        reader.Parse(Encoding.UTF8.GetBytes(text.ReadToEnd()));
        return new SettingsFile(shownPath, reader.root, reader.problems);
    }

    private void Parse(byte[] text)
    {
        try
        {
            if (!ParseTokens(text))
            {
                problems.Clear();
                Refuse("The outermost element of this file is not an object in curly braces, and .NET accepts nothing else.", line: null);
            }
        }
        catch (JsonException exception)
        {
            // .NET parses the whole file before it looks at a key, so what was found so far does not count.
            problems.Clear();
            Refuse(DescribeBrokenJson(text), LineOf(text, exception));
        }
    }

    private string DescribeBrokenJson(byte[] text)
    {
        if (Encoding.UTF8.GetString(text).All(char.IsWhiteSpace))
        {
            return "This file is empty, and .NET refuses an empty file. The smallest file it accepts is { }.";
        }

        return open.Count >= 64
            ? "This file is either not valid JSON at this line, or nested deeper than the 64 levels .NET accepts." + Hidden
            : "This file is not valid JSON at this line, or just before it." + Hidden;
    }

    private void Refuse(string sentence, int? line) =>
        problems.Add(new SettingsProblem(FindingCodes.NotReadable, sentence, line));

    /// <returns>False when the outermost element is not an object.</returns>
    private bool ParseTokens(byte[] text)
    {
        var reader = new Utf8JsonReader(text, Options);
        var lines = new LineCounter(text);

        // The place that the next value belongs to.
        SettingsNode node = root;
        int line = 1;

        reader.Read();
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            while (reader.Read())
            {
                // Broken JSON further down is the more useful message, and the one .NET gives.
            }

            return false;
        }

        open.Add(new OpenElement(root, IsList: false, Line: 1, EarlierListLine: null));
        while (reader.Read())
        {
            int tokenLine = lines.LineAt((int)reader.TokenStartIndex);
            if (reader.TokenType is JsonTokenType.EndObject or JsonTokenType.EndArray)
            {
                Close(open[^1]);
                open.RemoveAt(open.Count - 1);
                continue;
            }

            OpenElement parent = open[^1];
            if (reader.TokenType == JsonTokenType.PropertyName)
            {
                if (!TryGetText(ref reader, tokenLine, out string name))
                {
                    return true;
                }

                parent.Count++;
                node = parent.Node.Descend(name, tokenLine);
                line = tokenLine;
                continue;
            }

            if (parent.IsList)
            {
                node = parent.Node.FindOrAdd(parent.Count.ToString(CultureInfo.InvariantCulture), tokenLine);
                node.IsListEntry = true;
                line = tokenLine;
                parent.Count++;
            }

            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                    open.Add(new OpenElement(node, IsList: false, line, EarlierListLine: null));
                    break;

                case JsonTokenType.StartArray:
                    open.Add(new OpenElement(node, IsList: true, line, node.IsList ? node.ListLine : null));
                    node.MarkAsList(line);
                    break;

                case JsonTokenType.String:
                    if (!TryGetText(ref reader, tokenLine, out string value))
                    {
                        return true;
                    }

                    SetOnce(node, ValueKind.Scalar, value, line);
                    break;

                case JsonTokenType.Number:
                    // .NET keeps a number exactly as it is written: 1.0 stays "1.0".
                    SetOnce(node, ValueKind.Scalar, Encoding.UTF8.GetString(reader.ValueSpan), line);
                    break;

                case JsonTokenType.True:
                    SetOnce(node, ValueKind.Scalar, bool.TrueString, line);
                    break;

                case JsonTokenType.False:
                    SetOnce(node, ValueKind.Scalar, bool.FalseString, line);
                    break;

                case JsonTokenType.Null:
                    SetOnce(node, ValueKind.Null, value: null, line);
                    break;

                default:
                    throw new InvalidOperationException("The JSON reader returned a kind of token that it does not document.");
            }
        }

        return true;
    }

    /// <summary>
    /// An escape such as \uD800 without its second half is valid JSON, but cannot become a text.
    /// .NET refuses the file, with an exception of another type.
    /// </summary>
    private bool TryGetText(ref Utf8JsonReader reader, int line, out string text)
    {
        try
        {
            text = reader.GetString()!;
            return true;
        }
        catch (InvalidOperationException)
        {
            problems.Clear();
            Refuse("A \\u escape on this line is only half of a character pair, and .NET cannot read it." + Hidden, line);
            text = string.Empty;
            return false;
        }
    }

    /// <summary>
    /// An empty section or list sets the key itself. .NET does not check for a duplicate here: after
    /// { "A": 1, "A": [] } the key A is simply empty, while the other way round the file is refused.
    /// </summary>
    private void Close(OpenElement element)
    {
        if (element.Count == 0 && element.Node != root)
        {
            element.Node.SetValue(
                element.IsList ? ValueKind.EmptyList : ValueKind.EmptySection,
                element.IsList ? string.Empty : null,
                element.Line);
        }
    }

    private void SetOnce(SettingsNode node, ValueKind kind, string? value, int line)
    {
        if (!node.HasValue)
        {
            node.SetValue(kind, value, line);
            return;
        }

        // A list that is written twice repeats all its positions. One message for the list says it better.
        if (open.Find(element => element.EarlierListLine is not null) is { } list)
        {
            if (!list.IsReported)
            {
                list.IsReported = true;
                AddDuplicate(list.Node, list.EarlierListLine!.Value, list.Line);
            }

            return;
        }

        AddDuplicate(node, node.ValueLine, line);
    }

    private void AddDuplicate(SettingsNode node, int firstLine, int line) =>
        problems.Add(new SettingsProblem(
            FindingCodes.DuplicateKey,
            FormattableString.Invariant($"This file sets the key on line {firstLine} and again on line {line}. .NET refuses to load it."),
            line,
            node.Key));

    /// <summary>The reader counts lines from zero and only at line feeds. This gives the line an editor shows.</summary>
    private static int LineOf(byte[] text, JsonException exception)
    {
        int offset = 0;
        for (long skip = exception.LineNumber ?? 0; skip > 0; skip--)
        {
            int next = Array.IndexOf(text, (byte)'\n', offset);
            if (next < 0)
            {
                break;
            }

            offset = next + 1;
        }

        long position = Math.Clamp(offset + (exception.BytePositionInLine ?? 0), 0, text.Length);
        return new LineCounter(text).LineAt((int)position);
    }

    /// <summary>An object or a list whose end has not been read yet.</summary>
    private sealed record OpenElement(SettingsNode Node, bool IsList, int Line, int? EarlierListLine)
    {
        public int Count { get; set; }

        public bool IsReported { get; set; }
    }

    /// <summary>Turns growing positions into line numbers. A line ends at LF, at CR LF, or at a single CR.</summary>
    private sealed class LineCounter(byte[] text)
    {
        private int position;
        private int line = 1;

        public int LineAt(int offset)
        {
            for (; position < offset; position++)
            {
                if (text[position] == '\n' || (text[position] == '\r' && (position + 1 == text.Length || text[position + 1] != '\n')))
                {
                    line++;
                }
            }

            return line;
        }
    }
}
