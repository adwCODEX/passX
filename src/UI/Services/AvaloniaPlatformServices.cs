using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using passX.Core.Hygiene;

namespace passX.Services;

public sealed class AvaloniaPlatformServices :
    IPlatformServices,
    IClipboardService,
    IFileDialogService,
    IVaultPathProvider
{
    private static readonly FilePickerFileType PassXFileType = new("passX Encrypted Vault")
    {
        Patterns = ["*.passx"],
        MimeTypes = ["application/octet-stream"]
    };

    private static WeakReference<Visual>? _rootVisualRef;
    private readonly ThemePreferenceService _themePreferenceService = new();
    private readonly IStartupRegistrationService _startupService;

    public AvaloniaPlatformServices(IStartupRegistrationService? startupService = null)
    {
        _startupService = startupService ?? new NullStartupRegistrationService();
    }

    public static void RegisterRootVisual(Visual visual)
    {
        ArgumentNullException.ThrowIfNull(visual);
        _rootVisualRef = new WeakReference<Visual>(visual);
    }

    public IClipboardService Clipboard => this;
    public IFileDialogService FileDialogs => this;
    public IVaultPathProvider VaultPaths => _themePreferenceService;
    public IThemePreferenceService Themes => _themePreferenceService;
    public IStartupRegistrationService Startup => _startupService;

    public string GetDefaultVaultPath() => _themePreferenceService.GetDefaultVaultPath();

    public async Task SetTextAsync(string text)
    {
        var clipboard = GetTopLevel()?.Clipboard;
        if (clipboard is not null)
        {
            await clipboard.SetTextAsync(text);
        }
    }

    public async Task ClearAsync()
    {
        var clipboard = GetTopLevel()?.Clipboard;
        if (clipboard is not null)
        {
            await clipboard.ClearAsync();
        }
    }

    public async Task<string?> PickOpenVaultFileAsync()
    {
        var storage = GetTopLevel()?.StorageProvider;
        if (storage is null)
        {
            return null;
        }

        IReadOnlyList<IStorageFile> files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select passX Vault (.passx)",
            AllowMultiple = false,
            FileTypeFilter = [PassXFileType, FilePickerFileTypes.All]
        });

        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickSaveVaultFileAsync(string suggestedFileName = "vault.passx")
    {
        var storage = GetTopLevel()?.StorageProvider;
        if (storage is null)
        {
            return null;
        }

        IStorageFile? file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save passX Vault (.passx)",
            SuggestedFileName = suggestedFileName,
            DefaultExtension = "passx",
            FileTypeChoices = [PassXFileType]
        });

        return file?.TryGetLocalPath();
    }

    private static TopLevel? GetTopLevel()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            return desktop.MainWindow;
        }

        if (Application.Current?.ApplicationLifetime is ISingleViewApplicationLifetime singleView &&
            singleView.MainView is not null)
        {
            return TopLevel.GetTopLevel(singleView.MainView);
        }

        if (_rootVisualRef is not null && _rootVisualRef.TryGetTarget(out Visual? visual))
        {
            return TopLevel.GetTopLevel(visual);
        }

        return null;
    }
}
