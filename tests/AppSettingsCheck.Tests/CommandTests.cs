using System.Globalization;
using System.Text.Json;
using Xunit;

namespace AppSettingsCheck.Tests;

/// <summary>The command as a user or a build meets it.</summary>
public sealed class CommandTests : IDisposable
{
    private const string Three = """{"Origins":["a","b","c"]}""";
    private const string One = """{"Origins":["x"]}""";

    private readonly TemporaryFolder folder = new();

    public void Dispose() => folder.Dispose();

    [Fact]
    public void Exit_code_1_and_the_finding_as_text()
    {
        folder.Write("appsettings.json", Three);
        folder.Write("appsettings.Production.json", One);

        Outcome outcome = Tool.Start(folder.Path);
        Assert.Equal((1, ""), (outcome.ExitCode, outcome.Errors));
        Assert.StartsWith("appsettings.Production.json:1: warning ASC001: Origins\n", outcome.Output, StringComparison.Ordinal);
        Assert.EndsWith("Compared 1 environment file with appsettings.json: 1 warning.\n", outcome.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Exit_code_0_when_there_is_nothing_to_report()
    {
        folder.Write("appsettings.json", Three);
        folder.Write("appsettings.Production.json", """{"Origins":["x","y","z"]}""");

        Outcome outcome = Tool.Start(folder.Path);
        Assert.Equal((0, "Compared 1 environment file with appsettings.json: nothing to report.\n", ""), (outcome.ExitCode, outcome.Output, outcome.Errors));
    }

    [Fact]
    public void Exit_code_2_and_a_clear_message_for_wrong_use()
    {
        string file = folder.Write("base.json", Three);
        string missing = Path.Join(folder.Path, "missing");

        foreach ((string[] arguments, string message) in new (string[], string)[]
        {
            ([folder.Path], "There is no appsettings.json in "),
            ([folder.Path, "--recursive"], "There is no appsettings.json in "),
            ([missing], "There is no file or folder "),
            ([file, missing], "There is no file or folder "),
            ([file, folder.Path], " is a folder. After a file only files can follow."),
            ([folder.Path, file], "Give one folder, or files"),
            ([file, "--recursive"], "--recursive needs a folder"),
            ([file], " alone cannot be compared. Give the base file and at least one environment file"),
            (["--unknown"], "The option --unknown is not known."),
            (["--strict=yes"], "The option --strict=yes is not known, or takes no value."),
            (["-x"], "The option -x is not known."),
            (["--allow"], "--allow needs a key"),
            (["--allow", "--strict"], "--allow needs a key"),
            (["--allow="], "--allow needs a key"),
            (["--format", "xml"], "--format needs text or json."),
            (["--format=JSON"], "--format needs text or json."),
            ([""], "A path is empty."),
        })
        {
            Outcome outcome = Tool.Call(arguments);
            Assert.Equal((2, ""), (outcome.ExitCode, outcome.Output));
            Assert.Contains(message, outcome.Errors, StringComparison.Ordinal);
        }

        Outcome started = Tool.Start(folder.Path);
        Assert.Equal((2, "There is no appsettings.json in this folder. To look into the folders below it as well, add --recursive.\n"), (started.ExitCode, started.Errors));
    }

    [Fact]
    public void Json_has_the_documented_shape()
    {
        folder.Write("appsettings.json", Three);
        folder.Write("appsettings.Größe.json", "\n" + One);

        Outcome outcome = Tool.Start(folder.Path, "--format", "json", "--explain");
        Assert.Equal((1, ""), (outcome.ExitCode, outcome.Errors));
        using JsonDocument document = JsonDocument.Parse(outcome.Output);
        JsonElement root = document.RootElement;
        Assert.Equal(["version", "strict", "summary", "findings", "comparisons", "unusedAllows"], root.EnumerateObject().Select(property => property.Name));
        Assert.Equal(1, root.GetProperty("version").GetInt32());
        Assert.Equal("""{"errors":0,"warnings":1,"notes":0,"allowed":0}""", Compact(root.GetProperty("summary")));

        JsonElement finding = Assert.Single(root.GetProperty("findings").EnumerateArray());
        Assert.Equal(["code", "level", "file", "line", "key", "message", "leftOver"], finding.EnumerateObject().Select(property => property.Name));
        Assert.Equal("appsettings.Größe.json", finding.GetProperty("file").GetString());
        Assert.Equal(2, finding.GetProperty("line").GetInt32());
        Assert.Equal(
            """[{"key":"Origins:1","file":"appsettings.json","line":1},{"key":"Origins:2","file":"appsettings.json","line":1}]""",
            Compact(finding.GetProperty("leftOver")));

        JsonElement comparison = Assert.Single(root.GetProperty("comparisons").EnumerateArray());
        Assert.Equal(
            """{"key":"Origins:0","state":"replaced","environmentLine":2,"baseLine":1}""",
            Compact(comparison.GetProperty("keys")[0]));
        Assert.Equal(
            """{"key":"Origins:1","state":"leftOver","environmentLine":null,"baseLine":1}""",
            Compact(comparison.GetProperty("keys")[1]));
    }

    [Fact]
    public void Json_is_valid_when_there_is_nothing_to_report()
    {
        folder.Write("appsettings.json", "{}");

        Outcome outcome = Tool.Start(folder.Path, "--format=json");
        Assert.Equal((0, ""), (outcome.ExitCode, outcome.Errors));
        using JsonDocument document = JsonDocument.Parse(outcome.Output);
        Assert.Equal(
            """{"version":1,"strict":false,"summary":{"errors":0,"warnings":0,"notes":0,"allowed":0},"findings":[],"comparisons":[],"unusedAllows":[]}""",
            Compact(document.RootElement));
    }

    [Fact]
    public void A_file_that_cannot_be_opened_is_a_finding()
    {
        folder.Write("appsettings.json", Three);
        string locked = folder.Write("appsettings.Production.json", One);
        folder.Write("appsettings.Staging.json", One);

        FileStream? hold = null;
        if (OperatingSystem.IsWindows())
        {
            hold = new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None);
        }
        else
        {
            Assert.SkipWhen(Environment.UserName == "root", "root may read everything");
            File.SetUnixFileMode(locked, UnixFileMode.None);
        }

        using (hold)
        {
            Outcome outcome = Tool.Start(folder.Path);
            Assert.Equal((1, ""), (outcome.ExitCode, outcome.Errors));
            Assert.Contains("appsettings.Production.json: error ASC004\n  This file cannot be opened.", outcome.Output, StringComparison.Ordinal);
            Assert.Contains("Not compared: appsettings.Production.json", outcome.Output, StringComparison.Ordinal);
            Assert.Contains("appsettings.Staging.json:1: warning ASC001", outcome.Output, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_broken_base_file_is_reported_once_and_nothing_is_compared()
    {
        folder.Write("appsettings.json", "{\n\"a\":");
        folder.Write("appsettings.A.json", One);
        folder.Write("appsettings.B.json", "");

        Outcome outcome = Tool.Call(folder.Path);
        Assert.Equal(1, outcome.ExitCode);
        Assert.Equal(2, outcome.Output.Split("error ASC004").Length - 1);
        Assert.Contains("This file is empty", outcome.Output, StringComparison.Ordinal);
        Assert.Contains("Compared 0 environment files", outcome.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_very_long_list_is_short_as_text_and_complete_as_json()
    {
        const int count = 200_000;
        folder.Write("appsettings.json", "{\"L\":[\n" + string.Join(",\n", Enumerable.Range(0, count)) + "\n]}");
        folder.Write("appsettings.Production.json", """{"L":["x"]}""");

        Outcome text = Tool.Start(folder.Path);
        Assert.Equal(1, text.ExitCode);
        Assert.Contains("    L:1 to L:199999  (appsettings.json:3 to 200001)\n", text.Output, StringComparison.Ordinal);
        Assert.True(text.Output.Length < 1000);

        using JsonDocument document = JsonDocument.Parse(Tool.Start(folder.Path, "--format", "json").Output);
        Assert.Equal(count - 1, document.RootElement.GetProperty("findings")[0].GetProperty("leftOver").GetArrayLength());
    }

    [Fact]
    public void Gaps_are_kept_when_positions_are_put_together()
    {
        folder.Write("appsettings.json", $"{{\"L\":[{string.Join(',', Enumerable.Range(0, 15))}],\"L:x\":1}}");
        folder.Write("appsettings.Production.json", """{"L":[1],"L:5":1}""");

        string output = Tool.Call(folder.Path).Output;
        Assert.Contains("    L:1 to L:4  (", output, StringComparison.Ordinal);
        Assert.Contains("    L:6 to L:14  (", output, StringComparison.Ordinal);
        Assert.Contains("    L:x  (", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Notes_count_with_strict_only()
    {
        folder.Write("appsettings.json", """{"L":[{"N":1,"M":2}]}""");
        folder.Write("appsettings.Production.json", """{"L":[{"N":2}]}""");

        Outcome plain = Tool.Call(folder.Path);
        Assert.Equal(0, plain.ExitCode);
        Assert.Contains("note ASC005: L:0", plain.Output, StringComparison.Ordinal);
        Assert.Equal(1, Tool.Call(folder.Path, "--strict").ExitCode);
        Assert.Equal(0, Tool.Call(folder.Path, "--strict", "--allow", "L").ExitCode);
    }

    [Fact]
    public void Allow_silences_one_key_and_says_when_it_was_not_needed()
    {
        folder.Write("appsettings.json", """{"A":[1,2],"B":[1,2]}""");
        folder.Write("appsettings.Production.json", """{"A":[1],"B":[1]}""");

        Outcome one = Tool.Call(folder.Path, "--allow", "a", "--allow=Typo");
        Assert.Equal(1, one.ExitCode);
        Assert.DoesNotContain("ASC001: A", one.Output, StringComparison.Ordinal);
        Assert.Contains("ASC001: B", one.Output, StringComparison.Ordinal);
        Assert.Contains("--allow Typo was not needed", one.Output, StringComparison.Ordinal);
        Assert.Contains("1 warning (1 more allowed with --allow).", one.Output, StringComparison.Ordinal);

        Assert.Equal(0, Tool.Call(folder.Path, "--allow", "A", "--allow", "B").ExitCode);
    }

    [Fact]
    public void Files_can_be_named_and_an_option_like_name_works_after_two_dashes()
    {
        string first = folder.Write("one.json", Three);
        string second = folder.Write("two.json", One);
        string third = folder.Write("three.json", Three);
        Assert.Contains("Compared 2 environment files", Tool.Call(first, second, third).Output, StringComparison.Ordinal);
        Assert.Equal(2, Tool.Call(first).ExitCode);

        folder.Write("-odd.json", One);
        Outcome outcome = Tool.Start(folder.Path, "--strict", "--", "one.json", "-odd.json");
        Assert.Equal(1, outcome.ExitCode);
        Assert.StartsWith("-odd.json:1: warning ASC001", outcome.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_the_given_folder_is_read_unless_asked_for_more()
    {
        foreach (string place in new[] { "", "src/App/", "src/bin/", "obj/x/", "node_modules/a/", ".git/" })
        {
            folder.Write(place + "appsettings.json", Three);
            folder.Write(place + "appsettings.Production.json", One);
        }

        folder.Write("src/NoBase/appsettings.Production.json", One);
        folder.Write("appsettings..json", One);
        folder.Write("appsettings-other.json", One);
        folder.Write("appsettings.Production.json.bak", One);

        Assert.Contains("Compared 1 environment file with appsettings.json: 1 warning.", Tool.Start(folder.Path).Output, StringComparison.Ordinal);

        string all = Tool.Start(folder.Path, "--recursive").Output;
        Assert.Contains("src/App/appsettings.Production.json:1: warning ASC001", all, StringComparison.Ordinal);
        Assert.Contains("Compared 2 environment files with 2 base files: 2 warnings.", all, StringComparison.Ordinal);
    }

    [Fact]
    public void Explain_lists_every_key_of_the_environment_file()
    {
        folder.Write("appsettings.json", "{\"A\":1,\n\"B\":1,\n\"L\":[1,\n2],\"Untouched\":1}");
        folder.Write("appsettings.Production.json", "{\"C\":1,\"B\":1,\"A\":2,\n\"L\":[1]}");

        Assert.StartsWith(
            """
            appsettings.Production.json over appsettings.json
              replaced   A  (appsettings.Production.json:1, over appsettings.json:1)
              same       B  (appsettings.Production.json:1, over appsettings.json:2)
              new        C  (appsettings.Production.json:1)
              same       L:0  (appsettings.Production.json:2, over appsettings.json:3)
              left over  L:1  (appsettings.json:4)


            """.ReplaceLineEndings("\n"),
            Tool.Start(folder.Path, "--explain").Output,
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_cannot_pretend_to_be_a_line_of_the_output()
    {
        folder.Write("appsettings.json", """{"L\n::error::x\u001b[31m‮":[1,2]}""");
        folder.Write("appsettings.Production.json", """{"L\n::error::x\u001b[31m‮":[1]}""");

        string output = Tool.Call(folder.Path).Output;
        Assert.Contains(@"ASC001: L\u000A::error::x\u001B[31m\u" + "202E", output, StringComparison.Ordinal);
        Assert.DoesNotContain('\u001b', output);
        Assert.Contains("--allow <key>", output, StringComparison.Ordinal);
    }

    [Fact]
    public void The_output_is_the_same_under_a_Turkish_system_language()
    {
        folder.Write("appsettings.json", """{"ITEMS":["a","b"],"Iı":[1,2]}""");
        folder.Write("appsettings.Production.json", """{"items":["x"],"iı":[1]}""");
        string[] arguments = [folder.Path, "--explain", "--allow", "İtems"];

        string expected = Tool.Call(arguments).Output;
        Assert.Equal(2, expected.Split("warning ASC001").Length - 1);

        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("tr-TR");
        try
        {
            Assert.Equal(expected, Tool.Call(arguments).Output);
        }
        finally
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = before;
        }
    }

    [Fact]
    public void Help_and_version_are_answers_and_not_errors()
    {
        Outcome help = Tool.Start(folder.Path, "--help");
        Assert.Equal((0, ""), (help.ExitCode, help.Errors));
        foreach (string option in new[] { "--recursive", "--allow", "--strict", "--explain", "--format", "--help", "--version" })
        {
            Assert.Contains(option, help.Output, StringComparison.Ordinal);
        }

        Assert.Equal((0, "1.0.0\n"), (Tool.Call("--version").ExitCode, Tool.Call("--version").Output));
    }

    private static string Compact(JsonElement element)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            element.WriteTo(writer);
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
}
