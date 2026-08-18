using System.Diagnostics;

namespace BackgroundAuthenticator.Tray;

internal sealed class KeepAliveService
{
    private readonly AppSettings _settings;
    private readonly Uri? _collectionUri;
    private readonly string _logPath;
    private DateTimeOffset? _lastSuccessfulInteractiveReauthAttemptUtc;

    public KeepAliveService(AppSettings settings, Uri? collectionUri, string logPath)
    {
        _settings = settings;
        _collectionUri = collectionUri;
        _logPath = logPath;
    }

    public async Task<KeepAliveResult> PingAsync(CancellationToken cancellationToken)
    {
        var timestamp = DateTimeOffset.UtcNow;
        var tfExePath = VisualStudioTfvcDiscovery.TryFindTfExePath(_settings.TfExePath);
        var workingDirectory = ResolveWorkingDirectory();
        if (tfExePath is null)
        {
            return LogAndReturn(new KeepAliveResult(
                timestamp, false, null,
                "Authentication check failed: tf.exe could not be found. Set TfExePath in appsettings.json.",
                _collectionUri,
                "tf.exe (not found)"));
        }

        // First try without /collection if no URI is provided, or try with existing workspace
        var result = await TryRunTfDirAsync(
            tfExePath,
            collectionUri: null,
            workingDirectory,
            cancellationToken,
            timestamp,
            authMode: "tf.exe workspace",
            writeLog: false);
        if (result.Success)
        {
            return LogAndReturn(result);
        }

        if (ContainsSourceServerUndetermined(result.Message))
        {
            var discoveredUri = await TryDiscoverCollectionUriFromWorkspacesAsync(tfExePath, workingDirectory, cancellationToken);
            // When workspace discovery fails (e.g. credentials expired), fall back to the
            // configured collection URI so the probe can surface a TF30063 error and allow
            // the interactive reauth path to fire correctly.
            var probeUri = discoveredUri ?? _collectionUri;
            if (probeUri is not null)
            {
                var discoveredResult = await TryRunTfDirAsync(
                    tfExePath,
                    collectionUri: probeUri,
                    workingDirectory,
                    cancellationToken,
                    timestamp,
                    authMode: discoveredUri is not null
                        ? "tf.exe workspace + discovered collection"
                        : "tf.exe workspace + configured collection",
                    writeLog: false);

                if (discoveredResult.Success)
                {
                    return LogAndReturn(discoveredResult);
                }

                result = discoveredResult;
            }
        }

        // Optional fallback: if workspace-based attempt failed, retry with explicit collection URL.
        if (_settings.UseCollectionFallbackWhenWorkspaceFails && _collectionUri is not null)
        {
            var retryResult = await TryRunTfDirAsync(
                tfExePath,
                collectionUri: _collectionUri,
                workingDirectory,
                cancellationToken,
                timestamp,
                authMode: "tf.exe /collection fallback",
                writeLog: false);
            if (retryResult.Success)
            {
                return LogAndReturn(retryResult);
            }

            result = retryResult;
        }

        if (ShouldAttemptInteractiveReauth(result, timestamp))
        {
            var reauthProbeResult = await TryRunInteractiveReauthAsync(
                tfExePath,
                workingDirectory,
                cancellationToken,
                timestamp,
                result.Endpoint);

            if (reauthProbeResult.Success)
            {
                return LogAndReturn(reauthProbeResult);
            }

            result = reauthProbeResult;
        }

        return LogAndReturn(result);
    }

    private async Task<KeepAliveResult> TryRunTfDirAsync(string tfExePath, Uri? collectionUri, string? workingDirectory, CancellationToken cancellationToken, DateTimeOffset timestamp, string authMode, bool writeLog = true)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = tfExePath,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        if (!string.IsNullOrWhiteSpace(workingDirectory))
        {
            startInfo.WorkingDirectory = workingDirectory;
        }
        startInfo.ArgumentList.Add("dir");
        startInfo.ArgumentList.Add("$/");
        if (collectionUri is not null)
        {
            startInfo.ArgumentList.Add($"/collection:{collectionUri.AbsoluteUri.TrimEnd('/')}");
        }
        startInfo.ArgumentList.Add("/noprompt");

        try
        {
            using var process = new Process { StartInfo = startInfo };
            process.Start();

            var standardOutput = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var standardError = process.StandardError.ReadToEndAsync(cancellationToken);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(5, _settings.RequestTimeoutSeconds)));

            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }

                throw;
            }

            var output = await standardOutput;
            var error = await standardError;
            var success = process.ExitCode == 0;
            var detail = FirstNonEmptyLine(success ? output : error) ?? FirstNonEmptyLine(output);
            var message = success
                ? "tf.exe authentication check succeeded."
                : $"tf.exe authentication check failed with exit code {process.ExitCode}{(detail is null ? "." : $": {detail}")}";

            var result = new KeepAliveResult(timestamp, success, process.ExitCode, message, collectionUri ?? _collectionUri, authMode);
            return writeLog ? LogAndReturn(result) : result;
        }
        catch (OperationCanceledException)
        {
            var message = cancellationToken.IsCancellationRequested
                ? "tf.exe authentication check canceled."
                : "tf.exe authentication check timed out.";
            var result = new KeepAliveResult(timestamp, false, null, message, collectionUri ?? _collectionUri, authMode);
            return writeLog ? LogAndReturn(result) : result;
        }
        catch (Exception ex)
        {
            var result = new KeepAliveResult(
                timestamp, false, null,
                $"tf.exe authentication check exception: {ex.GetType().Name}: {ex.Message}",
                collectionUri ?? _collectionUri,
                authMode);
            return writeLog ? LogAndReturn(result) : result;
        }
    }

    private static string? FirstNonEmptyLine(string value) => value
        .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .FirstOrDefault();

    private static bool ContainsSourceServerUndetermined(string message) =>
        message.Contains("Unable to determine the source control server", StringComparison.OrdinalIgnoreCase);

    private static bool ContainsUnauthorizedAccess(string message) =>
        message.Contains("TF30063", StringComparison.OrdinalIgnoreCase)
        || message.Contains("not authorized", StringComparison.OrdinalIgnoreCase);

    internal static Uri? ResolveInteractiveReauthEndpoint(Uri? lastAttemptedEndpoint, Uri? configuredCollectionUri) =>
        lastAttemptedEndpoint ?? configuredCollectionUri;

    internal static bool ShouldAttemptInteractiveReauth(
        bool isEnabled,
        string message,
        DateTimeOffset nowUtc,
        DateTimeOffset? lastSuccessfulInteractiveReauthUtc,
        TimeSpan cooldown)
    {
        if (!isEnabled)
        {
            return false;
        }

        if (!ContainsUnauthorizedAccess(message))
        {
            return false;
        }

        if (lastSuccessfulInteractiveReauthUtc is null)
        {
            return true;
        }

        return nowUtc - lastSuccessfulInteractiveReauthUtc.Value >= cooldown;
    }

    private bool ShouldAttemptInteractiveReauth(KeepAliveResult result, DateTimeOffset nowUtc)
    {
        return ShouldAttemptInteractiveReauth(
            _settings.EnableInteractiveReauthOnUnauthorized,
            result.Message,
            nowUtc,
            _lastSuccessfulInteractiveReauthAttemptUtc,
            TimeSpan.FromMinutes(_settings.GetNormalizedInteractiveReauthCooldownMinutes()));
    }

    private string? ResolveWorkingDirectory()
    {
        if (!string.IsNullOrWhiteSpace(_settings.WorkspacePath) && Directory.Exists(_settings.WorkspacePath))
        {
            return _settings.WorkspacePath;
        }

        return null;
    }

    private async Task<Uri?> TryDiscoverCollectionUriFromWorkspacesAsync(string tfExePath, string? workingDirectory, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = tfExePath,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        if (!string.IsNullOrWhiteSpace(workingDirectory))
        {
            startInfo.WorkingDirectory = workingDirectory;
        }

        startInfo.ArgumentList.Add("workspaces");
        startInfo.ArgumentList.Add("/owner:*");
        startInfo.ArgumentList.Add("/computer:*");
        startInfo.ArgumentList.Add("/format:detailed");
        startInfo.ArgumentList.Add("/noprompt");

        try
        {
            using var process = new Process { StartInfo = startInfo };
            process.Start();

            var output = await process.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = await process.StandardError.ReadToEndAsync(cancellationToken);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(5, _settings.RequestTimeoutSeconds)));
            await process.WaitForExitAsync(timeout.Token);

            if (process.ExitCode != 0)
            {
                return null;
            }

            var serverLine = output
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .FirstOrDefault(line => line.StartsWith("Collection:", StringComparison.OrdinalIgnoreCase)
                                     || line.StartsWith("Server:", StringComparison.OrdinalIgnoreCase));

            if (serverLine is null)
            {
                return null;
            }

            var value = serverLine[(serverLine.IndexOf(':') + 1)..].Trim();
            return Uri.TryCreate(value, UriKind.Absolute, out var uri) ? uri : null;
        }
        catch
        {
            return null;
        }
    }

    private async Task<KeepAliveResult> TryRunInteractiveReauthAsync(
        string tfExePath,
        string? workingDirectory,
        CancellationToken cancellationToken,
        DateTimeOffset timestamp,
        Uri? lastAttemptedEndpoint)
    {
        var collectionUri = ResolveInteractiveReauthEndpoint(lastAttemptedEndpoint, _collectionUri);

        var startInfo = new ProcessStartInfo
        {
            FileName = tfExePath,
            UseShellExecute = true,
            CreateNoWindow = false,
            WindowStyle = ProcessWindowStyle.Normal
        };
        if (!string.IsNullOrWhiteSpace(workingDirectory))
        {
            startInfo.WorkingDirectory = workingDirectory;
        }

        var argumentParts = new List<string> { "workspaces" };
        if (collectionUri is not null)
        {
            argumentParts.Add($"/collection:{collectionUri.AbsoluteUri.TrimEnd('/')}");
        }
        argumentParts.Add("/owner:*");
        argumentParts.Add("/computer:*");

        startInfo.Arguments = string.Join(' ', argumentParts);

        try
        {
            using var process = new Process { StartInfo = startInfo };
            process.Start();

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(_settings.GetNormalizedInteractiveReauthTimeoutSeconds()));

            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                if (!process.HasExited)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        process.Kill(entireProcessTree: false);
                    }
                    else
                    {
                        return new KeepAliveResult(
                            timestamp,
                            false,
                            null,
                            "Interactive tf.exe reauthentication timed out while waiting for user sign-in. If a sign-in window is still open, complete it and the next keep-alive should recover.",
                            collectionUri ?? _collectionUri,
                            "tf.exe interactive reauth");
                    }
                }

                throw;
            }

            if (process.ExitCode != 0)
            {
                return new KeepAliveResult(
                    timestamp,
                    false,
                    process.ExitCode,
                    $"Interactive tf.exe reauthentication attempt failed with exit code {process.ExitCode}.",
                    collectionUri ?? _collectionUri,
                    "tf.exe interactive reauth");
            }

            var verifyResult = await TryRunTfDirAsync(
                tfExePath,
                collectionUri,
                workingDirectory,
                cancellationToken,
                timestamp,
                "tf.exe interactive reauth + verify",
                writeLog: false);

            if (verifyResult.Success)
            {
                _lastSuccessfulInteractiveReauthAttemptUtc = DateTimeOffset.UtcNow;
            }

            return verifyResult;
        }
        catch (OperationCanceledException)
        {
            var message = cancellationToken.IsCancellationRequested
                ? "Interactive tf.exe reauthentication attempt canceled."
                : "Interactive tf.exe reauthentication attempt timed out.";
            return new KeepAliveResult(timestamp, false, null, message, collectionUri ?? _collectionUri, "tf.exe interactive reauth");
        }
        catch (Exception ex)
        {
            return new KeepAliveResult(
                timestamp,
                false,
                null,
                $"Interactive tf.exe reauthentication exception: {ex.GetType().Name}: {ex.Message}",
                collectionUri ?? _collectionUri,
                "tf.exe interactive reauth");
        }
    }

    private KeepAliveResult LogAndReturn(KeepAliveResult result)
    {
        var line = $"{result.TimestampUtc:O}\t{result.Success}\t{result.StatusCode?.ToString() ?? "n/a"}\t{result.Endpoint}\t{result.Message}";
        Directory.CreateDirectory(Path.GetDirectoryName(_logPath)!);
        File.AppendAllText(_logPath, line + Environment.NewLine);
        return result;
    }
}
