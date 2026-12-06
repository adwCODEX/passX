using passX.Core.Integration;
using passX.Core.Vault;
using Xunit;

namespace passX.Tests.Integration;

public sealed class DesktopCredentialMatcherTests : IDisposable
{
    private static readonly KdfParameters FastTestKdf = new(MemorySizeKiB: 1024, Iterations: 1, DegreeOfParallelism: 1);
    private readonly string _tempDir;

    public DesktopCredentialMatcherTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "passX-desktop-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void FindMatchesForApp_RanksExactProcessMatchFirst_AndIgnoresStopWords()
    {
        VaultEntry[] entries =
        [
            new() { Title = "Spotify", Username = "music@example.com", Password = "p1" },
            new() { Title = "Discord", Username = "chat@example.com", Password = "p2" },
            new() { Title = "Other Login", Username = "x", Password = "p3" }
        ];

        IReadOnlyList<VaultEntry> matches = DesktopCredentialMatcher.FindMatchesForApp(
            entries,
            appName: "Discord.exe",
            windowTitle: "Sign in - Discord");

        VaultEntry best = Assert.Single(matches);
        Assert.Equal("Discord", best.Title);
    }

    [Fact]
    public async Task SaveDesktopCredentialAsync_UpdatesExistingTitleAndUsernameInsteadOfDuplicating()
    {
        string path = Path.Combine(_tempDir, "desktop.passx");
        using (VaultSession session = await VaultService.CreateAsync(path, "master", FastTestKdf))
        {
            await DesktopCredentialMatcher.SaveDesktopCredentialAsync(session, "Steam", "gamer", "old-pw");
            await DesktopCredentialMatcher.SaveDesktopCredentialAsync(session, "Steam", "gamer", "new-pw");

            VaultEntry entry = Assert.Single(session.Entries);
            Assert.Equal("new-pw", entry.Password);
            Assert.Equal("Desktop", entry.Category);
        }

        using VaultSession reopened = await VaultService.UnlockAsync(path, "master");
        VaultEntry persisted = Assert.Single(reopened.Entries);
        Assert.Equal("Steam", persisted.Title);
        Assert.Equal("gamer", persisted.Username);
        Assert.Equal("new-pw", persisted.Password);
    }
}
