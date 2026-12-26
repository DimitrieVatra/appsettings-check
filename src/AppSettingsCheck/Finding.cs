namespace AppSettingsCheck;

internal enum FindingLevel
{
    Error,
    Warning,
    Note,
}

/// <summary>A key and where it is written.</summary>
internal sealed record KeyPlace(string Key, string File, int Line);

/// <summary>One thing worth knowing. It carries keys and places, and never a value.</summary>
/// <param name="Code">One of <see cref="FindingCodes"/>.</param>
/// <param name="Level">How much it matters.</param>
/// <param name="File">The file it was found in.</param>
/// <param name="Line">The line, or null when it is about the whole file.</param>
/// <param name="Key">The key, or null when it is about the whole file.</param>
/// <param name="Message">What happens, in one or two sentences.</param>
/// <param name="LeftOver">What stays from the base file.</param>
internal sealed record Finding(
    string Code,
    FindingLevel Level,
    string File,
    int? Line,
    string? Key,
    string Message,
    IReadOnlyList<KeyPlace> LeftOver);
