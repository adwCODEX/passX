using System.Security.Cryptography;
using System.Text;
using passX.Core.Vault;
using Xunit;

namespace passX.Tests.Vault;

public class VaultCryptoTests
{
    private static readonly KdfParameters FastTestKdf = new(MemorySizeKiB: 1024, Iterations: 1, DegreeOfParallelism: 1);

    [Fact]
    public void DeriveKey_SamePasswordAndSalt_IsDeterministic()
    {
        byte[] salt = VaultCrypto.GenerateSalt();

        byte[] key1 = VaultCrypto.DeriveKey("correct-horse-battery-staple", salt, FastTestKdf);
        byte[] key2 = VaultCrypto.DeriveKey("correct-horse-battery-staple", salt, FastTestKdf);

        try
        {
            Assert.Equal(VaultCrypto.KeySizeBytes, key1.Length);
            Assert.Equal(key1, key2);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key1);
            CryptographicOperations.ZeroMemory(key2);
        }
    }

    [Fact]
    public void DeriveKey_DifferentSalts_ProduceDifferentKeys()
    {
        byte[] salt1 = VaultCrypto.GenerateSalt();
        byte[] salt2 = VaultCrypto.GenerateSalt();

        byte[] key1 = VaultCrypto.DeriveKey("my-master-password", salt1, FastTestKdf);
        byte[] key2 = VaultCrypto.DeriveKey("my-master-password", salt2, FastTestKdf);

        try
        {
            Assert.NotEqual(key1, key2);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key1);
            CryptographicOperations.ZeroMemory(key2);
        }
    }

    [Fact]
    public void DeriveKey_InvalidKdfBounds_ThrowsVaultFormatException()
    {
        byte[] salt = VaultCrypto.GenerateSalt();
        var excessiveMemory = new KdfParameters(MemorySizeKiB: 2_000_000, Iterations: 1, DegreeOfParallelism: 1);

        Assert.Throws<VaultFormatException>(() => VaultCrypto.DeriveKey("secret", salt, excessiveMemory));
    }

    [Fact]
    public void EncryptDecrypt_RoundTrips_AndRejectsTamperedAad()
    {
        byte[] key = RandomNumberGenerator.GetBytes(VaultCrypto.KeySizeBytes);
        byte[] plaintext = Encoding.UTF8.GetBytes("{\"secret\":\"hello-passX\"}");
        byte[] aad = Encoding.UTF8.GetBytes("PASSX-HEADER-AAD");
        byte[] nonce = new byte[VaultCrypto.NonceSizeBytes];
        byte[] tag = new byte[VaultCrypto.TagSizeBytes];
        byte[] ciphertext = new byte[plaintext.Length];

        try
        {
            VaultCrypto.Encrypt(plaintext, key, aad, nonce, tag, ciphertext);
            byte[] decrypted = VaultCrypto.Decrypt(ciphertext, key, nonce, tag, aad);
            Assert.Equal(plaintext, decrypted);

            byte[] tamperedAad = (byte[])aad.Clone();
            tamperedAad[0] ^= 0xFF;
            Assert.Throws<VaultAuthenticationException>(() =>
                VaultCrypto.Decrypt(ciphertext, key, nonce, tag, tamperedAad));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }
}
