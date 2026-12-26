using System.Collections.Immutable;
using System.Globalization;

namespace DotnetBase.CodeRules;

public static class SharedOptions
{
    private const string LineLength = "dotnet_base.max_line_length";

    private static readonly string[] NotOptions = ["is_global", "global_level", "dotnet_diagnostic.", "dotnet_analyzer_diagnostic."];

    public static ImmutableArray<KeyValuePair<string, string>> All { get; } = Load();

    public static bool IsWeakened(KeyValuePair<string, string> shared, string actual)
    {
        string[] parts = actual.Split(':');
        string value = parts[0].Trim();
        if (shared.Key == LineLength)
        {
            return int.TryParse(value, out int limit) && limit > int.Parse(shared.Value, CultureInfo.InvariantCulture);
        }

        bool lowered = parts.Length > 1 && !string.Equals(parts[1].Trim(), "error", StringComparison.OrdinalIgnoreCase);
        return lowered || !string.Equals(value, shared.Value, StringComparison.OrdinalIgnoreCase);
    }

    private static ImmutableArray<KeyValuePair<string, string>> Load()
    {
        using Stream stream = typeof(SharedOptions).Assembly.GetManifestResourceStream("DotnetBase.CodeRules.globalconfig")
            ?? throw new InvalidOperationException("The shared globalconfig is not embedded in the analyzer.");
        using StreamReader reader = new(stream);
        ImmutableArray<KeyValuePair<string, string>>.Builder options = ImmutableArray.CreateBuilder<KeyValuePair<string, string>>();
        while (reader.ReadLine() is { } line)
        {
            int separator = line.IndexOf('=');
            if (separator > 0 && !NotOptions.Any(prefix => line.StartsWith(prefix, StringComparison.Ordinal)))
            {
                options.Add(new KeyValuePair<string, string>(line.Substring(0, separator).Trim(), line.Substring(separator + 1).Trim()));
            }
        }

        return options.ToImmutable();
    }
}
