namespace AppSettingsCheck;

/// <summary>The codes are part of the public behaviour: they are documented and never get a new meaning.</summary>
internal static class FindingCodes
{
    /// <summary>The environment file gives a list with fewer entries, and entries of the base file stay.</summary>
    public const string LeftOverEntries = "ASC001";

    /// <summary>A key is a single value in one file and has keys below it in the other, and both stay.</summary>
    public const string ValueAndSection = "ASC002";

    /// <summary>One file sets the same key twice.</summary>
    public const string DuplicateKey = "ASC003";

    /// <summary>.NET cannot read the file as configuration.</summary>
    public const string NotReadable = "ASC004";

    /// <summary>An entry of a list is put together from both files.</summary>
    public const string MixedEntry = "ASC005";
}
