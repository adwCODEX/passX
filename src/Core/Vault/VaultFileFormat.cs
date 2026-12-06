using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;

namespace passX.Core.Vault;

public static class VaultFileFormat
{
    public const byte CurrentVersion = 1;
    public const int MagicSizeBytes = 5;
    public const int HeaderSizeBytes =
        MagicSizeBytes + 1 + sizeof(int) * 3 + VaultCrypto.SaltSizeBytes + VaultCrypto.NonceSizeBytes;
    public const int MinimumFileSizeBytes = HeaderSizeBytes + VaultCrypto.TagSizeBytes + 2;

    private static ReadOnlySpan<byte> MagicBytes => "PASSX"u8;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public sealed record ParsedHeader(
        byte Version,
        KdfParameters KdfParameters,
        byte[] Salt,
        byte[] Nonce,
        byte[] Tag,
        int CiphertextOffset);

    public static byte[] SerializeAndEncrypt(
        VaultData vault,
        ReadOnlySpan<byte> key,
        KdfParameters kdfParameters,
        ReadOnlySpan<byte> salt)
    {
        ArgumentNullException.ThrowIfNull(vault);
        ArgumentNullException.ThrowIfNull(kdfParameters);
        kdfParameters.Validate();

        if (salt.Length != VaultCrypto.SaltSizeBytes)
        {
            throw new ArgumentException($"Salt must be {VaultCrypto.SaltSizeBytes} bytes.", nameof(salt));
        }

        byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(vault, JsonOptions);
        try
        {
            byte[] output = new byte[HeaderSizeBytes + VaultCrypto.TagSizeBytes + plaintext.Length];
            Span<byte> outputSpan = output.AsSpan();
            Span<byte> headerSpan = outputSpan[..HeaderSizeBytes];

            MagicBytes.CopyTo(headerSpan[..MagicSizeBytes]);
            headerSpan[5] = CurrentVersion;
            BinaryPrimitives.WriteInt32LittleEndian(headerSpan.Slice(6, 4), kdfParameters.MemorySizeKiB);
            BinaryPrimitives.WriteInt32LittleEndian(headerSpan.Slice(10, 4), kdfParameters.Iterations);
            BinaryPrimitives.WriteInt32LittleEndian(headerSpan.Slice(14, 4), kdfParameters.DegreeOfParallelism);
            salt.CopyTo(headerSpan.Slice(18, VaultCrypto.SaltSizeBytes));

            Span<byte> nonceSpan = headerSpan.Slice(34, VaultCrypto.NonceSizeBytes);
            Span<byte> tagSpan = outputSpan.Slice(HeaderSizeBytes, VaultCrypto.TagSizeBytes);
            Span<byte> ciphertextSpan = outputSpan[(HeaderSizeBytes + VaultCrypto.TagSizeBytes)..];

            RandomNumberGenerator.Fill(nonceSpan);
            using var aes = new AesGcm(key, VaultCrypto.TagSizeBytes);
            aes.Encrypt(nonceSpan, plaintext, ciphertextSpan, tagSpan, associatedData: headerSpan);

            return output;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public static ParsedHeader ParseHeader(ReadOnlySpan<byte> fileBytes)
    {
        if (fileBytes.Length < MinimumFileSizeBytes)
        {
            throw new VaultFormatException(
                $"File is too small ({fileBytes.Length} bytes) to be a valid .passx vault.");
        }

        if (!fileBytes[..MagicSizeBytes].SequenceEqual(MagicBytes))
        {
            throw new VaultFormatException("Invalid vault file: missing PASSX magic header.");
        }

        byte version = fileBytes[5];
        if (version != CurrentVersion)
        {
            throw new VaultFormatException($"Unsupported .passx format version: {version}.");
        }

        int memorySizeKiB = BinaryPrimitives.ReadInt32LittleEndian(fileBytes.Slice(6, 4));
        int iterations = BinaryPrimitives.ReadInt32LittleEndian(fileBytes.Slice(10, 4));
        int parallelism = BinaryPrimitives.ReadInt32LittleEndian(fileBytes.Slice(14, 4));

        var kdfParameters = new KdfParameters(memorySizeKiB, iterations, parallelism);
        kdfParameters.Validate();

        byte[] salt = fileBytes.Slice(18, VaultCrypto.SaltSizeBytes).ToArray();
        byte[] nonce = fileBytes.Slice(34, VaultCrypto.NonceSizeBytes).ToArray();
        byte[] tag = fileBytes.Slice(HeaderSizeBytes, VaultCrypto.TagSizeBytes).ToArray();

        return new ParsedHeader(
            version,
            kdfParameters,
            salt,
            nonce,
            tag,
            HeaderSizeBytes + VaultCrypto.TagSizeBytes);
    }

    public static VaultData DecryptAndDeserialize(ReadOnlySpan<byte> fileBytes, ReadOnlySpan<byte> key)
    {
        ParsedHeader header = ParseHeader(fileBytes);
        ReadOnlySpan<byte> associatedData = fileBytes[..HeaderSizeBytes];
        ReadOnlySpan<byte> ciphertext = fileBytes[header.CiphertextOffset..];

        byte[] plaintext = VaultCrypto.Decrypt(ciphertext, key, header.Nonce, header.Tag, associatedData);
        try
        {
            VaultData? vault = JsonSerializer.Deserialize<VaultData>(plaintext, JsonOptions);
            return vault ?? throw new VaultFormatException("Decrypted vault payload was null.");
        }
        catch (JsonException ex)
        {
            throw new VaultFormatException("Decrypted vault payload is not valid JSON.", ex);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }
}
