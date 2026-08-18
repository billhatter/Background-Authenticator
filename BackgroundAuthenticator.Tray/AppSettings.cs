namespace BackgroundAuthenticator.Tray;

internal sealed class AppSettings
{
    private static readonly int[] AllowedIntervals = [5, 10, 15, 30, 45, 60];

    public string? CollectionUrl { get; set; }

    public bool UseVisualStudioEndpointDiscovery { get; set; } = true;

    public bool UseCollectionFallbackWhenWorkspaceFails { get; set; } = false;

    public int IntervalMinutes { get; set; } = 15;

    public int RequestTimeoutSeconds { get; set; } = 20;

    public string? TfExePath { get; set; }

    public string? WorkspacePath { get; set; }

    public bool EnableInteractiveReauthOnUnauthorized { get; set; } = true;

    public int InteractiveReauthCooldownMinutes { get; set; } = 60;

    public int InteractiveReauthTimeoutSeconds { get; set; } = 180;

    public int GetNormalizedIntervalMinutes()
    {
        if (AllowedIntervals.Contains(IntervalMinutes))
        {
            return IntervalMinutes;
        }

        return AllowedIntervals
            .OrderBy(x => Math.Abs(x - IntervalMinutes))
            .ThenBy(x => x)
            .First();
    }

    public int GetNormalizedInteractiveReauthCooldownMinutes() =>
        Math.Clamp(InteractiveReauthCooldownMinutes, 5, 240);

    public int GetNormalizedInteractiveReauthTimeoutSeconds() =>
        Math.Clamp(InteractiveReauthTimeoutSeconds, 60, 900);
}
