using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;

namespace AppSettingsCheck.Tests;

/// <summary>Microsoft's own library. What it says is right.</summary>
internal static class Judge
{
    /// <returns>The file as the library reads it, or null when the library refuses it.</returns>
    public static OpenProvider? Load(byte[] content)
    {
        using var stream = new MemoryStream(content);
        var provider = new OpenProvider(new JsonConfigurationSource { Optional = false });
        try
        {
            provider.Load(stream);
            return provider;
        }
        catch (Exception exception) when (exception is FormatException or InvalidOperationException or JsonException)
        {
            // InvalidOperationException is what half of a surrogate pair gives.
            return null;
        }
    }

    public static OpenProvider? Load(string content) => Load(Encoding.UTF8.GetBytes(content));

    /// <summary>The configuration an application gets from the files, the last one on top.</summary>
    public static ConfigurationRoot Merge(params OpenProvider[] files) => new([.. files]);

    /// <summary>The provider that is already loaded, with its table of keys made visible.</summary>
    internal sealed class OpenProvider(JsonConfigurationSource source) : JsonConfigurationProvider(source)
    {
        public IDictionary<string, string?> Table => Data;

        // ConfigurationRoot loads its providers again. The content is already there.
        public override void Load()
        {
        }
    }
}
