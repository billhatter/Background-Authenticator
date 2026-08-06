namespace BackgroundAuthenticator.Tray;

internal sealed record KeepAliveResult(
    DateTimeOffset TimestampUtc,
    bool Success,
    int? StatusCode,
    string Message,
    Uri? Endpoint,
    string AuthMode);
