using System.Globalization;
using System.Text;

namespace AppSettingsCheck.Tests;

/// <summary>
/// Writes settings files that are as awkward as they may be. The names come from a short list, so that the two
/// files of a pair meet at the same keys again and again.
/// </summary>
internal sealed class PairGenerator(int seed)
{
    private static readonly string[] CommonNames = ["A", "a", "B", "Items", "items", "Url"];

    private static readonly string[] OddNames =
    [
        "ITEMS", "0", "1", "2", "01", "10", "-1", "", "i", "I", "İ", "ı", "É", "é",
        "A:B", "Items:0", "Items:1", "items:2", ":", "B:", ":A", "A:Items:0", "😀", "with space", "ß", "ẞ",
    ];

    private static readonly string[] Scalars =
        ["1", "1.0", "-0", "1E5", "true", "false", "\"x\"", "\"y\"", "\"True\"", "\"1\"", "\"ü\"", "\"a:b\"", "\"\\u0041\""];

    private readonly Random random = new(seed);

    public byte[] NextFile()
    {
        var text = new StringBuilder();
        Space(text);
        WriteObject(text, depth: 0);
        Space(text);
        return random.Next(20) switch
        {
            0 => [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(text.ToString())],
            1 => [.. Encoding.Unicode.Preamble, .. Encoding.Unicode.GetBytes(text.ToString())],
            _ => Encoding.UTF8.GetBytes(text.ToString()),
        };
    }

    private void WriteValue(StringBuilder text, int depth)
    {
        int kind = random.Next(depth > 4 ? 6 : 14);
        switch (kind)
        {
            case < 5:
                text.Append(Scalars[random.Next(Scalars.Length)]);
                break;
            case 5:
                text.Append("null");
                break;
            case < 10:
                WriteObject(text, depth);
                break;
            default:
                WriteList(text, depth);
                break;
        }
    }

    private void WriteObject(StringBuilder text, int depth)
    {
        text.Append('{');

        // Most names are taken once, or nearly every file would be refused. Now and then one comes back.
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int count = random.Next(depth == 0 ? 6 : 4);
        for (int i = 0; i < count; i++)
        {
            string name = random.Next(3) > 0 ? CommonNames[random.Next(CommonNames.Length)] : OddNames[random.Next(OddNames.Length)];
            if (!taken.Add(name) && random.Next(12) > 0)
            {
                continue;
            }

            Space(text);
            text.Append('"').Append(random.Next(10) == 0 ? EscapeAll(name) : name).Append('"');
            if (random.Next(40) == 0)
            {
                // The library accepts no comment between a name and its colon.
                Space(text);
            }

            text.Append(':');
            Space(text);
            WriteValue(text, depth + 1);
            Space(text);
            text.Append(',');
        }

        EndWith(text, '}');
    }

    private void WriteList(StringBuilder text, int depth)
    {
        text.Append('[');
        int count = random.Next(5);
        for (int i = 0; i < count; i++)
        {
            Space(text);
            WriteValue(text, depth + 1);
            Space(text);
            text.Append(',');
        }

        EndWith(text, ']');
    }

    /// <summary>Leaves the last comma away three times out of four.</summary>
    private void EndWith(StringBuilder text, char end)
    {
        if (text[^1] == ',' && random.Next(4) > 0)
        {
            text.Length--;
        }

        text.Append(end);
    }

    private void Space(StringBuilder text) => text.Append(random.Next(12) switch
    {
        0 => "\n",
        1 => "\r\n",
        2 => " // a comment, with \"Items\": [1]\n",
        3 => "/* and { another */",
        4 => "\t ",
        _ => string.Empty,
    });

    private static string EscapeAll(string name) =>
        string.Concat(name.Select(character => string.Create(CultureInfo.InvariantCulture, $"\\u{(int)character:X4}")));
}
