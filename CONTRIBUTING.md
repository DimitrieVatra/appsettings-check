# Contributing

Issues and small pull requests are welcome. Before a larger change, please open an issue.

- For a wrong result, send the two smallest files that show it, with invented values.
- Build and test with `dotnet test`. It needs the .NET 10 SDK.
- What Microsoft.Extensions.Configuration.Json does is right. A new rule needs a test that asks the library.
- No output may contain a value from a file, and the tool has no runtime dependency.
- The codes ASC001 to ASC005 keep their meaning.
