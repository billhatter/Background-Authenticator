using System.Diagnostics;

namespace BackgroundAuthenticator.Tray;

internal sealed class KeepAliveService
{
    private readonly AppSettings _settings;
    private readonly Uri? _collectionUri;
    private readonly string _logPath;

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
        var result = await TryRunTfDirAsync(tfExePath, collectionUri: null, workingDirectory, cancellationToken, timestamp, authMode: "tf.exe workspace");
        if (result.Success)
        {
            return result;
        }

        if (ContainsSourceServerUndetermined(result.Message))
        {
            var discoveredUri = await TryDiscoverCollectionUriFromWorkspacesAsync(tfExePath, workingDirectory, cancellationToken);
            if (discoveredUri is not null)
            {
                var discoveredResult = await TryRunTfDirAsync(
                    tfExePath,
                    collectionUri: discoveredUri,
                    workingDirectory,
                    cancellationToken,
                    timestamp,
                    authMode: "tf.exe workspace + discovered collection");

                if (discoveredResult.Success)
                {
                    return discoveredResult;
                }

                result = discoveredResult;
            }
        }

        // Optional fallback: if workspace-based attempt failed, retry with explicit collection URL.
        if (_settings.UseCollectionFallbackWhenWorkspaceFails && _collectionUri is not null)
        {
            var retryResult = await TryRunTfDirAsync(tfExePath, collectionUri: _collectionUri, workingDirectory, cancellationToken, timestamp, authMode: "tf.exe /collection fallback");
            if (retryResult.Success)
            {
                return retryResult;
            }

            // If retry also failed, return the retry result (which has the more specific error)
            return retryResult;
        }

        // If no collection URI and first attempt failed, return that failure
        return result;
    }

    private async Task<KeepAliveResult> TryRunTfDirAsync(string tfExePath, Uri? collectionUri, string? workingDirectory, CancellationToken cancellationToken, DateTimeOffset timestamp, string authMode)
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

            return LogAndReturn(new KeepAliveResult(timestamp, success, process.ExitCode, message, collectionUri ?? _collectionUri, authMode));
        }
        catch (OperationCanceledException)
        {
            var message = cancellationToken.IsCancellationRequested
                ? "tf.exe authentication check canceled."
                : "tf.exe authentication check timed out.";
            return LogAndReturn(new KeepAliveResult(timestamp, false, null, message, collectionUri ?? _collectionUri, authMode));
        }
        catch (Exception ex)
        {
            return LogAndReturn(new KeepAliveResult(
                timestamp, false, null,
                $"tf.exe authentication check exception: {ex.GetType().Name}: {ex.Message}",
                collectionUri ?? _collectionUri,
                authMode));
        }
    }

    private static string? FirstNonEmptyLine(string value) => value
        .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .FirstOrDefault();

    private static bool ContainsSourceServerUndetermined(string message) =>
        message.Contains("Unable to determine the source control server", StringComparison.OrdinalIgnoreCase);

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

    private KeepAliveResult LogAndReturn(KeepAliveResult result)
    {
        var line = $"{result.TimestampUtc:O}\t{result.Success}\t{result.StatusCode?.ToString() ?? "n/a"}\t{result.Endpoint}\t{result.Message}";
        Directory.CreateDirectory(Path.GetDirectoryName(_logPath)!);
        File.AppendAllText(_logPath, line + Environment.NewLine);
        return result;
    }
}
