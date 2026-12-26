using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace AppSettingsCheck.Tests;

/// <summary>
/// Many pairs of generated files, each read and merged by the library and by this tool. The seed is fixed,
/// so a failure comes back. The number is quoted in the README, and a test there compares the two.
/// </summary>
public class GeneratedPairsTests(ITestOutputHelper output)
{
    internal const int MergedPairs = 50_000;
    private const int Seed = 20261226;

    [Fact(DisplayName = "50,000 generated pairs are merged exactly as by Microsoft.Extensions.Configuration")]
    public void Generated_pairs_are_merged_as_by_the_library()
    {
        var generator = new PairGenerator(Seed);
        int merged = 0;
        int refused = 0;
        int leftOverLists = 0;
        int valueAndSection = 0;

        while (merged < MergedPairs)
        {
            byte[] baseContent = generator.NextFile();
            byte[] environmentContent = generator.NextFile();
            Judge.OpenProvider? baseTruth = Judge.Load(baseContent);
            Judge.OpenProvider? environmentTruth = Judge.Load(environmentContent);
            SettingsFile baseFile = Subject.Read(baseContent);
            SettingsFile environmentFile = Subject.Read(environmentContent);

            Check(baseTruth is not null == baseFile.IsLoadable, baseContent, environmentContent, "the base file is refused by one of the two");
            Check(environmentTruth is not null == environmentFile.IsLoadable, baseContent, environmentContent, "the environment file is refused by one of the two");
            if (baseTruth is null || environmentTruth is null)
            {
                refused++;
                continue;
            }

            merged++;
            using ConfigurationRoot truth = Judge.Merge(baseTruth, environmentTruth);
            (IReadOnlyList<Finding> findings, IReadOnlySet<SettingsNode> leftOver) = OverlayInspector.Inspect(baseFile, environmentFile);

            CheckMerge(truth, baseFile, environmentFile, leftOver, baseContent, environmentContent);
            leftOverLists += CheckLists(truth, environmentTruth, findings, baseContent, environmentContent);
            valueAndSection += CheckValuesAndSections(baseTruth, environmentTruth, findings, baseContent, environmentContent);
        }

        output.WriteLine($"{merged} pairs merged, {refused} more pairs refused by both.");
        output.WriteLine($"{leftOverLists} lists with left over entries, {valueAndSection} keys that are a value and a section.");

        // A generator that never reaches the interesting cases would prove nothing.
        Assert.True(leftOverLists > 1000 && valueAndSection > 1000 && refused > 1000);
    }

    /// <summary>The set of keys, the file each value comes from, and the value itself.</summary>
    private static void CheckMerge(
        ConfigurationRoot truth, SettingsFile baseFile, SettingsFile environmentFile, IReadOnlySet<SettingsNode> leftOver,
        byte[] baseContent, byte[] environmentContent)
    {
        IConfigurationProvider[] providers = [.. truth.Providers];
        var tables = new[] { Subject.TableOf(baseFile), Subject.TableOf(environmentFile) };
        var expectedKeys = providers
            .SelectMany(provider => ((Judge.OpenProvider)provider).Table.Keys)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        MergedKey[] actual = [.. Overlay.Merge(baseFile.Root, environmentFile.Root, leftOver)];

        Check(actual.Length == expectedKeys.Count && expectedKeys.SetEquals(actual.Select(key => key.Key)), baseContent, environmentContent, "the keys differ");
        foreach (MergedKey key in actual)
        {
            int expectedSource = providers[1].TryGet(key.Key, out _) ? 1 : 0;
            int actualSource = key.State is KeyState.New or KeyState.Replaced or KeyState.Same ? 1 : 0;
            Check(expectedSource == actualSource, baseContent, environmentContent, "the value comes from the other file: " + key.Key);
            Check(truth[key.Key] == tables[actualSource][key.Key], baseContent, environmentContent, "the value differs: " + key.Key);

            bool isInBase = providers[0].TryGet(key.Key, out string? before);
            Check(key.State != KeyState.New || !isInBase, baseContent, environmentContent, "not new: " + key.Key);
            Check(key.State != KeyState.Same || (isInBase && before == truth[key.Key]), baseContent, environmentContent, "not the same: " + key.Key);
            Check(key.State != KeyState.Replaced || (isInBase && before != truth[key.Key]), baseContent, environmentContent, "not replaced: " + key.Key);
        }
    }

    /// <summary>For each list in the environment file: the children the library sees in the end, without the file's own.</summary>
    private static int CheckLists(
        ConfigurationRoot truth, Judge.OpenProvider environmentTruth, IReadOnlyList<Finding> findings,
        byte[] baseContent, byte[] environmentContent)
    {
        using ConfigurationRoot environmentOnly = Judge.Merge(environmentTruth);
        var expected = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var lists = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var reader = new StreamReader(new MemoryStream(environmentContent));
        using var document = JsonDocument.Parse(
            reader.ReadToEnd(), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        CollectLists(document.RootElement, null, lists);

        foreach (string list in lists)
        {
            var own = environmentOnly.GetSection(list).GetChildren().Select(child => child.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            string[] rest = [.. truth.GetSection(list).GetChildren().Select(child => child.Key).Where(key => !own.Contains(key))];
            if (rest.Length > 0)
            {
                expected.Add(list, Normalize(rest.Select(key => list + ":" + key)));
            }
        }

        var actual = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Finding finding in findings.Where(finding => finding.Code == FindingCodes.LeftOverEntries && lists.Contains(finding.Key!)))
        {
            actual.Add(finding.Key!, Normalize(finding.LeftOver.Select(place => place.Key)));
        }

        Check(
            expected.Count == actual.Count && expected.All(list => actual.TryGetValue(list.Key, out string? rest) && rest == list.Value),
            baseContent, environmentContent, "the left over entries differ");
        return expected.Count;
    }

    /// <summary>
    /// The same question asked of the library's tables. A null in the environment file is left out here,
    /// because the tables cannot tell it from an empty section; it has its own tests.
    /// </summary>
    private static int CheckValuesAndSections(
        Judge.OpenProvider baseTruth, Judge.OpenProvider environmentTruth, IReadOnlyList<Finding> findings,
        byte[] baseContent, byte[] environmentContent)
    {
        // The generator writes no empty texts, so an empty text in a table means an empty list.
        HashSet<string> baseSections = FindSections(baseTruth.Table.Keys);
        HashSet<string> environmentSections = FindSections(environmentTruth.Table.Keys);
        var expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, string? value) in environmentTruth.Table)
        {
            if (!string.IsNullOrEmpty(value) && !environmentSections.Contains(key) && baseSections.Contains(key)
                && (!baseTruth.Table.TryGetValue(key, out string? before) || string.IsNullOrEmpty(before)))
            {
                expected.Add(key);
            }
        }

        foreach ((string key, string? value) in baseTruth.Table)
        {
            if (!string.IsNullOrEmpty(value) && !baseSections.Contains(key) && environmentSections.Contains(key)
                && !environmentTruth.Table.ContainsKey(key))
            {
                expected.Add(key);
            }
        }

        var actual = findings
            .Where(finding => finding.Code == FindingCodes.ValueAndSection)
            .Select(finding => finding.Key!)
            .Where(key => !environmentTruth.Table.TryGetValue(key, out string? value) || value is not null);
        Check(expected.SetEquals(actual), baseContent, environmentContent, "the keys that are a value and a section differ");
        return expected.Count;
    }

    private static HashSet<string> FindSections(IEnumerable<string> keys)
    {
        var sections = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string key in keys)
        {
            for (int end = key.LastIndexOf(':'); end >= 0; end = end == 0 ? -1 : key.LastIndexOf(':', end - 1))
            {
                sections.Add(key[..end]);
            }
        }

        return sections;
    }

    private static void CollectLists(JsonElement element, string? path, HashSet<string> lists)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                CollectLists(property.Value, path is null ? property.Name : path + ":" + property.Name, lists);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            lists.Add(path!);
            int position = 0;
            foreach (JsonElement entry in element.EnumerateArray())
            {
                CollectLists(entry, path + ":" + position++, lists);
            }
        }
    }

    private static string Normalize(IEnumerable<string> keys) =>
        string.Join('|', keys.Select(key => key.ToUpperInvariant()).Order(StringComparer.Ordinal));

    private static void Check(bool isRight, byte[] baseContent, byte[] environmentContent, string what)
    {
        if (!isRight)
        {
            using var baseText = new StreamReader(new MemoryStream(baseContent));
            using var environmentText = new StreamReader(new MemoryStream(environmentContent));
            Assert.Fail($"{what}\nbase:\n{baseText.ReadToEnd()}\nenvironment:\n{environmentText.ReadToEnd()}");
        }
    }
}
