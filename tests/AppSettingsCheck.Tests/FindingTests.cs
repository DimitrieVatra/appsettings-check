using Xunit;

namespace AppSettingsCheck.Tests;

/// <summary>What is worth a word and what is not, beyond the ten hardest cases.</summary>
public class FindingTests
{
    [Theory]
    // A list that covers the base list says everything itself.
    [InlineData("""{"L":["a","b"]}""", """{"L":["x","y"]}""")]
    [InlineData("""{"L":["a","b"]}""", """{"L":["x","y","z"]}""")]
    [InlineData("""{"L":["a","b"]}""", """{"L":["x"],"L:1":"y"}""")]
    [InlineData("""{"L":[]}""", """{"L":[]}""")]
    [InlineData("""{"L":[]}""", """{"L":["x"]}""")]
    [InlineData("""{"L":"a"}""", """{"L":[]}""")]
    [InlineData("""{"L":[]}""", """{"L":"x"}""")]
    // Sections are merged by name everywhere, and nobody is surprised by that.
    [InlineData("""{"S":{"A":1,"B":2}}""", """{"S":{"A":3}}""")]
    [InlineData("""{"S":{"A":1}}""", """{"S":{}}""")]
    // An empty place in the base file is an invitation to fill it.
    [InlineData("""{"S":null}""", """{"S":{"A":1}}""")]
    [InlineData("""{"S":{}}""", """{"S":"x"}""")]
    // A named entry beside a list is added on purpose.
    [InlineData("""{"L":["a","b"]}""", """{"L":{"Extra":"x"}}""")]
    // Nothing of the base entry is left.
    [InlineData("""{"L":[{"N":1}]}""", """{"L":[{"N":2,"M":3}]}""")]
    [InlineData("""{"L":[{"N":1,"M":null,"O":{},"P":[]}]}""", """{"L":[{"N":2}]}""")]
    [InlineData("""{"L":[1]}""", """{"L":[{}]}""")]
    // The base file already has both forms.
    [InlineData("""{"S":"a","S:B":"b"}""", """{"S":"x"}""")]
    public void Nothing_is_reported(string baseContent, string environment) =>
        Assert.Empty(Subject.Inspect(baseContent, environment));

    [Theory]
    [InlineData("""{"L":{"Console":1,"File":2}}""", """{"L":["x"]}""", "ASC001 L: L:Console L:File")]
    [InlineData("""{"L:0":"a","L:1":"b"}""", """{"L":["x"]}""", "ASC001 L: L:1")]
    [InlineData("""{"L:0":"a","L:1":"b"}""", """{"L":null}""", "ASC001 L: L:0 L:1")]
    [InlineData("""{"L":["a","b"]}""", """{"L":{}}""", "ASC001 L: L:0 L:1")]
    [InlineData("""{"A":{"B":["a","b"]}}""", """{"A:B":["x"]}""", "ASC001 A:B: A:B:1")]
    [InlineData("""{"L":[["a","b"],["c"]]}""", """{"L":[["x"]]}""", "ASC001 L: L:1", "ASC001 L:0: L:0:1")]
    [InlineData("""{"L":["a"]}""", """{"L":[{"N":1}]}""", "ASC002 L:0: L:0")]
    [InlineData("""{"L":[{"N":1}]}""", """{"L":["x"]}""", "ASC002 L:0: L:0:N")]
    [InlineData("""{"L":[{"N":1}]}""", """{"L":[{}]}""", "ASC005 L:0: L:0:N")]
    [InlineData("""{"L":[{"N":1,"A":{"B":1,"C":2}}]}""", """{"L":[{"N":2,"A":{"B":3}}]}""", "ASC005 L:0: L:0:A:C")]
    // A list inside an entry is reported once, as a list.
    [InlineData("""{"L":[{"T":["a","b"]}]}""", """{"L":[{"T":["x"]}]}""", "ASC001 L:0:T: L:0:T:1")]
    [InlineData("""{"L":[{"B":1,"A":2,"T":["a","b"]}]}""", """{"L":[{"T":["x"]}]}""", "ASC005 L:0: L:0:A L:0:B", "ASC001 L:0:T: L:0:T:1")]
    public void It_is_reported(string baseContent, string environment, params string[] expected) =>
        Assert.Equal(expected, Subject.Summarize(baseContent, environment));

    [Fact]
    public void Findings_follow_the_lines_of_the_environment_file()
    {
        IReadOnlyList<Finding> findings = Subject.Inspect(
            """{"A":[1,2],"B":[1,2],"C":[1,2]}""",
            "{\n\"C\":[1],\n\"A\":[1],\n\"B\":\n[1]}");
        Assert.Equal([("C", 2), ("A", 3), ("B", 4)], findings.Select(finding => (finding.Key!, finding.Line!.Value)));
    }

    [Theory]
    [InlineData("L", true)]
    [InlineData("l", true)]
    [InlineData("A:L", false)]
    [InlineData("L:0", false)]
    [InlineData("Li", false)]
    public void Allow_compares_whole_keys_without_case(string allowed, bool isCovered) =>
        Assert.Equal(isCovered, new AllowList([allowed]).Covers(NewFinding(FindingLevel.Warning, "L")));

    [Fact]
    public void Allow_covers_what_lies_below_but_no_longer_name()
    {
        var allowList = new AllowList(["Serilog:WriteTo", "Other"]);
        Assert.True(allowList.Covers(NewFinding(FindingLevel.Note, "serilog:writeto:0")));
        Assert.False(allowList.Covers(NewFinding(FindingLevel.Note, "Serilog:WriteToo:0")));
        Assert.Equal(["Other"], allowList.Unused);
    }

    [Fact]
    public void Allow_does_not_cover_a_file_that_cannot_be_loaded() =>
        Assert.False(new AllowList(["L"]).Covers(NewFinding(FindingLevel.Error, "L")));

    [Fact]
    public void Keys_are_ordered_as_the_library_orders_them()
    {
        string[] keys = ["b", "10", "A:10", "2", "a:9", "a", "B:x", "-1", "01", "1", "É", "e"];
        Assert.Equal(
            keys.Order(Microsoft.Extensions.Configuration.ConfigurationKeyComparer.Instance),
            keys.Order(KeyOrder.Instance));
    }

    private static Finding NewFinding(FindingLevel level, string key) => new("ASC000", level, "file", 1, key, "text", []);
}
