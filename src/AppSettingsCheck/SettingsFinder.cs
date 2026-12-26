namespace AppSettingsCheck;

/// <summary>The user asked for something that cannot be done. The message is shown as it is.</summary>
internal sealed class UsageException(string message) : Exception(message);

/// <summary>A file to read, and the path to show for it.</summary>
internal sealed record FileToRead(string Path, string ShownPath);

/// <summary>A base file and the environment files that belong to it.</summary>
internal sealed record SettingsGroup(FileToRead Base, IReadOnlyList<FileToRead> Environments);

/// <summary>Turns the arguments into groups of files.</summary>
internal static class SettingsFinder
{
    private const string BaseName = "appsettings.json";
    private const string Prefix = "appsettings.";
    private const string Suffix = ".json";

    private static readonly HashSet<string> SkippedFolders =
        new(StringComparer.OrdinalIgnoreCase) { "bin", "obj", "node_modules", ".git" };

    // File names are compared as the usual file system of the machine does it. On Linux .NET would not
    // find AppSettings.json either.
    private static readonly StringComparison NameComparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

    public static IReadOnlyList<SettingsGroup> Find(IReadOnlyList<string> paths, bool recursive)
    {
        if (paths.Count == 0)
        {
            return FindInFolder(".", recursive);
        }

        if (Directory.Exists(paths[0]))
        {
            return paths.Count == 1
                ? FindInFolder(paths[0], recursive)
                : throw new UsageException("Give one folder, or files: first the base file, then one or more environment files.");
        }

        foreach (string path in paths)
        {
            if (Directory.Exists(path))
            {
                throw new UsageException($"{Shown(path)} is a folder. After a file only files can follow.");
            }

            if (!File.Exists(path))
            {
                throw new UsageException($"There is no file or folder {Shown(path)}.");
            }
        }

        if (recursive)
        {
            throw new UsageException("--recursive needs a folder, not files.");
        }

        if (paths.Count == 1)
        {
            throw new UsageException($"{Shown(paths[0])} alone cannot be compared. Give the base file and at least one environment file, or a folder.");
        }

        FileToRead[] files = [.. paths.Select(path => new FileToRead(path, Shown(path)))];
        return [new SettingsGroup(files[0], files[1..])];
    }

    private static List<SettingsGroup> FindInFolder(string folder, bool recursive)
    {
        var groups = new List<SettingsGroup>();
        var open = new Stack<string>([folder]);
        while (open.TryPop(out string? current))
        {
            try
            {
                if (ReadFolder(current) is { } group)
                {
                    groups.Add(group);
                }

                if (recursive)
                {
                    foreach (string below in FoldersBelow(current).OrderDescending(StringComparer.Ordinal))
                    {
                        open.Push(below);
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Leaving it out in silence would make the check look complete.
                throw new UsageException($"The folder {Shown(current)} cannot be read, so the check would not be complete.");
            }
        }

        if (groups.Count == 0)
        {
            string where = folder == "." ? "this folder" : Shown(folder);
            throw new UsageException(recursive
                ? $"There is no {BaseName} in {where} or below it."
                : $"There is no {BaseName} in {where}. To look into the folders below it as well, add --recursive.");
        }

        return groups;
    }

    private static SettingsGroup? ReadFolder(string folder)
    {
        FileToRead? baseFile = null;
        var environments = new List<FileToRead>();
        foreach (string path in Directory.EnumerateFiles(folder).Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileName(path);
            if (name.Equals(BaseName, NameComparison))
            {
                baseFile = new FileToRead(path, Shown(path));
            }
            else if (name.StartsWith(Prefix, NameComparison)
                && name.EndsWith(Suffix, NameComparison)
                && name.Length > Prefix.Length + Suffix.Length)
            {
                environments.Add(new FileToRead(path, Shown(path)));
            }
        }

        return baseFile is null ? null : new SettingsGroup(baseFile, environments);
    }

    /// <summary>Links to other folders are not followed: they can lead in a circle.</summary>
    private static IEnumerable<string> FoldersBelow(string folder) =>
        new DirectoryInfo(folder).EnumerateDirectories()
            .Where(below => !SkippedFolders.Contains(below.Name) && !below.Attributes.HasFlag(FileAttributes.ReparsePoint))
            .Select(below => Path.Join(folder, below.Name));

    /// <summary>One way to write a path on every system: forward slashes, and no "./" in front.</summary>
    private static string Shown(string path)
    {
        string shown = OperatingSystem.IsWindows() ? path.Replace('\\', '/') : path;
        return shown.StartsWith("./", StringComparison.Ordinal) && shown.Length > 2 ? shown[2..] : shown;
    }
}
