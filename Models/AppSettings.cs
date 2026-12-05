using System.IO;
using System.Text.Json;

namespace AspectSnap.Models;

public sealed class AppSettings
{
    public string SelectedRatioLabel { get; set; } = "1:1";
    public double CustomWidthRatio { get; set; } = 16;
    public double CustomHeightRatio { get; set; } = 10;
    public bool IsCustomRatio { get; set; }

    public double FrameViewportWidth { get; set; } = 600;
    public double FrameViewportHeight { get; set; } = 600;
    public double? FrameLeft { get; set; }
    public double? FrameTop { get; set; }

    public bool CopyToClipboard { get; set; } = true;
    public bool AutoSaveToFolder { get; set; } = true;
    public bool ShowRuleOfThirds { get; set; } = true;
    public bool DimOutside { get; set; }
    public bool OpenEditorAfterCapture { get; set; }
    public string CaptureHotkey { get; set; } = "Ctrl+Alt+A";
    public string ToggleVisibilityHotkey { get; set; } = "Ctrl+Alt+H";
    public string SaveDirectory { get; set; } = GetDefaultSaveDirectory();

    private static string SettingsFilePath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AspectSnap",
            "settings.json");

    public static string GetDefaultSaveDirectory() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            "AspectSnap");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                string json = File.ReadAllText(SettingsFilePath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                if (loaded is not null)
                {
                    if (string.IsNullOrWhiteSpace(loaded.SaveDirectory))
                    {
                        loaded.SaveDirectory = GetDefaultSaveDirectory();
                    }
                    return loaded;
                }
            }
        }
        catch
        {
            // Fall back to defaults if settings file is unreadable or corrupt.
        }

        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            string? dir = Path.GetDirectoryName(SettingsFilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsFilePath, json);
        }
        catch
        {
            // Non-fatal if settings cannot be persisted.
        }
    }
}
