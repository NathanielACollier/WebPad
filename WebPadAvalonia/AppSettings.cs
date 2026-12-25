using System;
using System.IO;
using System.Text.Json;

namespace WebPadAvalonia
{
    /// <summary>
    /// User-scoped application settings, the Avalonia counterpart of the WPF app's
    /// <c>WebPad.Properties.Settings</c>.  Persisted as JSON under
    /// <c>%LOCALAPPDATA%\WebPad\settings.json</c> so the two shells don't fight over
    /// the same user.config file.
    ///
    /// Pane heights mirror the WPF <c>RowDefinition*Height</c> settings: a positive
    /// value is a proportional (star) share of the grid, and 0 means the pane is
    /// hidden (the WPF hide/show commands toggle a pane between star and 0).
    /// </summary>
    public class AppSettings
    {
        private static readonly string SettingsDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WebPad");

        private static readonly string SettingsFilePath =
            Path.Combine(SettingsDirectory, "settings.json");

        public double WindowTop { get; set; } = 100;

        public double WindowLeft { get; set; } = 100;

        public double WindowWidth { get; set; } = 500;

        public double WindowHeight { get; set; } = 400;

        /// <summary>
        /// Window state as a string ("Normal" / "Maximized" / "Minimized") so the
        /// setting survives an Avalonia <c>WindowState</c> enum change.
        /// </summary>
        public string WindowState { get; set; } = "Normal";

        /// <summary>Star share for the editors pane; 0 = hidden.</summary>
        public double EditorPaneHeight { get; set; } = 1;

        /// <summary>Star share for the results pane; 0 = hidden.</summary>
        public double ResultsPaneHeight { get; set; } = 1;

        /// <summary>SQLite database file for recent files / html snippets.</summary>
        public string DatabaseFilePath { get; set; } = "temp.db";

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsFilePath))
                {
                    var json = File.ReadAllText(SettingsFilePath);
                    var settings = JsonSerializer.Deserialize<AppSettings>(json);
                    if (settings != null)
                    {
                        return settings;
                    }
                }
            }
            catch
            {
                // A corrupt/unreadable settings file must never stop the app from
                // starting; fall back to defaults.
            }

            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(SettingsDirectory);
                var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(SettingsFilePath, json);
            }
            catch
            {
                // Saving preferences is best-effort; never crash on exit.
            }
        }
    }
}
