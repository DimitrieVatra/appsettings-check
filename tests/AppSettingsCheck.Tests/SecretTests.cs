using Xunit;

namespace AppSettingsCheck.Tests;

/// <summary>The tool never prints a value. These tests plant one everywhere and look for it in all output.</summary>
public sealed class SecretTests : IDisposable
{
    private const string Secret = "Zq7Wk9Xv";

    private static readonly string[][] AllOutputs =
        [["--explain", "--strict"], ["--explain", "--strict", "--format", "json"]];

    private readonly TemporaryFolder folder = new();

    public void Dispose() => folder.Dispose();

    [Theory]
    [InlineData("""{"P":"@"}""", """{"P":"x@"}""")]
    [InlineData("""{"P":"@"}""", """{"P":"@"}""")]
    [InlineData("""{"P":["@","@1","@2"]}""", """{"P":["@3"]}""")]
    [InlineData("""{"P":["@"]}""", """{"P":null}""")]
    [InlineData("""{"P":"@"}""", """{"P":{"A":"@"}}""")]
    [InlineData("""{"P":{"A":"@"}}""", """{"P":"@"}""")]
    [InlineData("""{"P":[{"N":"@","M":"@"}]}""", """{"P":[{"N":"@1"}]}""")]
    [InlineData("""{"P":"@","p":"@"}""", """{"P":["@"],"P":["@"]}""")]
    [InlineData("""{} // @""", """{ /* @ */ "P": "@" }""")]
    public void Not_from_a_file_that_can_be_read(string baseContent, string environment) =>
        AssertHidden(Plant(baseContent), Plant(environment));

    [Theory]
    [InlineData("@")]
    [InlineData("\"@\"")]
    [InlineData("[\"@\"]")]
    [InlineData("{\"P\":@}")]
    [InlineData("{\"P\":\"@}")]
    [InlineData("{\"P\":\"@\"@}")]
    [InlineData("{\"P\":\"\\@\"}")]
    [InlineData("{\"P\":\"@\n@\"}")]
    [InlineData("{\"P\":\"@\\uD800\"}")]
    [InlineData("{\"@\\uD800\":1}")]
    [InlineData("{\"P\":'@'}")]
    [InlineData("{\"P\" \"@\"}")]
    [InlineData("{\"P\":1 \"@\"}")]
    [InlineData("{\"P\":1,\"@\"}")]
    [InlineData("{\"P\":1} @")]
    [InlineData("{\"P\":1/@/}")]
    public void Not_from_the_place_where_a_file_is_broken(string broken)
    {
        Assert.Null(Judge.Load(Plant(broken)));
        AssertHidden(Plant(broken), "{}");
        AssertHidden("{}", Plant(broken));
    }

    [Fact]
    public void Not_when_a_file_is_damaged_at_any_place()
    {
        string content = Plant("""
            {
              "A": "@", "Main": "Server=x;Password=@;", // @
              "B": ["@", { "C": "@" }],
              "D": -12.5
            }
            """);

        const string intact = """{"A":[1,2],"B":[1,2,3]}""";
        var baseFile = new FileToRead("base", "appsettings.json");
        var environmentFile = new FileToRead("environment", "appsettings.Production.json");
        for (int position = 0; position <= content.Length; position++)
        {
            AssertDamaged(content[..position]);
            if (position < content.Length)
            {
                AssertDamaged(content.Remove(position, 1));
            }

            foreach (string extra in new[] { "\"", "\\", "x", "{", "]", ",", "\n", "\0" })
            {
                AssertDamaged(content.Insert(position, extra));
            }
        }

        void AssertDamaged(string damaged)
        {
            // In memory, because there are more than a thousand variants.
            CheckResult result = Checker.Check(
                [new SettingsGroup(baseFile, [environmentFile])],
                allowedKeys: [],
                explain: true,
                file => Subject.Read(file == baseFile ? intact : damaged, file.ShownPath));
            AssertHidden(new Outcome(0, TextReport.Write(result, isStrict: true), JsonReport.Write(result, isStrict: true)));
        }
    }

    [Fact]
    public void Not_by_the_started_command()
    {
        folder.Write("appsettings.json", Plant("""{"P":["@","@"],"@":{"A":1}}""").Replace($"\"{Secret}\":", "\"Q\":", StringComparison.Ordinal));
        folder.Write("appsettings.A.json", Plant("""{"P":["@"],"Q":"@"}"""));
        folder.Write("appsettings.B.json", Plant("""{"P":"@"@"}"""));
        foreach (string[] arguments in AllOutputs)
        {
            Outcome outcome = Tool.Start(folder.Path, arguments);
            Assert.Equal(1, outcome.ExitCode);
            AssertHidden(outcome);
        }
    }

    private static string Plant(string content) => content.Replace("@", Secret, StringComparison.Ordinal);

    private void AssertHidden(string baseContent, string environment)
    {
        string baseFile = folder.Write("appsettings.json", baseContent);
        string environmentFile = folder.Write("appsettings.Production.json", environment);
        foreach (string[] arguments in AllOutputs)
        {
            Outcome outcome = Tool.Call([baseFile, environmentFile, .. arguments]);
            Assert.NotEqual(2, outcome.ExitCode);
            AssertHidden(outcome);
        }
    }

    /// <summary>Not the secret, and not a piece of it either.</summary>
    private static void AssertHidden(Outcome outcome)
    {
        for (int start = 0; start + 3 <= Secret.Length; start++)
        {
            Assert.DoesNotContain(Secret.Substring(start, 3), outcome.All, StringComparison.OrdinalIgnoreCase);
        }
    }
}
