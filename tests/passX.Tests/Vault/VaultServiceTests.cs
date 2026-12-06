using System.Text;
using passX.Core.Vault;
using Xunit;

namespace passX.Tests.Vault;

public sealed class VaultServiceTests : IDisposable
{
    private static readonly KdfParameters FastTestKdf = new(MemorySizeKiB: 1024, Iterations: 1, DegreeOfParallelism: 1);
    private readonly string _tempDir;

    public VaultServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "passX-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private string GetVaultPath(string name = "vault.passx") => Path.Combine(_tempDir, name);

    [Fact]
    public async Task CreateSaveUnlock_RoundTripsVaultEntries()
    {
        string path = GetVaultPath();
        const string master = "S3cure!Master#Pass2026";

        Guid entryId;
        using (VaultSession session = await VaultService.CreateAsync(path, master, FastTestKdf))
        {
            var entry = new VaultEntry
            {
                Title = "GitHub",
                Username = "alice",
                Password = "gh-super-secret-password!",
                Url = "https://github.com",
                Category = "Dev",
                Notes = "2FA enabled"
            };
            session.AddEntry(entry);
            entryId = session.Entries[0].Id;

            await session.SaveAsync();
        }

        using VaultSession unlocked = await VaultService.UnlockAsync(path, master);
        VaultEntry loaded = Assert.Single(unlocked.Entries);
        Assert.Equal(entryId, loaded.Id);
        Assert.Equal("GitHub", loaded.Title);
        Assert.Equal("alice", loaded.Username);
        Assert.Equal("gh-super-secret-password!", loaded.Password);
        Assert.Equal("Dev", loaded.Category);

        Assert.True(unlocked.UpdateEntry(loaded with { Username = "alice-updated" }));
        Assert.Equal("alice-updated", unlocked.FindById(entryId)?.Username);
        Assert.True(unlocked.RemoveEntry(entryId));
        Assert.Empty(unlocked.Entries);
    }

    [Fact]
    public async Task VaultFile_NeverContainsPlaintextMasterOrEntrySecret()
    {
        string path = GetVaultPath();
        const string master = "UniqueMasterPhrase#987";
        const string secret = "UniqueEntrySecret$654";

        using (VaultSession session = await VaultService.CreateAsync(path, master, FastTestKdf))
        {
            session.AddEntry(new VaultEntry { Title = "Bank", Password = secret });
            await session.SaveAsync();
        }

        byte[] rawBytes = await File.ReadAllBytesAsync(path);
        Assert.Equal("PASSX"u8.ToArray(), rawBytes[..5]);

        string rawAscii = Encoding.UTF8.GetString(rawBytes);
        Assert.DoesNotContain(master, rawAscii, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, rawAscii, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unlock_WrongMasterPassword_ThrowsVaultAuthenticationException()
    {
        string path = GetVaultPath();
        using (await VaultService.CreateAsync(path, "correct-password", FastTestKdf)) { }

        await Assert.ThrowsAsync<VaultAuthenticationException>(() =>
            VaultService.UnlockAsync(path, "wrong-password"));
    }

    [Fact]
    public async Task Unlock_TamperedCiphertext_ThrowsVaultAuthenticationException()
    {
        string path = GetVaultPath();
        using (VaultSession session = await VaultService.CreateAsync(path, "master-pass", FastTestKdf))
        {
            session.AddEntry(new VaultEntry { Title = "Email", Password = "p@ssword" });
            await session.SaveAsync();
        }

        byte[] bytes = await File.ReadAllBytesAsync(path);
        bytes[^1] ^= 0x01;
        await File.WriteAllBytesAsync(path, bytes);

        await Assert.ThrowsAsync<VaultAuthenticationException>(() =>
            VaultService.UnlockAsync(path, "master-pass"));
    }

    [Fact]
    public async Task Unlock_TamperedTag_ThrowsVaultAuthenticationException()
    {
        string path = GetVaultPath();
        using (await VaultService.CreateAsync(path, "master-pass", FastTestKdf)) { }

        byte[] bytes = await File.ReadAllBytesAsync(path);
        bytes[VaultFileFormat.HeaderSizeBytes] ^= 0x80;
        await File.WriteAllBytesAsync(path, bytes);

        await Assert.ThrowsAsync<VaultAuthenticationException>(() =>
            VaultService.UnlockAsync(path, "master-pass"));
    }

    [Fact]
    public async Task Unlock_TamperedHeaderKdfParameter_ThrowsVaultAuthenticationException()
    {
        string path = GetVaultPath();
        using (await VaultService.CreateAsync(path, "master-pass", FastTestKdf)) { }

        byte[] bytes = await File.ReadAllBytesAsync(path);
        bytes[6] ^= 0x01;
        await File.WriteAllBytesAsync(path, bytes);

        await Assert.ThrowsAsync<VaultAuthenticationException>(() =>
            VaultService.UnlockAsync(path, "master-pass"));
    }

    [Fact]
    public async Task Unlock_InvalidMagicOrTruncatedFile_ThrowsVaultFormatException()
    {
        string badMagicPath = GetVaultPath("bad-magic.passx");
        byte[] garbage = new byte[128];
        await File.WriteAllBytesAsync(badMagicPath, garbage);
        await Assert.ThrowsAsync<VaultFormatException>(() => VaultService.UnlockAsync(badMagicPath, "pw"));

        string truncatedPath = GetVaultPath("short.passx");
        await File.WriteAllBytesAsync(truncatedPath, "PASSX\x01"u8.ToArray());
        await Assert.ThrowsAsync<VaultFormatException>(() => VaultService.UnlockAsync(truncatedPath, "pw"));
    }

    [Fact]
    public async Task Save_GeneratesFreshRandomNonceOnEverySave()
    {
        string path = GetVaultPath();
        using VaultSession session = await VaultService.CreateAsync(path, "master-pass", FastTestKdf);

        byte[] firstBytes = await File.ReadAllBytesAsync(path);
        byte[] firstSalt = firstBytes[18..34];
        byte[] firstNonce = firstBytes[34..46];

        session.AddEntry(new VaultEntry { Title = "Entry 1", Password = "secret" });
        await session.SaveAsync();

        byte[] secondBytes = await File.ReadAllBytesAsync(path);
        byte[] secondSalt = secondBytes[18..34];
        byte[] secondNonce = secondBytes[34..46];

        Assert.Equal(firstSalt, secondSalt);
        Assert.NotEqual(firstNonce, secondNonce);
    }

    [Fact]
    public async Task Lock_ZeroesDerivedKeyInMemory_AndBlocksSubsequentAccess()
    {
        string path = GetVaultPath();
        using VaultSession session = await VaultService.CreateAsync(path, "master-pass", FastTestKdf);
        session.AddEntry(new VaultEntry { Title = "Test", Password = "secret" });

        byte[] beforeLock = session.KeyForTesting.ToArray();
        Assert.Contains(beforeLock, b => b != 0);

        session.Lock();

        Assert.True(session.IsLocked);
        Assert.All(session.KeyForTesting.ToArray(), b => Assert.Equal(0, b));
        Assert.Throws<VaultLockedException>(() => session.Entries);
    }

    [Fact]
    public async Task AtomicSave_LeavesNoTemporaryFilesBehind()
    {
        string path = GetVaultPath("atomic.passx");
        using VaultSession session = await VaultService.CreateAsync(path, "master-pass", FastTestKdf);
        session.AddEntry(new VaultEntry { Title = "One", Password = "1" });
        await session.SaveAsync();
        session.AddEntry(new VaultEntry { Title = "Two", Password = "2" });
        await session.SaveAsync();

        string[] files = Directory.GetFiles(_tempDir);
        Assert.Single(files);
        Assert.Equal(path, files[0]);
    }

    [Fact]
    public async Task ExportAndImport_CopiesEntriesAcrossVaults()
    {
        string sourcePath = GetVaultPath("source.passx");
        string exportedPath = GetVaultPath("exported.passx");
        string targetPath = GetVaultPath("target.passx");

        using (VaultSession source = await VaultService.CreateAsync(sourcePath, "source-pw", FastTestKdf))
        {
            source.AddEntry(new VaultEntry { Title = "Imported Account", Username = "u", Password = "p" });
            await source.SaveAsync();
            await source.ExportAsync(exportedPath);
        }

        using (VaultSession target = await VaultService.CreateAsync(targetPath, "target-pw", FastTestKdf))
        {
            int count = await VaultService.ImportEntriesAsync(exportedPath, "source-pw", target);
            Assert.Equal(1, count);
            Assert.Single(target.Entries);
            Assert.Equal("Imported Account", target.Entries[0].Title);
        }
    }

    [Fact]
    public async Task ChangeMasterPassword_RotatesKeyAndRejectsOldPassword()
    {
        string path = GetVaultPath("rekey.passx");
        using (VaultSession session = await VaultService.CreateAsync(path, "old-pw", FastTestKdf))
        {
            session.AddEntry(new VaultEntry { Title = "Note", Password = "value" });
            await session.SaveAsync();
            await session.ChangeMasterPasswordAsync("new-pw");
        }

        await Assert.ThrowsAsync<VaultAuthenticationException>(() =>
            VaultService.UnlockAsync(path, "old-pw"));

        using VaultSession reopened = await VaultService.UnlockAsync(path, "new-pw");
        VaultEntry entry = Assert.Single(reopened.Entries);
        Assert.Equal("value", entry.Password);
    }
}
