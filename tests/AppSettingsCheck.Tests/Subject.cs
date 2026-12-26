using System.Text;

namespace AppSettingsCheck.Tests;

/// <summary>Short ways to use the code under test without files.</summary>
internal static class Subject
{
    public const string BaseName = "appsettings.json";
    public const string EnvironmentName = "appsettings.Production.json";

    public static SettingsFile Read(string content, string name = BaseName) => Read(Encoding.UTF8.GetBytes(content), name);

    public static SettingsFile Read(byte[] content, string name = BaseName)
    {
        using var stream = new MemoryStream(content);
        return SettingsFileReader.Read(stream, name);
    }

    /// <summary>The findings for two files that can be loaded. The judge has to agree that they can.</summary>
    public static IReadOnlyList<Finding> Inspect(string baseContent, string environmentContent)
    {
        Xunit.Assert.NotNull(Judge.Load(baseContent));
        Xunit.Assert.NotNull(Judge.Load(environmentContent));
        SettingsFile baseFile = Read(baseContent);
        SettingsFile environmentFile = Read(environmentContent, EnvironmentName);
        Xunit.Assert.Empty(baseFile.Problems);
        Xunit.Assert.Empty(environmentFile.Problems);
        return OverlayInspector.Inspect(baseFile, environmentFile).Findings;
    }

    /// <summary>"ASC001 Origins: Origins:1 Origins:2", one text for each finding.</summary>
    public static string[] Summarize(string baseContent, string environmentContent) =>
        [.. Inspect(baseContent, environmentContent).Select(finding =>
            $"{finding.Code} {finding.Key}: {string.Join(' ', finding.LeftOver.Select(place => place.Key))}")];

    /// <summary>Every key of a file with its value, for comparison with the judge.</summary>
    public static Dictionary<string, string?> TableOf(SettingsFile file)
    {
        var table = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var open = new Stack<SettingsNode>([file.Root]);
        while (open.TryPop(out SettingsNode? node))
        {
            if (node.HasValue)
            {
                table.Add(node.Key, node.Value);
            }

            foreach (SettingsNode child in node.Children)
            {
                open.Push(child);
            }
        }

        return table;
    }
}

/// <summary>A folder that is gone after the test. Its name has a space and letters outside ASCII on purpose.</summary>
internal sealed class TemporaryFolder : IDisposable
{
    public TemporaryFolder()
    {
        Path = System.IO.Path.Join(System.IO.Path.GetTempPath(), "appsettings check äß中 " + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Write(string relativePath, string content) => Write(relativePath, Encoding.UTF8.GetBytes(content));

    public string Write(string relativePath, byte[] content)
    {
        string path = System.IO.Path.Join(Path, relativePath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
