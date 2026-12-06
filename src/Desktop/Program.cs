using System;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using Avalonia;
using passX.Core.Integration;
using passX.Desktop.Automation;
using passX.Desktop.Bridge;
using passX.Services;

namespace passX.Desktop;

sealed class Program
{
    private const string SingleInstanceMutexName = @"Local\passX-SingleInstance";
    private static VaultBridgeServer? _bridgeServer;
    private static QuickAssistCoordinator? _quickAssist;

    [STAThread]
    public static int Main(string[] args)
    {
        if (NativeMessagingHost.IsNativeHostInvocation(args))
        {
            return NativeMessagingHost.RunAsync().GetAwaiter().GetResult();
        }

        bool startMinimized = args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));

        using var instanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool isPrimaryInstance);
        if (!isPrimaryInstance)
        {
            if (!startMinimized)
            {
                ActivateExistingInstance();
            }
            return 0;
        }

        App.StartMinimized = startMinimized;
        App.ConfigurePlatformServices(() => new AvaloniaPlatformServices(new WindowsStartupRegistrationService()));

        App.MainViewModelCreated += vm =>
        {
            _bridgeServer?.Dispose();
            _bridgeServer = new VaultBridgeServer(vm);

            _quickAssist?.Dispose();
            _quickAssist = new QuickAssistCoordinator(vm);
        };

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            return 0;
        }
        finally
        {
            _quickAssist?.Dispose();
            _quickAssist = null;
            _bridgeServer?.Dispose();
            _bridgeServer = null;
        }
    }

    private static void ActivateExistingInstance()
    {
        try
        {
            using var client = new NamedPipeClientStream(
                ".",
                BridgePipeConstants.PipeName,
                PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

            client.Connect(timeout: 1200);
            byte[] payload = Encoding.UTF8.GetBytes("""{"action":"activate"}""");
            NativeMessagingFraming.WriteFrameAsync(client, payload).GetAwaiter().GetResult();
            _ = NativeMessagingFraming.ReadFrameAsync(client).GetAwaiter().GetResult();
        }
        catch
        {
        }
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
