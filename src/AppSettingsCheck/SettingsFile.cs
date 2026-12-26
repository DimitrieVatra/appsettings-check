namespace AppSettingsCheck;

/// <summary>Why .NET refuses a file. The sentence says what is wrong, never what stands there.</summary>
internal sealed record SettingsProblem(string Code, string Sentence, int? Line, string? Key = null);

/// <summary>One settings file as .NET would read it.</summary>
/// <param name="Path">The path as it is shown to the user.</param>
/// <param name="Root">The keys. Only complete when there are no problems.</param>
/// <param name="Problems">The reasons for which .NET refuses to load the file.</param>
internal sealed record SettingsFile(string Path, SettingsNode Root, IReadOnlyList<SettingsProblem> Problems)
{
    public bool IsLoadable => Problems.Count == 0;
}
