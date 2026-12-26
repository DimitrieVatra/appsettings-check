using System.Globalization;

namespace AppSettingsCheck;

/// <summary>Finds the places where laying one file over the other keeps more than the environment file shows.</summary>
internal sealed class OverlayInspector
{
    private readonly SettingsFile baseFile;
    private readonly SettingsFile environmentFile;
    private readonly List<Finding> findings = [];
    private readonly HashSet<SettingsNode> leftOver = [];

    private OverlayInspector(SettingsFile baseFile, SettingsFile environmentFile)
    {
        this.baseFile = baseFile;
        this.environmentFile = environmentFile;
    }

    /// <returns>The findings in the order of the environment file, and the places of the base file that stay.</returns>
    public static (IReadOnlyList<Finding> Findings, IReadOnlySet<SettingsNode> LeftOver) Inspect(
        SettingsFile baseFile, SettingsFile environmentFile)
    {
        var inspector = new OverlayInspector(baseFile, environmentFile);
        inspector.VisitPlacesInBothFiles();
        return (
            [.. inspector.findings.OrderBy(finding => finding.Line).ThenBy(finding => finding.Key, KeyOrder.Instance)],
            inspector.leftOver);
    }

    private void VisitPlacesInBothFiles()
    {
        var open = new Stack<Place>();
        open.Push(new Place(baseFile.Root, environmentFile.Root));
        while (open.TryPop(out Place place))
        {
            Visit(place.Base, place.Environment);
            foreach (SettingsNode child in place.Environment.Children)
            {
                if (place.Base.Find(child.Segment) is { } sameInBase)
                {
                    open.Push(new Place(sameInBase, child));
                }
            }
        }
    }

    private void Visit(SettingsNode inBase, SettingsNode inEnvironment)
    {
        if (inBase.HasChildren && (inEnvironment.IsList || (IsPlainEmpty(inEnvironment) && LooksLikeList(inBase))))
        {
            VisitList(inBase, inEnvironment);
        }
        else if (IsPlainValue(inEnvironment) && inBase.HasChildren && inBase.Kind != ValueKind.Scalar)
        {
            Add(FindingCodes.ValueAndSection, FindingLevel.Warning, inEnvironment, inEnvironment.ValueLine, inBase.Children,
                $"A single value here, a {ShapeOf(inBase)} in the base file. .NET keeps both: this value for the key itself, and below it these keys of the base file:");
        }
        else if (inEnvironment is { HasChildren: true, HasValue: false } && inBase is { HasChildren: false, Kind: ValueKind.Scalar })
        {
            Add(FindingCodes.ValueAndSection, FindingLevel.Warning, inEnvironment, inEnvironment.Line, [inBase],
                $"A {ShapeOf(inEnvironment)} here, a single value in the base file. .NET keeps both: this {ShapeOf(inEnvironment)}, and for the key itself the value of the base file:");
        }

        if (inEnvironment.IsListEntry && !inEnvironment.IsList && inBase.HasChildren && IsSection(inEnvironment))
        {
            Add(FindingCodes.MixedEntry, FindingLevel.Note, inEnvironment, inEnvironment.Line, FindRestOfEntry(inBase, inEnvironment),
                "This list entry is put together from both files: .NET merges entries at the same position key by key. These keys of the base file stay in it:");
        }
    }

    private void VisitList(SettingsNode inBase, SettingsNode inEnvironment)
    {
        List<SettingsNode> rest = [.. inBase.Children.Where(entry => inEnvironment.Find(entry.Segment) is null)];
        string here = CountEntries(inEnvironment.Children.Count);
        string there = inBase.Children.Count.ToString(CultureInfo.InvariantCulture);
        string effect = inEnvironment.HasChildren
            ? "these entries of the base file stay:"
            : "nothing is cleared and all entries of the base file stay:";
        Add(FindingCodes.LeftOverEntries, FindingLevel.Warning, inEnvironment,
            inEnvironment.IsList ? inEnvironment.ListLine : inEnvironment.ValueLine, rest,
            $"{here} here, {there} in the base file. .NET merges lists by position, so {effect}");
    }

    private static string CountEntries(int count) => count switch
    {
        0 => "No entries",
        1 => "1 entry",
        _ => count.ToString(CultureInfo.InvariantCulture) + " entries",
    };

    /// <summary>
    /// The parts of a base entry that the environment entry does not set. Lists inside the entry are left out:
    /// they are places of their own and get their own finding.
    /// </summary>
    private static List<SettingsNode> FindRestOfEntry(SettingsNode baseEntry, SettingsNode environmentEntry)
    {
        var rest = new List<SettingsNode>();
        var open = new Stack<Place>();
        open.Push(new Place(baseEntry, environmentEntry));
        while (open.TryPop(out Place place))
        {
            if (place.Base.Kind == ValueKind.Scalar && !place.Environment.HasValue)
            {
                rest.Add(place.Base);
            }

            foreach (SettingsNode child in place.Base.Children)
            {
                if (place.Environment.Find(child.Segment) is not { } inEnvironment)
                {
                    if (HoldsValue(child))
                    {
                        rest.Add(child);
                    }
                }
                else if (child.HasChildren && !inEnvironment.IsList && IsSection(inEnvironment))
                {
                    open.Push(new Place(child, inEnvironment));
                }
            }
        }

        return rest;
    }

    /// <summary>A leftover null or empty section changes nothing in an entry and is not worth a word.</summary>
    private static bool HoldsValue(SettingsNode start)
    {
        var open = new Stack<SettingsNode>([start]);
        while (open.TryPop(out SettingsNode? node))
        {
            if (node.Kind == ValueKind.Scalar)
            {
                return true;
            }

            foreach (SettingsNode child in node.Children)
            {
                open.Push(child);
            }
        }

        return false;
    }

    /// <summary>null or { }: someone who writes this over a list most likely wants it gone, but it stays.</summary>
    private static bool IsPlainEmpty(SettingsNode node) =>
        node is { Kind: ValueKind.Null or ValueKind.EmptySection, HasChildren: false };

    private static bool IsPlainValue(SettingsNode node) =>
        node is { Kind: ValueKind.Scalar or ValueKind.Null, HasChildren: false };

    private static bool IsSection(SettingsNode node) => node.HasChildren || node.Kind == ValueKind.EmptySection;

    private static string ShapeOf(SettingsNode node) => LooksLikeList(node) ? "list" : "section";

    /// <summary>A list in square brackets, or one that is written out as positions: "Origins:0", "Origins:1".</summary>
    private static bool LooksLikeList(SettingsNode node) =>
        node.IsList || (node.HasChildren && node.Children.All(child =>
            int.TryParse(child.Segment, NumberStyles.None, CultureInfo.InvariantCulture, out _)));

    private void Add(
        string code, FindingLevel level, SettingsNode place, int line, IReadOnlyCollection<SettingsNode> stays, string message)
    {
        if (stays.Count == 0)
        {
            return;
        }

        leftOver.UnionWith(stays);
        IEnumerable<KeyPlace> places = stays
            .Select(node => new KeyPlace(node.Key, baseFile.Path, node.HasValue ? node.ValueLine : node.Line))
            .OrderBy(stay => stay.Key, KeyOrder.Instance);
        findings.Add(new Finding(code, level, environmentFile.Path, line, place.Key, message, [.. places]));
    }

    /// <summary>The same key in both files.</summary>
    private readonly record struct Place(SettingsNode Base, SettingsNode Environment);
}
