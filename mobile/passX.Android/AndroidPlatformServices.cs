using System;
using System.IO;
using System.Threading.Tasks;
using Android.Content;
using Android.OS;
using passX.Core.Hygiene;
using passX.Services;

namespace passX.Android;

public sealed class AndroidPlatformServices : IPlatformServices, IClipboardService
{
    private const string ExtraIsSensitive = "android.content.extra.IS_SENSITIVE";

    private readonly Context _context;
    private readonly AvaloniaPlatformServices _avaloniaFallback = new();
    private readonly ThemePreferenceService _themePreferences;
    private readonly IStartupRegistrationService _startup = new NullStartupRegistrationService();

    public AndroidPlatformServices(Context context)
    {
        _context = context.ApplicationContext ?? context;

        string baseFilesDir = _context.FilesDir?.AbsolutePath
            ?? System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData);
        string vaultsDir = Path.Combine(baseFilesDir, "Vaults");
        Directory.CreateDirectory(vaultsDir);

        _themePreferences = new ThemePreferenceService(Path.Combine(vaultsDir, "settings.json"));
    }

    public IClipboardService Clipboard => this;
    public IFileDialogService FileDialogs => _avaloniaFallback;
    public IVaultPathProvider VaultPaths => _themePreferences;
    public IThemePreferenceService Themes => _themePreferences;
    public IStartupRegistrationService Startup => _startup;

    public Task SetTextAsync(string text)
    {
        var manager = _context.GetSystemService(Context.ClipboardService) as ClipboardManager;
        if (manager is null)
        {
            return _avaloniaFallback.SetTextAsync(text);
        }

        ClipData clip = ClipData.NewPlainText("passX", text)!;
        if (OperatingSystem.IsAndroidVersionAtLeast(33) && clip.Description is not null)
        {
            var extras = new PersistableBundle();
            extras.PutBoolean(ExtraIsSensitive, true);
            clip.Description.Extras = extras;
        }

        manager.PrimaryClip = clip;
        return Task.CompletedTask;
    }

    public Task ClearAsync()
    {
        var manager = _context.GetSystemService(Context.ClipboardService) as ClipboardManager;
        if (manager is null)
        {
            return _avaloniaFallback.ClearAsync();
        }

        if (OperatingSystem.IsAndroidVersionAtLeast(28))
        {
            manager.ClearPrimaryClip();
        }
        else
        {
            manager.PrimaryClip = ClipData.NewPlainText(string.Empty, string.Empty);
        }

        return Task.CompletedTask;
    }
}
