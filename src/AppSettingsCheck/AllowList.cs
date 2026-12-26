namespace AppSettingsCheck;

/// <summary>
/// The keys given with --allow. One covers the key itself and everything below it, compared without case.
/// It covers warnings and notes only: a file that .NET refuses to load cannot be meant that way.
/// </summary>
internal sealed class AllowList(IReadOnlyList<string> keys)
{
    private readonly HashSet<string> used = [];

    /// <summary>The keys that covered nothing, in the order they were given. Most often they are misspelt or outdated.</summary>
    public IReadOnlyList<string> Unused => [.. keys.Where(key => !used.Contains(key)).Distinct()];

    public bool Covers(Finding finding)
    {
        if (finding.Level == FindingLevel.Error || finding.Key is null)
        {
            return false;
        }

        bool isCovered = false;
        foreach (string key in keys)
        {
            if (string.Equals(finding.Key, key, StringComparison.OrdinalIgnoreCase)
                || finding.Key.StartsWith(key + ":", StringComparison.OrdinalIgnoreCase))
            {
                used.Add(key);
                isCovered = true;
            }
        }

        return isCovered;
    }
}
