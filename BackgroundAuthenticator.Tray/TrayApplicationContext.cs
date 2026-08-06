using System.Diagnostics;

namespace BackgroundAuthenticator.Tray;

internal sealed class TrayApplicationContext : ApplicationContext
{
    private static readonly int[] AllowedIntervals = [5, 10, 15, 30, 45, 60];

    private readonly string _appBaseDirectory;
    private readonly string _configPath;
    private readonly string _logDirectory;
    private readonly string _logPath;
    private readonly AppSettingsStore _settingsStore;
    private readonly AppSettings _settings;
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _statusMenuItem;
    private readonly ToolStripMenuItem _lastRunMenuItem;
    private readonly ToolStripMenuItem _authModeMenuItem;
    private readonly ToolStripMenuItem _lastSuccessMenuItem;
    private readonly ToolStripMenuItem _intervalMenuItem;
    private readonly CancellationTokenSource _shutdownToken = new();
    private TimeSpan _interval;
    private KeepAliveService _keepAliveService = null!;
    private DateTimeOffset? _lastSuccessUtc;

    public TrayApplicationContext()
    {
        _appBaseDirectory = AppContext.BaseDirectory;
        _configPath = Path.Combine(_appBaseDirectory, "appsettings.json");
        _settingsStore = new AppSettingsStore(_configPath);
        _settings = _settingsStore.Load();

        _logDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BackgroundAuthenticator");
        _logPath = Path.Combine(_logDirectory, "keepalive.log");
        _settings.IntervalMinutes = _settings.GetNormalizedIntervalMinutes();
        _interval = TimeSpan.FromMinutes(_settings.IntervalMinutes);

        _statusMenuItem = new ToolStripMenuItem("Status: starting...")
        {
            Enabled = false
        };

        _lastRunMenuItem = new ToolStripMenuItem("Last run: pending")
        {
            Enabled = false
        };

        _authModeMenuItem = new ToolStripMenuItem("Auth mode: pending")
        {
            Enabled = false
        };

        _lastSuccessMenuItem = new ToolStripMenuItem("Last successful auth: never")
        {
            Enabled = false
        };

        _intervalMenuItem = BuildIntervalMenu();

        var runNowMenuItem = new ToolStripMenuItem("Run Keep-Alive Now", null, async (_, _) => await RunKeepAliveOnceAsync());
        var configureEndpointMenuItem = new ToolStripMenuItem("Set Endpoint URL...", null, (_, _) => ConfigureEndpoint());
        var configureWorkspacePathMenuItem = new ToolStripMenuItem("Set Workspace Path...", null, (_, _) => ConfigureWorkspacePath());
        var openLogFolderItem = new ToolStripMenuItem("Open Log Folder", null, (_, _) => OpenLogFolder(_logDirectory));
        var exitMenuItem = new ToolStripMenuItem("Exit", null, (_, _) => ExitThread());

        _notifyIcon = new NotifyIcon
        {
            Icon = SystemIcons.Shield,
            Visible = true,
            Text = "Background Authenticator",
            ContextMenuStrip = new ContextMenuStrip()
        };

        _notifyIcon.ContextMenuStrip.Items.Add(runNowMenuItem);
        _notifyIcon.ContextMenuStrip.Items.Add(configureEndpointMenuItem);
        _notifyIcon.ContextMenuStrip.Items.Add(configureWorkspacePathMenuItem);
        _notifyIcon.ContextMenuStrip.Items.Add(_intervalMenuItem);
        _notifyIcon.ContextMenuStrip.Items.Add(new ToolStripSeparator());
        _notifyIcon.ContextMenuStrip.Items.Add(_statusMenuItem);
        _notifyIcon.ContextMenuStrip.Items.Add(_lastRunMenuItem);
        _notifyIcon.ContextMenuStrip.Items.Add(_authModeMenuItem);
        _notifyIcon.ContextMenuStrip.Items.Add(_lastSuccessMenuItem);
        _notifyIcon.ContextMenuStrip.Items.Add(new ToolStripSeparator());
        _notifyIcon.ContextMenuStrip.Items.Add(openLogFolderItem);
        _notifyIcon.ContextMenuStrip.Items.Add(exitMenuItem);

        TryInitializeKeepAliveService();

        _ = RunLoopAsync();
    }

    protected override void ExitThreadCore()
    {
        _shutdownToken.Cancel();
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _shutdownToken.Dispose();
        base.ExitThreadCore();
    }

    private async Task RunLoopAsync()
    {
        await RunKeepAliveOnceAsync();

        while (!_shutdownToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(_interval, _shutdownToken.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (_shutdownToken.IsCancellationRequested)
            {
                return;
            }

            await RunKeepAliveOnceAsync();
        }
    }

    private async Task RunKeepAliveOnceAsync()
    {
        var result = await _keepAliveService.PingAsync(_shutdownToken.Token);

        _statusMenuItem.Text = $"Status: {(result.Success ? "connected" : "error")}";
        _lastRunMenuItem.Text = $"Last run: {result.TimestampUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}";
        _authModeMenuItem.Text = $"Auth mode: {result.AuthMode}";

        if (result.Success)
        {
            _lastSuccessUtc = result.TimestampUtc;
            _lastSuccessMenuItem.Text = $"Last successful auth: {result.TimestampUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}";
        }

        UpdateTrayText(result);
    }

    private void UpdateTrayText(KeepAliveResult result)
    {
        // NotifyIcon text is capped by Windows, so keep this short and deterministic.
        var text = result.Success
            ? "Background Authenticator: connected"
            : "Background Authenticator: reconnect needed";

        _notifyIcon.Text = text.Length <= 63 ? text : text[..63];
    }

    private static Uri? ResolveCollectionUri(AppSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.CollectionUrl)
            && Uri.TryCreate(settings.CollectionUrl, UriKind.Absolute, out var configuredUri))
        {
            return configuredUri;
        }

        if (settings.UseVisualStudioEndpointDiscovery)
        {
            return VisualStudioTfvcDiscovery.TryFindCollectionUri();
        }

        return null;
    }

    private void TryInitializeKeepAliveService()
    {
        var collectionUri = ResolveCollectionUri(_settings);
        _keepAliveService = new KeepAliveService(_settings, collectionUri, _logPath);
    }

    private void ConfigureEndpoint()
    {
        var promptText = "Enter Azure DevOps/TFS collection URL (example: https://dev.azure.com/yourOrg or https://server/tfs/DefaultCollection):";
        var value = Prompt.ShowDialog(promptText, "Set Endpoint URL", _settings.CollectionUrl ?? string.Empty);
        if (value is null)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(value) && !Uri.TryCreate(value, UriKind.Absolute, out _))
        {
            MessageBox.Show("The URL is not valid. Please provide a full absolute URL.", "Invalid URL", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _settings.CollectionUrl = value;
        _settingsStore.Save(_settings);
        TryInitializeKeepAliveService();
        _ = RunKeepAliveOnceAsync();
    }

    private void ConfigureWorkspacePath()
    {
        var promptText = "Enter a local TFVC mapped workspace folder path (example: C:\\src\\my-team-project):";
        var value = Prompt.ShowDialog(promptText, "Set Workspace Path", _settings.WorkspacePath ?? string.Empty);
        if (value is null)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(value) && !Directory.Exists(value))
        {
            MessageBox.Show("The folder does not exist. Provide a valid mapped workspace directory.", "Invalid Path", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _settings.WorkspacePath = value;
        _settingsStore.Save(_settings);
        TryInitializeKeepAliveService();
        _ = RunKeepAliveOnceAsync();
    }

    private ToolStripMenuItem BuildIntervalMenu()
    {
        var root = new ToolStripMenuItem($"Interval: {_settings.IntervalMinutes} minutes");

        foreach (var minutes in AllowedIntervals)
        {
            var item = new ToolStripMenuItem($"{minutes} minutes")
            {
                Checked = minutes == _settings.IntervalMinutes,
                Tag = minutes
            };
            item.Click += (_, _) => SetIntervalMinutes(minutes);
            root.DropDownItems.Add(item);
        }

        return root;
    }

    private void SetIntervalMinutes(int minutes)
    {
        if (!AllowedIntervals.Contains(minutes))
        {
            return;
        }

        _settings.IntervalMinutes = minutes;
        _settingsStore.Save(_settings);
        _interval = TimeSpan.FromMinutes(minutes);
        _intervalMenuItem.Text = $"Interval: {minutes} minutes";

        foreach (ToolStripMenuItem item in _intervalMenuItem.DropDownItems.OfType<ToolStripMenuItem>())
        {
            item.Checked = (int)item.Tag! == minutes;
        }
    }

    private static void OpenLogFolder(string logDirectory)
    {
        Directory.CreateDirectory(logDirectory);

        var startInfo = new ProcessStartInfo
        {
            FileName = logDirectory,
            UseShellExecute = true
        };

        Process.Start(startInfo);
    }
}
