using System;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;
using passX.Core.Integration;
using passX.ViewModels;

namespace passX.Desktop.Bridge;

internal static class BridgePipeConstants
{
    public const string PipeName = "passX-native-bridge-v1";
}

internal sealed class VaultBridgeServer : IDisposable
{
    private readonly VaultBridgeHandler _handler;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _acceptLoopTask;
    private bool _disposed;

    public VaultBridgeServer(MainViewModel mainViewModel)
    {
        ArgumentNullException.ThrowIfNull(mainViewModel);
        _handler = new VaultBridgeHandler(
            () => mainViewModel.ActiveVaultSession,
            entry => mainViewModel.NotifyExternalEntrySaved(entry),
            () => App.ShowMainWindow(),
            () => mainViewModel.RecordUserActivity());

        _acceptLoopTask = Task.Run(() => AcceptLoopAsync(_cts.Token));
    }

    private async Task AcceptLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            NamedPipeServerStream? server = null;
            try
            {
                server = new NamedPipeServerStream(
                    BridgePipeConstants.PipeName,
                    PipeDirection.InOut,
                    maxNumberOfServerInstances: 4,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

                await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                _ = HandleClientAsync(server, cancellationToken);
                server = null;
            }
            catch (OperationCanceledException)
            {
                server?.Dispose();
                break;
            }
            catch
            {
                server?.Dispose();
                await Task.Delay(150, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken cancellationToken)
    {
        await using (pipe)
        {
            try
            {
                byte[]? requestBytes = await NativeMessagingFraming.ReadFrameAsync(pipe, cancellationToken)
                    .ConfigureAwait(false);
                if (requestBytes is null)
                {
                    return;
                }

                byte[] responseBytes = await _handler.HandleRawJsonAsync(requestBytes, cancellationToken)
                    .ConfigureAwait(false);

                await NativeMessagingFraming.WriteFrameAsync(pipe, responseBytes, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or EndOfStreamException or OperationCanceledException)
            {
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cts.Cancel();
        _cts.Dispose();
    }
}
