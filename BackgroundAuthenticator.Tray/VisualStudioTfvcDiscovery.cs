using System.Text.RegularExpressions;

namespace BackgroundAuthenticator.Tray;

internal static class VisualStudioTfvcDiscovery
{
    private static readonly Regex UrlRegex = new("https?://[^\\\"'\\s<>]+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string? TryFindTfExePath(string? configuredPath)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath) && File.Exists(configuredPath))
        {
            return configuredPath;
        }

        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var roots = new[] { programFilesX86, programFiles }
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase);
        var editions = new[] { "Enterprise", "Professional", "Community", "BuildTools" };

        foreach (var root in roots)
        {
            foreach (var version in new[] { "2022", "2019", "2017" })
            {
                foreach (var edition in editions)
                {
                    var candidate = Path.Combine(root, "Microsoft Visual Studio", version, edition,
                        "Common7", "IDE", "CommonExtensions", "Microsoft", "TeamFoundation", "Team Explorer", "TF.exe");
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }
        }

        return FindOnPath("tf.exe");
    }

    private static string? FindOnPath(string fileName)
    {
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                     .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var candidate = Path.Combine(directory.Trim('"'), fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    public static Uri? TryFindCollectionUri()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData))
        {
            return null;
        }

        var teamFoundationFolder = Path.Combine(localAppData, "Microsoft", "Team Foundation");
        if (!Directory.Exists(teamFoundationFolder))
        {
            return null;
        }

        var configFiles = Directory.EnumerateFiles(teamFoundationFolder, "VersionControl.config", SearchOption.AllDirectories)
            .OrderByDescending(path => File.GetLastWriteTimeUtc(path));

        foreach (var configFile in configFiles)
        {
            string content;
            try
            {
                content = File.ReadAllText(configFile);
            }
            catch
            {
                continue;
            }

            foreach (Match match in UrlRegex.Matches(content))
            {
                var raw = match.Value.TrimEnd('/', '.', ')', ';', ',');
                if (!Uri.TryCreate(raw, UriKind.Absolute, out var candidate))
                {
                    continue;
                }

                if (candidate.Scheme != Uri.UriSchemeHttp && candidate.Scheme != Uri.UriSchemeHttps)
                {
                    continue;
                }

                if (!LooksLikeAzureDevOpsOrTfs(candidate))
                {
                    continue;
                }

                return candidate;
            }
        }

        return null;
    }

    private static bool LooksLikeAzureDevOpsOrTfs(Uri uri)
    {
        var host = uri.Host;
        var path = uri.AbsolutePath;

        return host.Contains("dev.azure.com", StringComparison.OrdinalIgnoreCase)
            || host.Contains("visualstudio.com", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/tfs", StringComparison.OrdinalIgnoreCase)
            || host.Contains("tfs", StringComparison.OrdinalIgnoreCase)
            || host.Contains("azuredevops", StringComparison.OrdinalIgnoreCase);
    }
}
