using passX.Core.Vault;

namespace passX.Core.Integration;

public static class DesktopCredentialMatcher
{
    public static IReadOnlyList<VaultEntry> FindMatchesForApp(
        IEnumerable<VaultEntry> entries,
        string? appName,
        string? windowTitle)
    {
        ArgumentNullException.ThrowIfNull(entries);

        string normalizedApp = NormalizeAppToken(appName);
        string[] titleTokens = ExtractMeaningfulTokens(windowTitle);

        if (string.IsNullOrEmpty(normalizedApp) && titleTokens.Length == 0)
        {
            return [];
        }

        List<(VaultEntry Entry, int Score)> scored = [];
        foreach (VaultEntry entry in entries)
        {
            int score = ScoreEntry(entry, normalizedApp, titleTokens);
            if (score > 0)
            {
                scored.Add((entry, score));
            }
        }

        return scored
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Entry.Title, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Entry)
            .ToList();
    }

    public static async Task<VaultEntry> SaveDesktopCredentialAsync(
        VaultSession session,
        string title,
        string username,
        string password,
        string category = "Desktop",
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (string.IsNullOrWhiteSpace(password))
        {
            throw new ArgumentException("Password cannot be empty.", nameof(password));
        }

        string effectiveTitle = string.IsNullOrWhiteSpace(title) ? "Desktop App" : title.Trim();
        string effectiveUser = username.Trim();
        string effectiveCategory = string.IsNullOrWhiteSpace(category) ? "Desktop" : category.Trim();

        VaultEntry? existing = session.Entries.FirstOrDefault(e =>
            string.Equals(e.Title, effectiveTitle, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(e.Username, effectiveUser, StringComparison.OrdinalIgnoreCase));

        VaultEntry saved;
        if (existing is not null)
        {
            saved = existing with
            {
                Password = password,
                Category = effectiveCategory
            };
            session.UpdateEntry(saved);
        }
        else
        {
            saved = new VaultEntry
            {
                Id = Guid.NewGuid(),
                Title = effectiveTitle,
                Username = effectiveUser,
                Password = password,
                Category = effectiveCategory
            };
            session.AddEntry(saved);
        }

        await session.SaveAsync(cancellationToken).ConfigureAwait(false);
        return saved;
    }

    private static int ScoreEntry(VaultEntry entry, string normalizedApp, string[] titleTokens)
    {
        int score = 0;
        string title = entry.Title ?? string.Empty;
        string url = entry.Url ?? string.Empty;

        if (!string.IsNullOrEmpty(normalizedApp))
        {
            if (string.Equals(title, normalizedApp, StringComparison.OrdinalIgnoreCase)) score += 100;
            else if (title.Contains(normalizedApp, StringComparison.OrdinalIgnoreCase)) score += 60;
            else if (url.Contains(normalizedApp, StringComparison.OrdinalIgnoreCase)) score += 40;
        }

        foreach (string token in titleTokens)
        {
            if (title.Contains(token, StringComparison.OrdinalIgnoreCase)) score += 25;
            else if (url.Contains(token, StringComparison.OrdinalIgnoreCase)) score += 15;
        }

        return score;
    }

    private static string NormalizeAppToken(string? appName)
    {
        if (string.IsNullOrWhiteSpace(appName))
        {
            return string.Empty;
        }

        string trimmed = appName.Trim();
        if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[..^4];
        }

        return trimmed;
    }

    private static string[] ExtractMeaningfulTokens(string? windowTitle)
    {
        if (string.IsNullOrWhiteSpace(windowTitle))
        {
            return [];
        }

        HashSet<string> stopWords = new(StringComparer.OrdinalIgnoreCase)
        {
            "sign", "signin", "login", "log", "register", "signup", "password", "create",
            "account", "window", "dialog", "welcome", "app", "desktop", "the", "and", "for"
        };

        return windowTitle
            .Split([' ', '-', '|', ':', '/', '\\', '(', ')'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(t => t.Length >= 3 && !stopWords.Contains(t))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(5)
            .ToArray();
    }
}
