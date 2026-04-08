using Newtonsoft.Json;
using NetworkSoundAmp.Models;

namespace NetworkSoundAmp.Services;

public class SettingsStore
{
    private readonly string _settingsPath;
    private readonly Logger _logger;

    public SettingsStore(Logger logger)
    {
        _logger = logger;
        var appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NetworkSoundAmp");
        Directory.CreateDirectory(appDataDir);
        _settingsPath = Path.Combine(appDataDir, "settings.json");
    }

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(_settingsPath))
            {
                var json = File.ReadAllText(_settingsPath);
                var settings = JsonConvert.DeserializeObject<AppSettings>(json);
                if (settings != null)
                {
                    _logger.Info("Settings loaded successfully.");
                    return settings;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"Failed to load settings: {ex.Message}");
        }

        _logger.Info("Using default settings.");
        return new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        try
        {
            var json = JsonConvert.SerializeObject(settings, Formatting.Indented);
            File.WriteAllText(_settingsPath, json);
            _logger.Debug("Settings saved.");
        }
        catch (Exception ex)
        {
            _logger.Error($"Failed to save settings: {ex.Message}");
        }
    }
}
