using System.Text.Json;

namespace BackgroundAuthenticator.Tray;

internal sealed class AppSettingsStore
{
    private readonly string _configPath;

    public AppSettingsStore(string configPath)
    {
        _configPath = configPath;
    }

    public AppSettings Load()
    {
        if (!File.Exists(_configPath))
        {
            return new AppSettings();
        }

        var json = File.ReadAllText(_configPath);
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        return JsonSerializer.Deserialize<AppSettings>(json, options) ?? new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        var options = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        var json = JsonSerializer.Serialize(settings, options);
        File.WriteAllText(_configPath, json);
    }
}
