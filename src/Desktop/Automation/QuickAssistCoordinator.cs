using System;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using passX.Core.Vault;
using passX.Services;
using passX.ViewModels;
using passX.Views;

namespace passX.Desktop.Automation;

internal sealed class QuickAssistCoordinator : IDisposable
{
    private readonly MainViewModel _mainViewModel;
    private readonly WindowsUiAutomationService _uiaService;
    private readonly GlobalHotkeyListener _hotkeyListener;
    private readonly AvaloniaPlatformServices _platformServices = new();
    private QuickAssistWindow? _activeOverlay;
    private bool _disposed;

    public QuickAssistCoordinator(MainViewModel mainViewModel)
    {
        _mainViewModel = mainViewModel;
        _uiaService = new WindowsUiAutomationService();
        _hotkeyListener = new GlobalHotkeyListener();

        _hotkeyListener.HotkeyPressed += OnHotkeyPressed;
        _uiaService.PasswordFieldFocused += ctx => Dispatcher.UIThread.Post(() => OpenOverlay(ctx));
    }

    public bool AutoPopupOnPasswordFocus
    {
        get => _uiaService.AutoPopupOnPasswordFocus;
        set => _uiaService.AutoPopupOnPasswordFocus = value;
    }

    private void OnHotkeyPressed()
    {
        if (_disposed) return;

        DesktopTargetContext context = _uiaService.CaptureForegroundContext();
        Dispatcher.UIThread.Post(() => OpenOverlay(context));
    }

    private void OpenOverlay(DesktopTargetContext context)
    {
        if (_disposed) return;

        VaultSession? session = _mainViewModel.ActiveVaultSession;
        if (session is null || session.IsLocked)
        {
            if (Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop &&
                desktop.MainWindow is { } mainWindow)
            {
                mainWindow.Activate();
            }
            return;
        }

        _activeOverlay?.Close();

        QuickAssistWindow? window = null;
        var vm = new QuickAssistViewModel(
            context,
            session,
            _platformServices.Clipboard,
            _uiaService,
            savedEntry => _mainViewModel.NotifyExternalEntrySaved(savedEntry),
            () => window?.Close());

        window = new QuickAssistWindow { DataContext = vm };
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_activeOverlay, window))
            {
                _activeOverlay = null;
            }
        };

        _activeOverlay = window;
        window.Show();
        window.Activate();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _hotkeyListener.HotkeyPressed -= OnHotkeyPressed;
        _hotkeyListener.Dispose();
        _uiaService.Dispose();
    }
}
