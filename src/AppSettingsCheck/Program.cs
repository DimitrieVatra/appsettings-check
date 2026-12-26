using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text;

namespace AppSettingsCheck;

internal static class Program
{
    private const int NothingFound = 0;
    private const int SomethingFound = 1;
    private const int CouldNotCheck = 2;

    private static int Main(string[] arguments)
    {
        // A pipe or a file gets UTF-8 without a mark on every system. A Windows console gets its own encoding.
        using TextWriter output = Console.IsOutputRedirected ? Utf8(Console.OpenStandardOutput()) : Console.Out;
        using TextWriter errors = Console.IsErrorRedirected ? Utf8(Console.OpenStandardError()) : Console.Error;
        return Run(arguments, output, errors);
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The text of an exception could quote a file, so none may reach the screen.")]
    internal static int Run(IReadOnlyList<string> arguments, TextWriter output, TextWriter errors)
    {
        try
        {
            CommandLine options = CommandLine.Parse(arguments);
            if (options.ShowHelp || options.ShowVersion)
            {
                Print(output, (options.ShowHelp ? CommandLine.Help.ReplaceLineEndings("\n") : GetVersion()) + "\n");
                return NothingFound;
            }

            CheckResult result = Checker.Check(
                SettingsFinder.Find(options.Paths, options.IsRecursive), options.AllowedKeys, options.Explain);
            Print(output, options.Format == OutputFormat.Json
                ? JsonReport.Write(result, options.IsStrict)
                : TextReport.Write(result, options.IsStrict));
            return result.HasFindings(options.IsStrict) ? SomethingFound : NothingFound;
        }
        catch (UsageException exception)
        {
            Print(errors, exception.Message + "\n");
            return CouldNotCheck;
        }
        catch (Exception exception)
        {
            Print(errors, $"The check stopped because of a fault in this tool ({exception.GetType().Name}). The details are left out, because they could quote a file.\n");
            return CouldNotCheck;
        }
    }

    private static string GetVersion()
    {
        string version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        return version.Split('+')[0];
    }

    private static void Print(TextWriter writer, string text)
    {
        try
        {
            writer.Write(text);
            writer.Flush();
        }
        catch (IOException)
        {
            // The reader has gone, for example "| head -1". The exit code still says what was found.
        }
    }

    private static StreamWriter Utf8(Stream stream) => new(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
}
