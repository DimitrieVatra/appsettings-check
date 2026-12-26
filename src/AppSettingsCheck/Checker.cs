namespace AppSettingsCheck;

/// <summary>One environment file laid over one base file.</summary>
/// <param name="BasePath">The base file.</param>
/// <param name="EnvironmentPath">The environment file.</param>
/// <param name="IsCompared">False when one of the two cannot be loaded.</param>
/// <param name="Keys">The keys for --explain, or null when they were not asked for.</param>
internal sealed record Comparison(
    string BasePath, string EnvironmentPath, bool IsCompared, IReadOnlyList<MergedKey>? Keys);

/// <summary>Everything the reports need. There is no value of a file in it.</summary>
internal sealed record CheckResult(
    IReadOnlyList<string> BasePaths,
    IReadOnlyList<Comparison> Comparisons,
    IReadOnlyList<Finding> Findings,
    int AllowedCount,
    IReadOnlyList<string> UnusedAllows)
{
    public int Count(FindingLevel level) => Findings.Count(finding => finding.Level == level);

    public bool HasFindings(bool strict) =>
        Findings.Any(finding => strict || finding.Level != FindingLevel.Note);
}

/// <summary>Reads the files, compares them and collects the findings.</summary>
internal static class Checker
{
    public static CheckResult Check(IReadOnlyList<SettingsGroup> groups, IReadOnlyList<string> allowedKeys, bool explain) =>
        Check(groups, allowedKeys, explain, file => SettingsFileReader.Read(file.Path, file.ShownPath));

    /// <summary>The same with another source of files, so that a test can go without a disk.</summary>
    internal static CheckResult Check(
        IReadOnlyList<SettingsGroup> groups, IReadOnlyList<string> allowedKeys, bool explain, Func<FileToRead, SettingsFile> read)
    {
        var allowList = new AllowList(allowedKeys);
        var comparisons = new List<Comparison>();
        var findings = new List<Finding>();
        int allowedCount = 0;

        foreach (SettingsGroup group in groups)
        {
            SettingsFile baseFile = read(group.Base);
            findings.AddRange(DescribeProblems(baseFile));

            foreach (FileToRead environment in group.Environments)
            {
                SettingsFile environmentFile = read(environment);
                findings.AddRange(DescribeProblems(environmentFile));

                if (!baseFile.IsLoadable || !environmentFile.IsLoadable)
                {
                    comparisons.Add(new Comparison(baseFile.Path, environmentFile.Path, IsCompared: false, explain ? [] : null));
                    continue;
                }

                (IReadOnlyList<Finding> found, IReadOnlySet<SettingsNode> leftOver) =
                    OverlayInspector.Inspect(baseFile, environmentFile);
                foreach (Finding finding in found)
                {
                    if (allowList.Covers(finding))
                    {
                        allowedCount++;
                    }
                    else
                    {
                        findings.Add(finding);
                    }
                }

                comparisons.Add(new Comparison(
                    baseFile.Path,
                    environmentFile.Path,
                    IsCompared: true,
                    explain ? [.. Overlay.Merge(baseFile.Root, environmentFile.Root, leftOver).Where(key => key.State != KeyState.BaseOnly)] : null));
            }
        }

        return new CheckResult(
            [.. groups.Select(group => group.Base.ShownPath)], comparisons, findings, allowedCount, allowList.Unused);
    }

    private static IEnumerable<Finding> DescribeProblems(SettingsFile file) =>
        file.Problems.Select(problem => new Finding(
            problem.Code, FindingLevel.Error, file.Path, problem.Line, problem.Key, problem.Sentence, []));
}
