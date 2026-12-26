using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace AppSettingsCheck;

/// <summary>
/// The output for programs. The shape is documented in the README. New properties may be added;
/// anything that would break a reader needs a new version number.
/// </summary>
internal static class JsonReport
{
    private const int Version = 1;

    private static readonly JsonWriterOptions Options = new()
    {
        Indented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    public static string Write(CheckResult result, bool isStrict)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, Options))
        {
            json.WriteStartObject();
            json.WriteNumber("version", Version);
            json.WriteBoolean("strict", isStrict);

            json.WriteStartObject("summary");
            json.WriteNumber("errors", result.Count(FindingLevel.Error));
            json.WriteNumber("warnings", result.Count(FindingLevel.Warning));
            json.WriteNumber("notes", result.Count(FindingLevel.Note));
            json.WriteNumber("allowed", result.AllowedCount);
            json.WriteEndObject();

            json.WriteStartArray("findings");
            foreach (Finding finding in result.Findings)
            {
                WriteFinding(json, finding);
            }

            json.WriteEndArray();

            json.WriteStartArray("comparisons");
            foreach (Comparison comparison in result.Comparisons)
            {
                WriteComparison(json, comparison);
            }

            json.WriteEndArray();

            json.WriteStartArray("unusedAllows");
            foreach (string key in result.UnusedAllows)
            {
                json.WriteStringValue(key);
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length) + "\n";
    }

    private static void WriteFinding(Utf8JsonWriter json, Finding finding)
    {
        json.WriteStartObject();
        json.WriteString("code", finding.Code);
        json.WriteString("level", finding.Level switch
        {
            FindingLevel.Error => "error",
            FindingLevel.Warning => "warning",
            _ => "note",
        });
        json.WriteString("file", finding.File);
        WriteLine(json, "line", finding.Line);
        json.WriteString("key", finding.Key);
        json.WriteString("message", finding.Message);
        json.WriteStartArray("leftOver");
        foreach (KeyPlace place in finding.LeftOver)
        {
            json.WriteStartObject();
            json.WriteString("key", place.Key);
            json.WriteString("file", place.File);
            json.WriteNumber("line", place.Line);
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    private static void WriteComparison(Utf8JsonWriter json, Comparison comparison)
    {
        json.WriteStartObject();
        json.WriteString("base", comparison.BasePath);
        json.WriteString("environment", comparison.EnvironmentPath);
        json.WriteBoolean("compared", comparison.IsCompared);
        if (comparison.Keys is not null)
        {
            json.WriteStartArray("keys");
            foreach (MergedKey key in comparison.Keys)
            {
                json.WriteStartObject();
                json.WriteString("key", key.Key);
                json.WriteString("state", key.State switch
                {
                    KeyState.New => "new",
                    KeyState.Replaced => "replaced",
                    KeyState.Same => "same",
                    _ => "leftOver",
                });
                WriteLine(json, "environmentLine", key.EnvironmentLine);
                WriteLine(json, "baseLine", key.BaseLine);
                json.WriteEndObject();
            }

            json.WriteEndArray();
        }

        json.WriteEndObject();
    }

    private static void WriteLine(Utf8JsonWriter json, string name, int? line)
    {
        if (line is { } number)
        {
            json.WriteNumber(name, number);
        }
        else
        {
            json.WriteNull(name);
        }
    }
}
