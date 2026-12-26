namespace AppSettingsCheck;

/// <summary>What became of a key when the environment file was laid over the base file.</summary>
internal enum KeyState
{
    /// <summary>Only the environment file sets it.</summary>
    New,

    /// <summary>Both files set it, to different values. The environment file wins.</summary>
    Replaced,

    /// <summary>Both files set it to the same value.</summary>
    Same,

    /// <summary>Only the base file sets it, at a place where the environment file writes something else.</summary>
    LeftOver,

    /// <summary>Only the base file sets it, and the environment file does not touch the place.</summary>
    BaseOnly,
}

/// <summary>One key of the merged configuration. A line is null when that file does not set the key.</summary>
internal sealed record MergedKey(string Key, KeyState State, int? EnvironmentLine, int? BaseLine);

/// <summary>
/// Merges two files as .NET does. There is one rule: for every whole key the last file that sets it wins.
/// A list has no meaning of its own; its entries are keys that end in 0, 1, 2 and so on.
/// </summary>
internal static class Overlay
{
    /// <param name="baseRoot">The base file.</param>
    /// <param name="environmentRoot">The environment file.</param>
    /// <param name="leftOver">Places of the base file whose keys count as left over.</param>
    /// <returns>Every key that has a value in the merged configuration, in the order of .NET.</returns>
    public static IEnumerable<MergedKey> Merge(
        SettingsNode baseRoot, SettingsNode environmentRoot, IReadOnlySet<SettingsNode> leftOver)
    {
        // A stack of our own: a name with thousands of colons makes a tree that is deeper than the JSON.
        var open = new Stack<Place>();
        open.Push(new Place(baseRoot, environmentRoot, IsLeftOver: false));

        while (open.TryPop(out Place place))
        {
            (SettingsNode? inBase, SettingsNode? inEnvironment, bool isLeftOver) = place;
            isLeftOver |= inBase is not null && leftOver.Contains(inBase);

            bool baseSets = inBase is { HasValue: true };
            if (inEnvironment is { HasValue: true })
            {
                KeyState state = !baseSets ? KeyState.New
                    : string.Equals(inBase!.Value, inEnvironment.Value, StringComparison.Ordinal) ? KeyState.Same
                    : KeyState.Replaced;
                yield return new MergedKey(
                    inEnvironment.Key, state, inEnvironment.ValueLine, baseSets ? inBase!.ValueLine : null);
            }
            else if (baseSets)
            {
                yield return new MergedKey(
                    inBase!.Key, isLeftOver ? KeyState.LeftOver : KeyState.BaseOnly, null, inBase.ValueLine);
            }

            foreach (Place child in ChildrenInReverse(inBase, inEnvironment, isLeftOver))
            {
                open.Push(child);
            }
        }
    }

    private static List<Place> ChildrenInReverse(SettingsNode? inBase, SettingsNode? inEnvironment, bool isLeftOver)
    {
        var places = new List<Place>();
        foreach (SettingsNode child in inEnvironment?.Children ?? [])
        {
            places.Add(new Place(inBase?.Find(child.Segment), child, isLeftOver));
        }

        foreach (SettingsNode child in inBase?.Children ?? [])
        {
            if (inEnvironment?.Find(child.Segment) is null)
            {
                places.Add(new Place(child, null, isLeftOver));
            }
        }

        places.Sort((x, y) => KeyOrder.Instance.Compare(y.Segment, x.Segment));
        return places;
    }

    /// <summary>The same key in both files; one of the two may be missing.</summary>
    private readonly record struct Place(SettingsNode? Base, SettingsNode? Environment, bool IsLeftOver)
    {
        public string Segment => (Environment ?? Base)!.Segment;
    }
}
