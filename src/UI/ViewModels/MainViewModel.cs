using System;
using System.Collections.Generic;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using passX.Core.Hygiene;
using passX.Core.Vault;
using passX.Services;

namespace passX.ViewModels;

public sealed partial class MainViewModel : ViewModelBase, IDisposable
{
    private readonly IPlatformServices _platformServices;
    private readonly InactivityMonitor _inactivityMonitor;
    private string? _lastVaultPath;
    private bool _disposed;

    public MainViewModel() : this(new AvaloniaPlatformServices())
    {
    }

    public MainViewModel(IPlatformServices platformServices)
    {
        _platformServices = platformServices;
        SelectedThemeMode = _platformServices.Themes.CurrentMode;
        _inactivityMonitor = new InactivityMonitor(InactivityMonitor.DefaultTimeout);
        _inactivityMonitor.TimedOut += OnInactivityTimedOut;
        ShowUnlockScreen(notice: null);
    }

    public bool HasWindowChromePadding => !OperatingSystem.IsAndroid() && !OperatingSystem.IsIOS();

    public IReadOnlyList<AppThemeMode> ThemeModes { get; } =
        [AppThemeMode.System, AppThemeMode.Dark, AppThemeMode.Light];

    [ObservableProperty]
    public partial AppThemeMode SelectedThemeMode { get; set; }

    partial void OnSelectedThemeModeChanged(AppThemeMode value)
    {
        _platformServices.Themes.SetThemeMode(value);
    }

    [RelayCommand]
    private void CycleTheme()
    {
        bool currentlyDark = Avalonia.Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        SelectedThemeMode = currentlyDark ? AppThemeMode.Light : AppThemeMode.Dark;
    }

    [ObservableProperty]
    public partial ViewModelBase CurrentPage { get; set; } = null!;

    public VaultSession? ActiveVaultSession =>
        CurrentPage is VaultWorkspaceViewModel workspace && !workspace.Session.IsLocked
            ? workspace.Session
            : null;

    public void NotifyExternalEntrySaved(VaultEntry entry)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (CurrentPage is VaultWorkspaceViewModel workspace)
            {
                workspace.RefreshAfterExternalSave(entry);
            }
        });
    }

    public void RecordUserActivity()
    {
        if (!_disposed && CurrentPage is VaultWorkspaceViewModel)
        {
            _inactivityMonitor.ResetActivity();
        }
    }

    public void LockCurrentVault()
    {
        if (CurrentPage is VaultWorkspaceViewModel workspace)
        {
            workspace.LockVaultCommand.Execute(null);
        }
    }

    private void OnInactivityTimedOut()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (CurrentPage is VaultWorkspaceViewModel workspace)
            {
                workspace.LockForInactivity();
            }
        });
    }

    private void ShowUnlockScreen(string? notice) =>
        ShowUnlockScreen(notice, overrideVaultPath: null, forceCreateMode: null);

    private void ShowUnlockScreen(string? notice, string? overrideVaultPath, bool? forceCreateMode)
    {
        _inactivityMonitor.Stop();
        string? targetPath = overrideVaultPath ?? _lastVaultPath;
        CurrentPage = new UnlockVaultViewModel(
            _platformServices.FileDialogs,
            _platformServices.VaultPaths,
            OnVaultUnlocked,
            targetPath,
            notice,
            CycleTheme,
            _platformServices.Themes.SetActiveVaultPath,
            forceCreateMode);
    }

    private void OnVaultUnlocked(VaultSession session)
    {
        _lastVaultPath = session.FilePath;
        CurrentPage = new VaultWorkspaceViewModel(
            session,
            _platformServices.Clipboard,
            _platformServices.FileDialogs,
            _platformServices.Themes,
            _platformServices.Startup,
            _inactivityMonitor,
            notice => ShowUnlockScreen(notice),
            (path, createMode) =>
            {
                _lastVaultPath = path;
                ShowUnlockScreen(notice: null, overrideVaultPath: path, forceCreateMode: createMode);
            });
        _inactivityMonitor.Start();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _inactivityMonitor.TimedOut -= OnInactivityTimedOut;
        _inactivityMonitor.Dispose();

        if (CurrentPage is IDisposable disposablePage)
        {
            disposablePage.Dispose();
        }
    }
}
