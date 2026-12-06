using System.Buffers.Binary;

namespace passX.Core.Integration;

public static class NativeMessagingFraming
{
    public const int MaxFrameBytes = 64 * 1024;

    public static async Task WriteFrameAsync(
        Stream destination,
        ReadOnlyMemory<byte> payload,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (payload.Length > MaxFrameBytes)
        {
            throw new InvalidOperationException($"Frame payload ({payload.Length} bytes) exceeds limit ({MaxFrameBytes}).");
        }

        byte[] lengthPrefix = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(lengthPrefix, payload.Length);

        await destination.WriteAsync(lengthPrefix, cancellationToken).ConfigureAwait(false);
        await destination.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public static async Task<byte[]?> ReadFrameAsync(
        Stream source,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        byte[] header = new byte[4];
        int totalRead = 0;

        while (totalRead < header.Length)
        {
            int read = await source.ReadAsync(header.AsMemory(totalRead, header.Length - totalRead), cancellationToken)
                .ConfigureAwait(false);

            if (read == 0)
            {
                if (totalRead == 0)
                {
                    return null;
                }

                throw new EndOfStreamException("Unexpected end of stream while reading Native Messaging frame header.");
            }

            totalRead += read;
        }

        int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length <= 0 || length > MaxFrameBytes)
        {
            throw new InvalidDataException(
                $"Invalid Native Messaging frame length ({length} bytes; allowed 1..{MaxFrameBytes}).");
        }

        byte[] payload = new byte[length];
        await source.ReadExactlyAsync(payload, cancellationToken).ConfigureAwait(false);
        return payload;
    }
}
