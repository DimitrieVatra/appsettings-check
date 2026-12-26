using System.Globalization;
using System.Text;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace AppSettingsCheck.Tests;

/// <summary>The ten cases that such a tool gets wrong most easily.</summary>
public class HardestCasesTests
{
    [Fact]
    public void Case_01_One_entry_over_three_leaves_two()
    {
        Finding finding = Assert.Single(Subject.Inspect(
            """
            {
              "Origins": [
                "a",
                "b",
                "c"
              ]
            }
            """,
            """{ "Origins": ["x"] }"""));

        Assert.Equal((FindingCodes.LeftOverEntries, FindingLevel.Warning, "Origins", 1), (finding.Code, finding.Level, finding.Key, finding.Line));
        Assert.Equal([("Origins:1", 4), ("Origins:2", 5)], finding.LeftOver.Select(place => (place.Key, place.Line)));
    }

    [Fact]
    public void Case_01_Entries_are_in_number_order_beyond_ten()
    {
        string twelve = string.Join(',', Enumerable.Range(0, 12));
        Finding finding = Assert.Single(Subject.Inspect($"{{\"L\":[{twelve}]}}", """{"L":[0]}"""));

        Assert.Equal(
            Enumerable.Range(1, 11).Select(position => "L:" + position.ToString(CultureInfo.InvariantCulture)),
            finding.LeftOver.Select(place => place.Key));
    }

    [Fact]
    public void Case_02_An_empty_list_clears_nothing()
    {
        const string three = """{"Items":["a","b","c"]}""";
        const string empty = """{"Items":[]}""";

        Assert.Equal(["ASC001 Items: Items:0 Items:1 Items:2"], Subject.Summarize(three, empty));

        // The judge: all three stay, and the key itself gets an empty text (a null up to .NET 9).
        IConfigurationRoot merged = Judge.Merge(Judge.Load(three)!, Judge.Load(empty)!);
        Assert.Equal(["a", "b", "c"], merged.GetSection("Items").GetChildren().Select(child => child.Value));
        Assert.Equal(string.Empty, merged["Items"]);
    }

    [Theory]
    [InlineData("""{"Items":{"0":"x"}}""")]
    [InlineData("""{"Items:0":"x"}""")]
    public void Case_03_A_position_written_out_is_deliberate(string environment) =>
        Assert.Empty(Subject.Inspect("""{"Items":["a","b","c"]}""", environment));

    [Fact]
    public void Case_04_Null_leaves_a_list_but_replaces_a_value()
    {
        Assert.Equal(["ASC001 Items: Items:0 Items:1"], Subject.Summarize("""{"Items":["a","b"]}""", """{"Items":null}"""));
        Assert.Empty(Subject.Inspect("""{"Items":"a"}""", """{"Items":null}"""));
    }

    [Theory]
    [InlineData("""{"Api":{"Url":"u","Key":"k"}}""", """{"Api":"x"}""", "ASC002 Api: Api:Key Api:Url")]
    [InlineData("""{"Api":"x"}""", """{"Api":{"Url":"u"}}""", "ASC002 Api: Api")]
    [InlineData("""{"Api":["u"]}""", """{"Api":"x"}""", "ASC002 Api: Api:0")]
    [InlineData("""{"Api":"x"}""", """{"Api":["u"]}""", "ASC002 Api: Api")]
    [InlineData("""{"Api":{"Url":"u"}}""", """{"Api":null}""", "ASC002 Api: Api:Url")]
    public void Case_05_A_value_and_a_section_both_stay(string baseContent, string environment, string expected) =>
        Assert.Equal([expected], Subject.Summarize(baseContent, environment));

    [Fact]
    public void Case_06_The_same_key_twice_is_refused_and_two_halves_of_a_section_are_not()
    {
        const string twice = "{\n\"Api\":{\"Url\":1},\n\"Api:Url\":2}";
        Assert.Null(Judge.Load(twice));
        SettingsProblem problem = Assert.Single(Subject.Read(twice).Problems);
        Assert.Equal((FindingCodes.DuplicateKey, "Api:Url", 3), (problem.Code, problem.Key, problem.Line));

        const string halves = """{"Api":{"A":1},"api":{"B":2}}""";
        Dictionary<string, string?> table = Subject.TableOf(Subject.Read(halves));
        Assert.Equal(2, table.Count);
        Assert.All(Judge.Load(halves)!.Table, pair => Assert.Equal(pair.Value, table[pair.Key]));
    }

    [Theory]
    [InlineData("ITEMS", "items", true)]
    [InlineData("Straße", "STRASSE", false)]
    [InlineData("İtems", "items", false)]
    [InlineData("ıtems", "ITEMS", false)]
    [InlineData("Größe", "GRÖßE", true)]
    public void Case_07_Case_is_ignored_as_in_dotnet_also_in_Turkish(string baseKey, string environmentKey, bool isSame)
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
        try
        {
            string baseContent = $"{{\"{baseKey}\":[1,2]}}";
            string environment = $"{{\"{environmentKey}\":[1]}}";
            Assert.Equal(isSame ? [$"ASC001 {environmentKey}: {baseKey}:1"] : [], Subject.Summarize(baseContent, environment));

            IConfigurationRoot merged = Judge.Merge(Judge.Load(baseContent)!, Judge.Load(environment)!);
            Assert.Equal(isSame ? 1 : 2, merged.GetChildren().Count());
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void Case_08_A_log_target_keeps_the_arguments_of_another()
    {
        Finding finding = Assert.Single(Subject.Inspect(
            """{"WriteTo":[{"Name":"File","Args":{"path":"log.txt"}}]}""",
            """{"WriteTo":[{"Name":"Seq"}]}"""));

        Assert.Equal((FindingCodes.MixedEntry, FindingLevel.Note, "WriteTo:0"), (finding.Code, finding.Level, finding.Key));
        Assert.Equal(["WriteTo:0:Args"], finding.LeftOver.Select(place => place.Key));
    }

    public static TheoryData<string> Encodings => ["utf-8", "utf-8 with mark", "utf-16", "utf-16BE", "utf-32"];

    [Theory]
    [MemberData(nameof(Encodings))]
    public void Case_09_Comments_commas_marks_and_odd_names_keep_their_lines(string encodingName)
    {
        const string content = "// first\r\n{\r\n  /* two\r\n lines */ \"\\u004c\": [\r\n    \"a\",\r\n    \"ü\", // here\r\n  ],\r\n  \"\": {\r\n    \"\": 1,\r\n  },\r\n}\r\n";
        Encoding encoding = encodingName.StartsWith("utf-8", StringComparison.Ordinal)
            ? new UTF8Encoding(encodingName.EndsWith("mark", StringComparison.Ordinal))
            : Encoding.GetEncoding(encodingName);
        byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes(content)];

        SettingsFile file = Subject.Read(bytes);
        Assert.Empty(file.Problems);
        Assert.Equal(Judge.Load(bytes)!.Table, Subject.TableOf(file));

        SettingsNode list = file.Root.Find("l")!;
        Assert.Equal(("L", 4), (list.Key, list.ListLine));
        Assert.Equal([5, 6], list.Children.Select(entry => entry.ValueLine));
        SettingsNode nameless = file.Root.Find("")!.Find("")!;
        Assert.Equal((":", 9), (nameless.Key, nameless.ValueLine));
    }

    [Fact]
    public void Case_10_A_password_at_the_broken_place_stays_hidden()
    {
        const string broken = "{\n  \"Password\": \"hunter2\"hunter2\n}";
        Assert.Null(Judge.Load(broken));

        SettingsProblem problem = Assert.Single(Subject.Read(broken).Problems);
        Assert.Equal((FindingCodes.NotReadable, 2, null), (problem.Code, problem.Line, problem.Key));
        Assert.DoesNotContain("hunter", problem.Sentence, StringComparison.OrdinalIgnoreCase);
    }
}
