using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;

namespace passX.Core.Vault;

public static class VaultCrypto
{
    public const int SaltSizeBytes = 16;
    public const int KeySizeBytes = 32;
    public const int NonceSizeBytes = 12;
    public const int TagSizeBytes = 16;

    public static byte[] DeriveKey(
        ReadOnlySpan<char> masterPassword,
        ReadOnlySpan<byte> salt,
        KdfParameters parameters)
    {
        if (masterPassword.IsEmpty)
        {
            throw new ArgumentException("Master password cannot be empty.", nameof(masterPassword));
        }

        if (salt.Length != SaltSizeBytes)
        {
            throw new ArgumentException($"Salt must be exactly {SaltSizeBytes} bytes.", nameof(salt));
        }

        ArgumentNullException.ThrowIfNull(parameters);
        parameters.Validate();

        byte[] passwordBytes = new byte[Encoding.UTF8.GetByteCount(masterPassword)];
        try
        {
            Encoding.UTF8.GetBytes(masterPassword, passwordBytes);
            using var argon2 = new Argon2id(passwordBytes)
            {
                Salt = salt.ToArray(),
                MemorySize = parameters.MemorySizeKiB,
                Iterations = parameters.Iterations,
                DegreeOfParallelism = parameters.DegreeOfParallelism
            };

            return argon2.GetBytes(KeySizeBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
        }
    }

    public static byte[] GenerateSalt() => RandomNumberGenerator.GetBytes(SaltSizeBytes);

    public static void Encrypt(
        ReadOnlySpan<byte> plaintext,
        ReadOnlySpan<byte> key,
        ReadOnlySpan<byte> associatedData,
        Span<byte> nonceDestination,
        Span<byte> tagDestination,
        Span<byte> ciphertextDestination)
    {
        ValidateKeySize(key);
        if (nonceDestination.Length != NonceSizeBytes)
        {
            throw new ArgumentException($"Nonce must be {NonceSizeBytes} bytes.", nameof(nonceDestination));
        }

        if (tagDestination.Length != TagSizeBytes)
        {
            throw new ArgumentException($"Tag must be {TagSizeBytes} bytes.", nameof(tagDestination));
        }

        if (ciphertextDestination.Length != plaintext.Length)
        {
            throw new ArgumentException("Ciphertext buffer length must match plaintext length.", nameof(ciphertextDestination));
        }

        RandomNumberGenerator.Fill(nonceDestination);

        using var aes = new AesGcm(key, TagSizeBytes);
        aes.Encrypt(nonceDestination, plaintext, ciphertextDestination, tagDestination, associatedData);
    }

    public static byte[] Decrypt(
        ReadOnlySpan<byte> ciphertext,
        ReadOnlySpan<byte> key,
        ReadOnlySpan<byte> nonce,
        ReadOnlySpan<byte> tag,
        ReadOnlySpan<byte> associatedData)
    {
        ValidateKeySize(key);
        if (nonce.Length != NonceSizeBytes)
        {
            throw new VaultFormatException($"Invalid nonce length ({nonce.Length} bytes).");
        }

        if (tag.Length != TagSizeBytes)
        {
            throw new VaultFormatException($"Invalid tag length ({tag.Length} bytes).");
        }

        byte[] plaintext = new byte[ciphertext.Length];
        try
        {
            using var aes = new AesGcm(key, TagSizeBytes);
            aes.Decrypt(nonce, ciphertext, tag, plaintext, associatedData);
            return plaintext;
        }
        catch (AuthenticationTagMismatchException ex)
        {
            CryptographicOperations.ZeroMemory(plaintext);
            throw new VaultAuthenticationException(
                "Vault decryption failed: incorrect master password or tampered vault data.", ex);
        }
    }

    private static void ValidateKeySize(ReadOnlySpan<byte> key)
    {
        if (key.Length != KeySizeBytes)
        {
            throw new ArgumentException($"AES-256 key must be {KeySizeBytes} bytes.", nameof(key));
        }
    }
}
