using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using passX.Core.Integration;

namespace passX.Desktop.Bridge;

internal static class NativeMessagingHost
{
    public static bool IsNativeHostInvocation(string[] args)
    {
        foreach (string arg in args)
        {
            if (string.Equals(arg, "--native-host", StringComparison.OrdinalIgnoreCase) ||
                arg.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase) ||
                arg.StartsWith("extension://", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        await using Stream stdin = Console.OpenStandardInput();
        await using Stream stdout = Console.OpenStandardOutput();

        while (!cancellationToken.IsCancellationRequested)
        {
            byte[]? requestBytes;
            try
            {
                requestBytes = await NativeMessagingFraming.ReadFrameAsync(stdin, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
            {
                byte[] err = SerializeFail("invalid_frame", ex.Message);
                await NativeMessagingFraming.WriteFrameAsync(stdout, err, cancellationToken).ConfigureAwait(false);
                return 1;
            }

            if (requestBytes is null)
            {
                return 0;
            }

            byte[] responseBytes = await ForwardToDesktopAsync(requestBytes, cancellationToken).ConfigureAwait(false);
            await NativeMessagingFraming.WriteFrameAsync(stdout, responseBytes, cancellationToken).ConfigureAwait(false);
        }

        return 0;
    }

    private static async Task<byte[]> ForwardToDesktopAsync(
        byte[] requestBytes,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var client = new NamedPipeClientStream(
                ".",
                BridgePipeConstants.PipeName,
                PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

            await client.ConnectAsync(timeout: 1500, cancellationToken).ConfigureAwait(false);

            await NativeMessagingFraming.WriteFrameAsync(client, requestBytes, cancellationToken).ConfigureAwait(false);
            byte[]? response = await NativeMessagingFraming.ReadFrameAsync(client, cancellationToken).ConfigureAwait(false);

            return response ?? SerializeFail("empty_response", "passX Desktop closed the bridge connection.");
        }
        catch (UnauthorizedAccessException)
        {
            return SerializeFail(
                "pipe_access_denied",
                "Access denied to passX Desktop pipe. Launch passX Desktop as your normal user (not Administrator).");
        }
        catch (TimeoutException)
        {
            TryAutoLaunchDesktopApp();
            return SerializeFail(
                "desktop_not_running",
                "Launched passX — enter your master password once, then close to keep it running in the tray.");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            return SerializeFail("bridge_error", $"Bridge error: {ex.Message}");
        }
    }

    private static void TryAutoLaunchDesktopApp()
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
            {
                Process.Start(new ProcessStartInfo(exePath) { UseShellExecute = true });
            }
        }
        catch
        {
        }
    }

    private static byte[] SerializeFail(string code, string message) =>
        JsonSerializer.SerializeToUtf8Bytes(BridgeResponse.Fail(code, message), VaultBridgeJson.Options);
}
