namespace AppSettingsCheck;

internal enum OutputFormat
{
    Text,
    Json,
}

/// <summary>The arguments, taken apart.</summary>
internal sealed record CommandLine
{
    public const string Help = """
        appsettings-check: what an environment file really does to appsettings.json

        Usage:
          appsettings-check [folder] [options]
          appsettings-check <base file> [<environment file> ...] [options]

        Without a folder or files it looks into the current folder. There it compares
        each appsettings.<Environment>.json with appsettings.json.

        Options:
          --recursive          look into the folders below as well
                               (not into bin, obj, node_modules and .git)
          --allow <key>        this merge is meant: say nothing about the key and
                               the keys below it, for example --allow Cors:Origins
                               (can be repeated)
          --strict             let notes count like warnings
          --explain            list what became of each key of the environment file
          --format text|json   the form of the output (text)
          --help               show this text
          --version            show the version

        Exit code: 0 nothing found, 1 something found, 2 the check could not be done.
        It prints names of keys, files and line numbers, and never a value.
        """;

    public IReadOnlyList<string> Paths { get; private init; } = [];

    public IReadOnlyList<string> AllowedKeys { get; private init; } = [];

    public bool IsRecursive { get; private init; }

    public bool IsStrict { get; private init; }

    public bool Explain { get; private init; }

    public OutputFormat Format { get; private init; }

    public bool ShowHelp { get; private init; }

    public bool ShowVersion { get; private init; }

    /// <exception cref="UsageException">An option is unknown or has no usable value.</exception>
    public static CommandLine Parse(IReadOnlyList<string> arguments)
    {
        var paths = new List<string>();
        var allowedKeys = new List<string>();
        var result = new CommandLine { Paths = paths, AllowedKeys = allowedKeys };
        bool onlyPaths = false;

        for (int i = 0; i < arguments.Count; i++)
        {
            string argument = arguments[i];
            if (onlyPaths || !argument.StartsWith('-'))
            {
                paths.Add(argument.Length > 0 ? argument : throw new UsageException("A path is empty."));
                continue;
            }

            // Both "--allow Key" and "--allow=Key" are common, so both work.
            int equals = argument.IndexOf('=', StringComparison.Ordinal);
            string name = equals < 0 ? argument : argument[..equals];
            string? value = equals < 0 ? null : argument[(equals + 1)..];

            if (name is "--allow" or "--format")
            {
                if (value is null && i + 1 < arguments.Count && !arguments[i + 1].StartsWith('-'))
                {
                    value = arguments[++i];
                }

                if (string.IsNullOrEmpty(value))
                {
                    throw new UsageException(name == "--allow"
                        ? "--allow needs a key, for example --allow Cors:Origins."
                        : "--format needs text or json.");
                }

                if (name == "--allow")
                {
                    allowedKeys.Add(value);
                }
                else
                {
                    result = result with { Format = ParseFormat(value) };
                }

                continue;
            }

            if (value is not null)
            {
                throw new UsageException($"The option {argument} is not known, or takes no value. --help lists the options.");
            }

            switch (name)
            {
                case "--":
                    onlyPaths = true;
                    break;
                case "--recursive":
                    result = result with { IsRecursive = true };
                    break;
                case "--strict":
                    result = result with { IsStrict = true };
                    break;
                case "--explain":
                    result = result with { Explain = true };
                    break;
                case "--help" or "-h":
                    result = result with { ShowHelp = true };
                    break;
                case "--version":
                    result = result with { ShowVersion = true };
                    break;
                default:
                    throw new UsageException($"The option {name} is not known. --help lists the options.");
            }
        }

        return result;
    }

    private static OutputFormat ParseFormat(string value) => value switch
    {
        "text" => OutputFormat.Text,
        "json" => OutputFormat.Json,
        _ => throw new UsageException("--format needs text or json."),
    };
}
