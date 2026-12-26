using System.Diagnostics;
using System.Text;

namespace AppSettingsCheck.Tests;

/// <summary>What a program printed and how it ended.</summary>
internal sealed record Outcome(int ExitCode, string Output, string Errors)
{
    public string All => Output + Errors;
}

/// <summary>Two ways to run the command: inside the test, and as a process of its own with redirected output.</summary>
internal static class Tool
{
    public static readonly string RepositoryRoot = FindRepositoryRoot();

    public static Outcome Call(params string[] arguments)
    {
        using var output = new StringWriter();
        using var errors = new StringWriter();
        int exitCode = Program.Run(arguments, output, errors);
        return new Outcome(exitCode, output.ToString(), errors.ToString());
    }

    public static Outcome Start(string workingFolder, params string[] arguments) =>
        StartProgram("dotnet", workingFolder, null, [Path.Join(AppContext.BaseDirectory, "appsettings-check.dll"), .. arguments]);

    public static Outcome StartProgram(
        string program, string workingFolder, IReadOnlyDictionary<string, string>? environment, params string[] arguments)
    {
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        var start = new ProcessStartInfo(program, arguments)
        {
            WorkingDirectory = workingFolder,
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = utf8,
            StandardErrorEncoding = utf8,
        };
        foreach ((string name, string value) in environment ?? new Dictionary<string, string>())
        {
            start.Environment[name] = value;
        }

        using Process process = Process.Start(start)!;
        Task<string> errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return new Outcome(process.ExitCode, output, errors.GetAwaiter().GetResult());
    }

    private static string FindRepositoryRoot()
    {
        string? folder = AppContext.BaseDirectory;
        while (folder is not null && !File.Exists(Path.Join(folder, "appsettings-check.slnx")))
        {
            folder = Path.GetDirectoryName(folder);
        }

        return folder ?? throw new InvalidOperationException("The tests must run from inside the repository.");
    }
}
