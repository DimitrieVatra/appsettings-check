using System.Text;
using Xunit;

namespace AppSettingsCheck.Tests;

/// <summary>One file at a time: what the library accepts, refuses and makes of it.</summary>
public class ReadingTests
{
    // '#' stands for a backslash, to keep the escapes readable.
    [Theory]
    [InlineData("{}")]
    [InlineData("")]
    [InlineData("  \n ")]
    [InlineData("// only a comment")]
    [InlineData("[]")]
    [InlineData("[1")]
    [InlineData("null")]
    [InlineData("1")]
    [InlineData("{} {}")]
    [InlineData("{} // end")]
    [InlineData("""{"a"/* here */:1}""")]
    [InlineData("""{"a":/* here */1}""")]
    [InlineData("""{"a":1/* here */,"b":[2/* here */]}""")]
    [InlineData("""{"a":1/ here}""")]
    [InlineData("""{"a":1 /* open }""")]
    [InlineData("{,}")]
    [InlineData("""{"a":1,,"b":2}""")]
    [InlineData("""{"a":1,}""")]
    [InlineData("""{"a":[1,],}""")]
    [InlineData("""{'a':1}""")]
    [InlineData("""{"a":01}""")]
    [InlineData("""{"a":NaN}""")]
    [InlineData("""{"a":1.0,"b":-0,"c":1E5,"d":12345678901234567890123}""")]
    [InlineData("""{"a":true,"b":false,"c":null,"d":"","e":{},"f":[]}""")]
    [InlineData("""{"a":"#n#t#u00e9#"","b#n":1}""")]
    [InlineData("""{"a":"#uD83D#uDE00","#uD83D#uDE00":1}""")]
    [InlineData("""{"a":"#uD800"}""")]
    [InlineData("""{"a":"#uDC00x"}""")]
    [InlineData("""{"#uD800#u0041":1}""")]
    [InlineData("""{"a":1,"a":1}""")]
    [InlineData("""{"a":1,"A":2}""")]
    [InlineData("""{"a":1,"a":[]}""")]
    [InlineData("""{"a":1,"a":{}}""")]
    [InlineData("""{"a":[],"a":1}""")]
    [InlineData("""{"a":null,"a":1}""")]
    [InlineData("""{"a":[],"a":[]}""")]
    [InlineData("""{"a":[1],"a":[]}""")]
    [InlineData("""{"a":[],"a":[1]}""")]
    [InlineData("""{"a":[1,2],"a":[3]}""")]
    [InlineData("""{"a":1,"a":{"b":2}}""")]
    [InlineData("""{"a:0":1,"a":[2]}""")]
    [InlineData("""{"a":[2],"a:1":1}""")]
    [InlineData("""{"a:b":{"c:d":1},"a":{"b:c":{"e":2}}}""")]
    [InlineData("""{"":1,":":2,"a:":3,":a":4,"a":{"":{"":5}}}""")]
    [InlineData("""{"a":[[1,2],[[],{}],[{"b":[3]}]]}""")]
    public void It_agrees_with_the_library(string content)
    {
        content = content.Replace('#', '\\');
        AssertSameAsLibrary(Encoding.UTF8.GetBytes(content));
    }

    [Theory]
    [InlineData(63, true)]
    [InlineData(64, true)]
    [InlineData(65, false)]
    [InlineData(100_000, false)]
    public void The_depth_limit_is_the_one_of_the_library(int depth, bool isAccepted)
    {
        string objects = string.Concat(Enumerable.Repeat("{\"a\":", depth - 1)) + "{}" + new string('}', depth - 1);
        string lists = "{\"a\":" + new string('[', depth - 1) + new string(']', depth - 1) + "}";
        foreach (string content in new[] { objects, lists })
        {
            Assert.Equal(isAccepted, Subject.Read(content).IsLoadable);
            AssertSameAsLibrary(Encoding.UTF8.GetBytes(content));
        }
    }

    [Fact]
    public void A_name_with_very_many_colons_does_no_harm()
    {
        string content = "{\"" + string.Join(':', Enumerable.Repeat("a", 100_000)) + "\":1}";
        AssertSameAsLibrary(Encoding.UTF8.GetBytes(content));

        SettingsFile file = Subject.Read(content);
        (IReadOnlyList<Finding> findings, IReadOnlySet<SettingsNode> leftOver) = OverlayInspector.Inspect(file, file);
        Assert.Empty(findings);
        Assert.Equal(KeyState.Same, Assert.Single(Overlay.Merge(file.Root, file.Root, leftOver)).State);
    }

    [Fact]
    public void Broken_bytes_and_marks_are_treated_as_the_library_does()
    {
        byte[] invalidUtf8 = [.. "{\"a\":\""u8, 0xFF, 0xC3, .. "\"}"u8];
        byte[] twoMarks = [0xEF, 0xBB, 0xBF, 0xEF, 0xBB, 0xBF, .. "{}"u8];
        byte[] utf16WithoutMark = Encoding.Unicode.GetBytes("{\"a\":1}");
        byte[] halfOfUtf16 = [0xFF, 0xFE, .. Encoding.Unicode.GetBytes("{\"a\":1}"), 0x20];
        foreach (byte[] content in new[] { invalidUtf8, twoMarks, utf16WithoutMark, halfOfUtf16 })
        {
            AssertSameAsLibrary(content);
        }
    }

    [Theory]
    [InlineData("{\n\"a\": 1\n\"b\": 2\n}", 3)]
    [InlineData("{\r\n\"a\": 1\r\n\"b\": 2\r\n}", 3)]
    [InlineData("{\r\"a\": 1\r\"b\": 2\r}", 3)]
    [InlineData("{\n\"a\": \"ü\", x\n}", 2)]
    [InlineData("{\n\"a\": 1\n", 3)]
    [InlineData("", 1)]
    public void A_broken_file_is_reported_with_the_line_of_an_editor(string content, int line)
    {
        SettingsProblem problem = Assert.Single(Subject.Read(content).Problems);
        Assert.Equal((FindingCodes.NotReadable, line), (problem.Code, problem.Line));
    }

    [Fact]
    public void Every_repeated_key_is_named_and_a_repeated_list_only_once()
    {
        SettingsFile file = Subject.Read("""
            {
              "One": 1,
              "List": [{ "A": 1 }, 2, 3],
              "one": 2,
              "List": [{ "A": 1 }, 5, 6, 7],
              "ONE": 3
            }
            """);

        Assert.Equal(
            [("One", 4), ("List", 5), ("One", 6)],
            file.Problems.Select(problem => (problem.Key!, problem.Line!.Value)));
        Assert.Contains("on line 3 and again on line 5", file.Problems[1].Sentence, StringComparison.Ordinal);
    }

    private static void AssertSameAsLibrary(byte[] content)
    {
        SettingsFile file = Subject.Read(content);
        if (Judge.Load(content) is { } expected)
        {
            Assert.Empty(file.Problems);
            Assert.Equal(expected.Table, Subject.TableOf(file));
        }
        else
        {
            Assert.NotEmpty(file.Problems);
        }
    }
}
