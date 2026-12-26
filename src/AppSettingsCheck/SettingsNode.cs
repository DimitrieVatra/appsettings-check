namespace AppSettingsCheck;

/// <summary>What a file says about a key itself, apart from the keys below it.</summary>
internal enum ValueKind
{
    /// <summary>The key only leads to other keys.</summary>
    None,

    /// <summary>A text, a number, true or false.</summary>
    Scalar,

    /// <summary>The word null. Up to .NET 9 the configuration held an empty text for it, since .NET 10 a null.</summary>
    Null,

    /// <summary>An empty section, { }. The configuration holds a null for it.</summary>
    EmptySection,

    /// <summary>An empty list, [ ]. Up to .NET 9 the configuration held a null for it, since .NET 10 an empty text.</summary>
    EmptyList,
}

/// <summary>
/// One part of a key, for example "Origins" in "Cors:Origins". .NET keeps a flat table of whole keys;
/// a tree of their parts holds the same facts, because every key can be split at its colons and joined again.
/// </summary>
internal sealed class SettingsNode(SettingsNode? parent, string segment, int line)
{
    // Most sections are small. A dictionary for each would cost more than it saves.
    private const int IndexFrom = 9;

    private List<SettingsNode>? children;
    private Dictionary<string, SettingsNode>? index;

    public SettingsNode? Parent { get; } = parent;

    public string Segment { get; } = segment;

    /// <summary>The line on which the file mentions this key for the first time.</summary>
    public int Line { get; } = line;

    public ValueKind Kind { get; private set; }

    /// <summary>The value as .NET 10 holds it. It is there to be compared, and must never be shown.</summary>
    public string? Value { get; private set; }

    public int ValueLine { get; private set; }

    /// <summary>The file writes this key as a list in square brackets.</summary>
    public bool IsList { get; private set; }

    public int ListLine { get; private set; }

    /// <summary>The key is an entry of a list in square brackets, and not a position written out as a name.</summary>
    public bool IsListEntry { get; set; }

    public IReadOnlyList<SettingsNode> Children => children ?? (IReadOnlyList<SettingsNode>)[];

    public bool HasChildren => children is not null;

    public bool HasValue => Kind != ValueKind.None;

    /// <summary>The whole key, in the spelling of the file.</summary>
    public string Key
    {
        get
        {
            var segments = new List<string>();
            for (SettingsNode node = this; node.Parent is not null; node = node.Parent)
            {
                segments.Add(node.Segment);
            }

            segments.Reverse();
            return string.Join(':', segments);
        }
    }

    public SettingsNode? Find(string childSegment)
    {
        if (index is not null)
        {
            return index.GetValueOrDefault(childSegment);
        }

        foreach (SettingsNode child in Children)
        {
            if (string.Equals(child.Segment, childSegment, StringComparison.OrdinalIgnoreCase))
            {
                return child;
            }
        }

        return null;
    }

    public SettingsNode FindOrAdd(string childSegment, int childLine)
    {
        if (Find(childSegment) is { } known)
        {
            return known;
        }

        var added = new SettingsNode(this, childSegment, childLine);
        children ??= [];
        children.Add(added);

        if (index is not null)
        {
            index.Add(childSegment, added);
        }
        else if (children.Count >= IndexFrom)
        {
            index = children.ToDictionary(child => child.Segment, StringComparer.OrdinalIgnoreCase);
        }

        return added;
    }

    /// <summary>Follows a name from the file. .NET treats a colon inside a name like a step into a section.</summary>
    public SettingsNode Descend(string name, int nameLine)
    {
        SettingsNode node = this;
        foreach (string part in name.Split(':'))
        {
            node = node.FindOrAdd(part, nameLine);
        }

        return node;
    }

    public void SetValue(ValueKind kind, string? value, int valueLine)
    {
        Kind = kind;
        Value = value;
        ValueLine = valueLine;
    }

    public void MarkAsList(int listLine)
    {
        IsList = true;
        ListLine = listLine;
    }
}
