using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using passX.Services;
using passX.ViewModels;
using passX.Views;

namespace passX;

public partial class App : Application
{
    private static Func<IPlatformServices> _platformServicesFactory = () => new AvaloniaPlatformServices();
    private TrayIcon? _trayIcon;
    private bool _isExplicitExit;
    private bool _pendingStartMinimized;

    public static bool StartMinimized { get; set; }
    public static MainViewModel? ActiveMainViewModel { get; private set; }
    public static event Action<MainViewModel>? MainViewModelCreated;

    public static void ConfigurePlatformServices(Func<IPlatformServices> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _platformServicesFactory = factory;
    }

    public static void ShowMainWindow()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop &&
                desktop.MainWindow is { } window)
            {
                if (!window.IsVisible)
                {
                    window.Show();
                }

                if (window.WindowState == WindowState.Minimized)
                {
                    window.WindowState = WindowState.Normal;
                }

                window.Activate();
            }
        });
    }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        FontAssetLoader.ApplyDotMatrixFontIfPresent(this);
#if DEBUG
        this.AttachDeveloperTools();
#endif
    }

    public override void OnFrameworkInitializationCompleted()
    {
        IPlatformServices platformServices = _platformServicesFactory();
        platformServices.Themes.LoadAndApply();

        var mainViewModel = new MainViewModel(platformServices);
        ActiveMainViewModel = mainViewModel;
        MainViewModelCreated?.Invoke(mainViewModel);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            var mainWindow = new MainWindow
            {
                DataContext = mainViewModel
            };

            _pendingStartMinimized = StartMinimized;
            mainWindow.Opened += (_, _) =>
            {
                if (_pendingStartMinimized)
                {
                    _pendingStartMinimized = false;
                    mainWindow.Hide();
                }
            };

            mainWindow.Closing += (_, e) =>
            {
                if (!_isExplicitExit && platformServices.Themes.KeepInTrayOnClose)
                {
                    e.Cancel = true;
                    mainWindow.Hide();
                }
            };

            desktop.MainWindow = mainWindow;
            SetupTrayIcon(desktop, mainViewModel);

            desktop.ShutdownRequested += (_, _) =>
            {
                mainViewModel.Dispose();
                DisposeTrayIcon();
            };
        }
        else if (ApplicationLifetime is IActivityApplicationLifetime singleViewFactoryApplicationLifetime)
        {
            singleViewFactoryApplicationLifetime.MainViewFactory = () => new MainView { DataContext = mainViewModel };
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleViewPlatform)
        {
            singleViewPlatform.MainView = new MainView
            {
                DataContext = mainViewModel
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void SetupTrayIcon(IClassicDesktopStyleApplicationLifetime desktop, MainViewModel mainViewModel)
    {
        try
        {
            var openItem = new NativeMenuItem("Open passX");
            openItem.Click += (_, _) => ShowMainWindow();

            var lockItem = new NativeMenuItem("Lock Vault");
            lockItem.Click += (_, _) => mainViewModel.LockCurrentVault();

            var exitItem = new NativeMenuItem("Exit passX");
            exitItem.Click += (_, _) =>
            {
                _isExplicitExit = true;
                mainViewModel.Dispose();
                DisposeTrayIcon();
                desktop.Shutdown();
            };

            var menu = new NativeMenu();
            menu.Items.Add(openItem);
            menu.Items.Add(lockItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(exitItem);

            using var iconStream = AssetLoader.Open(new Uri("avares://passX/Assets/main-logo.png"));
            _trayIcon = new TrayIcon
            {
                Icon = new WindowIcon(iconStream),
                ToolTipText = "passX",
                Menu = menu,
                IsVisible = true
            };
            _trayIcon.Clicked += (_, _) => ShowMainWindow();

            TrayIcon.SetIcons(this, [_trayIcon]);
        }
        catch
        {
        }
    }

    private void DisposeTrayIcon()
    {
        if (_trayIcon is null)
        {
            return;
        }

        _trayIcon.IsVisible = false;
        _trayIcon.Dispose();
        _trayIcon = null;
    }
}
