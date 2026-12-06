using System.Security.Cryptography;

namespace passX.Core.Vault;

public static class VaultService
{
    public static async Task<VaultSession> CreateAsync(
        string filePath,
        string masterPassword,
        KdfParameters? kdfParameters = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("Vault file path cannot be empty.", nameof(filePath));
        }

        if (string.IsNullOrEmpty(masterPassword))
        {
            throw new ArgumentException("Master password cannot be empty.", nameof(masterPassword));
        }

        KdfParameters parameters = kdfParameters ?? KdfParameters.InteractiveDefault;
        parameters.Validate();

        byte[] salt = VaultCrypto.GenerateSalt();
        byte[] key = VaultCrypto.DeriveKey(masterPassword.AsSpan(), salt, parameters);
        var vaultData = new VaultData();

        var session = new VaultSession(filePath, key, salt, parameters, vaultData);
        try
        {
            await session.SaveAsync(cancellationToken).ConfigureAwait(false);
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    public static async Task<VaultSession> UnlockAsync(
        string filePath,
        string masterPassword,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("Vault file path cannot be empty.", nameof(filePath));
        }

        if (string.IsNullOrEmpty(masterPassword))
        {
            throw new VaultAuthenticationException("Master password cannot be empty.");
        }

        byte[] fileBytes = await File.ReadAllBytesAsync(filePath, cancellationToken).ConfigureAwait(false);
        VaultFileFormat.ParsedHeader header = VaultFileFormat.ParseHeader(fileBytes);
        byte[] key = VaultCrypto.DeriveKey(masterPassword.AsSpan(), header.Salt, header.KdfParameters);

        try
        {
            VaultData vaultData = VaultFileFormat.DecryptAndDeserialize(fileBytes, key);
            return new VaultSession(filePath, key, header.Salt, header.KdfParameters, vaultData);
        }
        catch
        {
            CryptographicOperations.ZeroMemory(key);
            throw;
        }
    }

    public static async Task<int> ImportEntriesAsync(
        string sourceFilePath,
        string sourceMasterPassword,
        VaultSession targetSession,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(targetSession);

        using VaultSession sourceSession = await UnlockAsync(sourceFilePath, sourceMasterPassword, cancellationToken)
            .ConfigureAwait(false);

        int importedCount = 0;
        foreach (VaultEntry entry in sourceSession.Entries)
        {
            targetSession.AddEntry(entry with { Id = Guid.NewGuid() });
            importedCount++;
        }

        if (importedCount > 0)
        {
            await targetSession.SaveAsync(cancellationToken).ConfigureAwait(false);
        }

        return importedCount;
    }
}
