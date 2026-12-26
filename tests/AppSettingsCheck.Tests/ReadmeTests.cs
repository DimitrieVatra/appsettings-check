using System.Globalization;
using System.Text.RegularExpressions;
using Xunit;

namespace AppSettingsCheck.Tests;

/// <summary>The README shows real output, real findings and a real number.</summary>
public partial class ReadmeTests
{
    private static readonly string Readme = ReadText("README.md");

    [Fact]
    public void The_first_example_shows_what_the_tool_prints()
    {
        Outcome outcome = Tool.Start(Path.Join(Tool.RepositoryRoot, "samples", "headline"));
        Assert.Equal(1, outcome.ExitCode);
        Assert.Contains("```\n" + outcome.Output + "```\n", Readme, StringComparison.Ordinal);
        foreach (string name in new[] { "appsettings.json", "appsettings.Production.json" })
        {
            string list = ReadText("samples/headline/" + name).Split('\n')[1].Trim();
            Assert.Matches($"(?m)^{Regex.Escape(name)}: +{Regex.Escape(list)}$", Readme);
        }
    }

    [Fact]
    public void The_examples_of_the_findings_give_these_findings()
    {
        Match[] rows = ExampleRow().Matches(Readme).ToArray();
        Assert.Equal(["ASC001", "ASC002", "ASC003", "ASC004", "ASC005"], rows.Select(row => row.Groups["code"].Value));
        foreach (Match row in rows)
        {
            using var folder = new TemporaryFolder();
            folder.Write("appsettings.json", row.Groups["base"].Value);
            folder.Write("appsettings.Production.json", row.Groups["environment"].Value);
            string output = Tool.Call(folder.Path).Output;
            Assert.Contains($"{row.Groups["level"].Value} {row.Groups["code"].Value}", output, StringComparison.Ordinal);
            Assert.EndsWith($": 1 {row.Groups["level"].Value}.\n", output, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_number_of_generated_pairs_is_the_tested_one() =>
        Assert.Contains(
            GeneratedPairsTests.MergedPairs.ToString("N0", CultureInfo.InvariantCulture) + " pairs", Readme, StringComparison.Ordinal);

    [Fact]
    public void Every_option_of_the_help_is_explained()
    {
        foreach (Match option in Option().Matches(CommandLine.Help))
        {
            Assert.Contains(option.Value, Readme, StringComparison.Ordinal);
        }
    }

    private static string ReadText(string relativePath) =>
        File.ReadAllText(Path.Join(Tool.RepositoryRoot, relativePath)).ReplaceLineEndings("\n");

    [GeneratedRegex(@"^\| (?<code>ASC\d+) \| (?<level>\w+) \| `(?<base>[^`]+)` \| `(?<environment>[^`]+)` \|", RegexOptions.Multiline | RegexOptions.ExplicitCapture)]
    private static partial Regex ExampleRow();

    [GeneratedRegex("--[a-z]+")]
    private static partial Regex Option();
}
