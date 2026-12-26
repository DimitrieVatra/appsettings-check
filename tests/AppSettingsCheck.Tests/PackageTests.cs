using System.IO.Compression;
using Xunit;

namespace AppSettingsCheck.Tests;

/// <summary>Packs the tool, installs it from the package into a temporary folder and runs it once.</summary>
[Trait("Category", "Package")]
public sealed class PackageTests : IDisposable
{
#if DEBUG
    private const string Configuration = "Debug";
#else
    private const string Configuration = "Release";
#endif

    private readonly TemporaryFolder folder = new();

    public void Dispose() => folder.Dispose();

    [Fact]
    public void The_packed_tool_can_be_installed_and_run()
    {
        // Nothing of this may touch the user's package cache or ask a server.
        var environment = new Dictionary<string, string>
        {
            ["NUGET_PACKAGES"] = Path.Join(folder.Path, "cache"),
            ["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1",
            ["DOTNET_NOLOGO"] = "1",
            ["MSBUILDDISABLENODEREUSE"] = "1",
        };
        string packages = Path.Join(folder.Path, "packages");
        string tools = Path.Join(folder.Path, "tools");
        string sources = folder.Write("nuget.config", $"""
            <configuration>
              <packageSources>
                <clear />
                <add key="local" value="{packages}" />
              </packageSources>
            </configuration>
            """);

        Outcome pack = Tool.StartProgram(
            "dotnet", Tool.RepositoryRoot, environment,
            "pack", "src/AppSettingsCheck/AppSettingsCheck.csproj", "--no-build", "--configuration", Configuration, "--output", packages, "-nodeReuse:false");
        Assert.True(pack.ExitCode == 0, pack.All);
        Assert.Equal(
            ["appsettings-check.1.0.0.nupkg", "appsettings-check.1.0.0.snupkg"],
            Directory.GetFiles(packages).Select(file => Path.GetFileName(file)).Order(StringComparer.Ordinal));
        CheckContent(Path.Join(packages, "appsettings-check.1.0.0.nupkg"));

        Outcome install = Tool.StartProgram(
            "dotnet", Tool.RepositoryRoot, environment,
            "tool", "install", "appsettings-check", "--version", "1.0.0", "--tool-path", tools, "--configfile", sources);
        Assert.True(install.ExitCode == 0, install.All);

        string sample = Path.Join(Tool.RepositoryRoot, "samples", "headline");
        string command = Path.Join(tools, OperatingSystem.IsWindows() ? "appsettings-check.exe" : "appsettings-check");
        Assert.Equal(Tool.Start(sample), Tool.StartProgram(command, sample, environment));
    }

    private static void CheckContent(string package)
    {
        using ZipArchive archive = ZipFile.OpenRead(package);
        Assert.NotNull(archive.GetEntry("README.md"));

        // The tool brings itself and nothing else.
        Assert.Equal(
            ["appsettings-check.dll"],
            archive.Entries.Select(entry => entry.Name).Where(name => name.EndsWith(".dll", StringComparison.Ordinal)));
        using var specification = new StreamReader(archive.GetEntry("appsettings-check.nuspec")!.Open());
        Assert.DoesNotContain("<dependency ", specification.ReadToEnd(), StringComparison.Ordinal);
    }
}
