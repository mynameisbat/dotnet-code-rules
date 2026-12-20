using System.Text.RegularExpressions;

namespace DotnetBase.CodeRules;

internal static class SourcePath
{
    private static readonly Regex MigrationFile = new(@"^\d{14}_\w+(\.Designer)?\.cs$");

    public static string Normalize(string path)
    {
        return path.Replace('\\', '/');
    }

    public static bool IsGenerated(string path)
    {
        string normalized = Normalize(path);
        if (normalized.Contains("/obj/") || normalized.Contains("/.nuget/packages/"))
        {
            return true;
        }

        if (!normalized.Contains("/Migrations/"))
        {
            return false;
        }

        string file = normalized.Substring(normalized.LastIndexOf('/') + 1);
        return MigrationFile.IsMatch(file) || file.EndsWith("ModelSnapshot.cs", StringComparison.Ordinal);
    }

    public static bool IsConfiguration(string path)
    {
        string normalized = Normalize(path);
        return normalized.Contains("/DotnetBase.Core/Extensions/Configuration/")
            || normalized.Contains("/DotnetBase.Core/Extensions/Secrets/");
    }

    public static string[]? HostFolders(string path)
    {
        string[] parts = Normalize(path).Split('/');
        for (int index = parts.Length - 4; index >= 0; index--)
        {
            if (parts[index] == "src" && parts[index + 1] is "services" or "workers")
            {
                int start = index + 3;
                string[] folders = new string[parts.Length - start - 1];
                Array.Copy(parts, start, folders, 0, folders.Length);
                return folders;
            }
        }

        return null;
    }
}
