using System.Security.Cryptography;

namespace passX.Core.Vault;

public sealed class VaultSession : IDisposable
{
    private readonly byte[] _key;
    private readonly byte[] _salt;
    private readonly VaultData _data;
    private bool _isLocked;

    internal VaultSession(
        string filePath,
        byte[] key,
        byte[] salt,
        KdfParameters kdfParameters,
        VaultData data)
    {
        FilePath = Path.GetFullPath(filePath);
        _key = key;
        _salt = salt;
        KdfParameters = kdfParameters;
        _data = data;
    }

    public string FilePath { get; private set; }
    public KdfParameters KdfParameters { get; private set; }
    public bool IsLocked => _isLocked;

    public IReadOnlyList<VaultEntry> Entries
    {
        get
        {
            EnsureUnlocked();
            return _data.Entries.AsReadOnly();
        }
    }

    internal ReadOnlySpan<byte> KeyForTesting => _key;

    public void AddEntry(VaultEntry entry)
    {
        EnsureUnlocked();
        ArgumentNullException.ThrowIfNull(entry);

        DateTimeOffset now = DateTimeOffset.UtcNow;
        VaultEntry normalized = entry with
        {
            Id = entry.Id == Guid.Empty ? Guid.NewGuid() : entry.Id,
            CreatedUtc = entry.CreatedUtc == default ? now : entry.CreatedUtc,
            UpdatedUtc = now
        };

        _data.Entries.Add(normalized);
        _data.UpdatedUtc = now;
    }

    public bool UpdateEntry(VaultEntry updatedEntry)
    {
        EnsureUnlocked();
        ArgumentNullException.ThrowIfNull(updatedEntry);

        int index = _data.Entries.FindIndex(e => e.Id == updatedEntry.Id);
        if (index < 0)
        {
            return false;
        }

        DateTimeOffset now = DateTimeOffset.UtcNow;
        VaultEntry existing = _data.Entries[index];
        _data.Entries[index] = updatedEntry with
        {
            CreatedUtc = existing.CreatedUtc,
            UpdatedUtc = now
        };
        _data.UpdatedUtc = now;
        return true;
    }

    public bool RemoveEntry(Guid entryId)
    {
        EnsureUnlocked();
        int removed = _data.Entries.RemoveAll(e => e.Id == entryId);
        if (removed > 0)
        {
            _data.UpdatedUtc = DateTimeOffset.UtcNow;
            return true;
        }

        return false;
    }

    public VaultEntry? FindById(Guid entryId)
    {
        EnsureUnlocked();
        return _data.Entries.FirstOrDefault(e => e.Id == entryId);
    }

    public async Task SaveAsync(CancellationToken cancellationToken = default)
    {
        EnsureUnlocked();
        byte[] encrypted = VaultFileFormat.SerializeAndEncrypt(_data, _key, KdfParameters, _salt);
        await AtomicFileWriter.WriteAllBytesAtomicAsync(FilePath, encrypted, cancellationToken).ConfigureAwait(false);
    }

    public async Task ExportAsync(string destinationPath, CancellationToken cancellationToken = default)
    {
        EnsureUnlocked();
        byte[] encrypted = VaultFileFormat.SerializeAndEncrypt(_data, _key, KdfParameters, _salt);
        await AtomicFileWriter.WriteAllBytesAtomicAsync(destinationPath, encrypted, cancellationToken).ConfigureAwait(false);
    }

    public async Task ChangeMasterPasswordAsync(
        string newMasterPassword,
        KdfParameters? newKdfParameters = null,
        CancellationToken cancellationToken = default)
    {
        EnsureUnlocked();
        if (string.IsNullOrEmpty(newMasterPassword))
        {
            throw new ArgumentException("New master password cannot be empty.", nameof(newMasterPassword));
        }

        KdfParameters targetKdf = newKdfParameters ?? KdfParameters;
        targetKdf.Validate();

        byte[] newSalt = VaultCrypto.GenerateSalt();
        byte[] newKey = VaultCrypto.DeriveKey(newMasterPassword.AsSpan(), newSalt, targetKdf);

        try
        {
            byte[] encrypted = VaultFileFormat.SerializeAndEncrypt(_data, newKey, targetKdf, newSalt);
            await AtomicFileWriter.WriteAllBytesAtomicAsync(FilePath, encrypted, cancellationToken).ConfigureAwait(false);

            CryptographicOperations.ZeroMemory(_key);
            CryptographicOperations.ZeroMemory(_salt);
            newKey.CopyTo(_key, 0);
            newSalt.CopyTo(_salt, 0);
            KdfParameters = targetKdf;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(newKey);
            CryptographicOperations.ZeroMemory(newSalt);
        }
    }

    public void Lock()
    {
        if (_isLocked)
        {
            return;
        }

        _isLocked = true;
        CryptographicOperations.ZeroMemory(_key);
        CryptographicOperations.ZeroMemory(_salt);
        _data.Entries.Clear();
    }

    public void Dispose() => Lock();

    private void EnsureUnlocked()
    {
        if (_isLocked)
        {
            throw new VaultLockedException();
        }
    }
}
