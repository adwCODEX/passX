using passX.Core.Hygiene;

namespace passX.Services;

public interface IPlatformServices
{
    IClipboardService Clipboard { get; }
    IFileDialogService FileDialogs { get; }
    IVaultPathProvider VaultPaths { get; }
    IThemePreferenceService Themes { get; }
    IStartupRegistrationService Startup { get; }
}
