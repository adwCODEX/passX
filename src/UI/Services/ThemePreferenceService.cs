using System;
using System.IO;
using System.Text.Json;
using Avalonia;
using Avalonia.Styling;
using passX.Core.Hygiene;

namespace passX.Services;

public enum AppThemeMode
{
    System = 0,
    Dark = 1,
    Light = 2
}

public interface IThemePreferenceService
{
    AppThemeMode CurrentMode { get; }
    bool KeepInTrayOnClose { get; }
    AppThemeMode LoadAndApply();
    void SetThemeMode(AppThemeMode mode);
    void SetActiveVaultPath(string vaultPath);
    void SetKeepInTrayOnClose(bool keepInTray);
}

public sealed class ThemePreferenceService : IThemePreferenceService, IVaultPathProvider
{
    private sealed class UiSettingsDto
    {
        public string Theme { get; set; } = nameof(AppThemeMode.System);
        public string? ActiveVaultPath { get; set; }
        public bool KeepInTrayOnClose { get; set; } = true;
    }

    private readonly string _settingsFilePath;
    private readonly string _defaultVaultsDirectory;
    private string? _activeVaultPath;

    public ThemePreferenceService()
    {
        _defaultVaultsDirectory = ResolveDefaultVaultsDirectory();
        _settingsFilePath = Path.Combine(_defaultVaultsDirectory, "settings.json");
    }

    public ThemePreferenceService(string settingsFilePath)
    {
        _settingsFilePath = settingsFilePath;
        _defaultVaultsDirectory = Path.GetDirectoryName(settingsFilePath)
            ?? ResolveDefaultVaultsDirectory();
    }

    public AppThemeMode CurrentMode { get; private set; } = AppThemeMode.System;
    public bool KeepInTrayOnClose { get; private set; } = true;

    public string GetBuiltInDefaultVaultPath() => Path.Combine(_defaultVaultsDirectory, "default.passx");

    public string GetDefaultVaultPath()
    {
        EnsureLoaded();
        return !string.IsNullOrWhiteSpace(_activeVaultPath)
            ? _activeVaultPath!
            : GetBuiltInDefaultVaultPath();
    }

    public AppThemeMode LoadAndApply()
    {
        UiSettingsDto dto = ReadSettings();
        if (!Enum.TryParse(dto.Theme, ignoreCase: true, out AppThemeMode loaded))
        {
            loaded = AppThemeMode.System;
        }

        _activeVaultPath = dto.ActiveVaultPath;
        KeepInTrayOnClose = dto.KeepInTrayOnClose;
        ApplyToApplication(loaded);
        return loaded;
    }

    public void SetThemeMode(AppThemeMode mode)
    {
        ApplyToApplication(mode);
        SaveSettings();
    }

    public void SetKeepInTrayOnClose(bool keepInTray)
    {
        KeepInTrayOnClose = keepInTray;
        SaveSettings();
    }

    public void SetActiveVaultPath(string vaultPath)
    {
        if (string.IsNullOrWhiteSpace(vaultPath))
        {
            return;
        }

        _activeVaultPath = Path.GetFullPath(vaultPath);
        SaveSettings();
    }

    private static string ResolveDefaultVaultsDirectory()
    {
        string baseDir = AppContext.BaseDirectory;

        var dir = new DirectoryInfo(baseDir);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "passX.slnx")))
            {
                return EnsureWritableVaultsDir(Path.Combine(dir.FullName, "Vaults"));
            }
            dir = dir.Parent;
        }

        return EnsureWritableVaultsDir(Path.Combine(baseDir, "Vaults"));
    }

    private static string EnsureWritableVaultsDir(string preferredDir)
    {
        try
        {
            Directory.CreateDirectory(preferredDir);
            return preferredDir;
        }
        catch
        {
            string fallback = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "passX",
                "Vaults");
            Directory.CreateDirectory(fallback);
            return fallback;
        }
    }

    private void EnsureLoaded()
    {
        if (_activeVaultPath is not null)
        {
            return;
        }

        UiSettingsDto dto = ReadSettings();
        _activeVaultPath = dto.ActiveVaultPath;
    }

    private UiSettingsDto ReadSettings()
    {
        try
        {
            if (File.Exists(_settingsFilePath))
            {
                string json = File.ReadAllText(_settingsFilePath);
                return JsonSerializer.Deserialize<UiSettingsDto>(json) ?? new UiSettingsDto();
            }
        }
        catch
        {
        }

        return new UiSettingsDto();
    }

    private void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(_defaultVaultsDirectory);
            var dto = new UiSettingsDto
            {
                Theme = CurrentMode.ToString(),
                ActiveVaultPath = _activeVaultPath,
                KeepInTrayOnClose = KeepInTrayOnClose
            };
            string json = JsonSerializer.Serialize(dto);
            File.WriteAllText(_settingsFilePath, json);
        }
        catch
        {
        }
    }

    private void ApplyToApplication(AppThemeMode mode)
    {
        CurrentMode = mode;
        if (Application.Current is not null)
        {
            Application.Current.RequestedThemeVariant = ToThemeVariant(mode);
        }
    }

    public static ThemeVariant ToThemeVariant(AppThemeMode mode) => mode switch
    {
        AppThemeMode.Dark => ThemeVariant.Dark,
        AppThemeMode.Light => ThemeVariant.Light,
        _ => ThemeVariant.Default
    };
}
