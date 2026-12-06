using System.Security.Cryptography;

namespace passX.Core.Passwords;

public static class PasswordSuggester
{
    public const int DefaultSuggestionCount = 1;

    public static IReadOnlyList<PasswordSuggestion> Suggest(
        PasswordPolicy policy,
        int count = DefaultSuggestionCount)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (count < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "Suggestion count must be at least 1.");
        }

        PasswordPolicyValidator.ThrowIfInvalid(policy);

        CharacterPools pools = CharacterPools.FromPolicy(policy);
        List<PasswordSuggestion> suggestions = new(count);
        HashSet<string> seen = new(StringComparer.Ordinal);

        const int maxTotalAttempts = 400;
        int attempts = 0;

        while (suggestions.Count < count && attempts < maxTotalAttempts)
        {
            attempts++;

            string candidate = policy.UsePassphrase
                ? GeneratePassphrase(policy)
                : GenerateCharacterPassword(policy, pools);

            if (ContainsForbiddenSubstring(candidate, policy.ForbiddenSubstrings))
            {
                continue;
            }

            if (!seen.Add(candidate))
            {
                continue;
            }

            double entropyBits = EntropyCalculator.EstimateGeneratedEntropyBits(policy, candidate.Length);
            PasswordStrength strength = EntropyCalculator.ClassifyStrength(entropyBits);
            IReadOnlyList<string> warnings = EntropyCalculator.CollectWeakPolicyWarnings(policy, entropyBits);

            suggestions.Add(new PasswordSuggestion(candidate, entropyBits, strength, warnings));
        }

        if (suggestions.Count < count)
        {
            throw new InvalidOperationException(
                $"Unable to generate {count} distinct passwords satisfying the policy constraints within {maxTotalAttempts} attempts.");
        }

        return suggestions;
    }

    private static string GenerateCharacterPassword(PasswordPolicy policy, CharacterPools pools)
    {
        int requiredCount = policy.MinUppercase + policy.MinLowercase + policy.MinDigits + policy.MinSymbols;
        int effectiveMinLength = Math.Max(policy.MinLength, requiredCount);
        int targetLength = effectiveMinLength == policy.MaxLength
            ? effectiveMinLength
            : RandomNumberGenerator.GetInt32(effectiveMinLength, policy.MaxLength + 1);

        char[] buffer = new char[targetLength];
        try
        {
            int index = 0;

            index = FillRequired(buffer, index, pools.Uppercase, policy.MinUppercase);
            index = FillRequired(buffer, index, pools.Lowercase, policy.MinLowercase);
            index = FillRequired(buffer, index, pools.Digits, policy.MinDigits);
            index = FillRequired(buffer, index, pools.Symbols, policy.MinSymbols);

            while (index < buffer.Length)
            {
                buffer[index++] = PickRandomChar(pools.Combined);
            }

            FisherYatesShuffle(buffer.AsSpan());
            return new string(buffer);
        }
        finally
        {
            Array.Clear(buffer);
        }
    }

    private static int FillRequired(char[] buffer, int startIndex, string pool, int count)
    {
        for (int i = 0; i < count; i++)
        {
            buffer[startIndex++] = PickRandomChar(pool);
        }

        return startIndex;
    }

    private static char PickRandomChar(string pool) =>
        pool[RandomNumberGenerator.GetInt32(0, pool.Length)];

    private static string GeneratePassphrase(PasswordPolicy policy)
    {
        IReadOnlyList<string> words = WordList.Words;
        string[] chosen = new string[policy.PassphraseWordCount];

        for (int i = 0; i < chosen.Length; i++)
        {
            string word = words[RandomNumberGenerator.GetInt32(0, words.Count)];
            if (policy.CapitalizePassphraseWords && word.Length > 0)
            {
                word = char.ToUpperInvariant(word[0]) + word[1..];
            }

            chosen[i] = word;
        }

        if (policy.IncludeDigitInPassphrase)
        {
            int targetWordIndex = RandomNumberGenerator.GetInt32(0, chosen.Length);
            int digit = RandomNumberGenerator.GetInt32(0, 10);
            chosen[targetWordIndex] += digit.ToString();
        }

        return string.Join(policy.PassphraseSeparator, chosen);
    }

    private static bool ContainsForbiddenSubstring(string candidate, IReadOnlyList<string> forbiddenSubstrings)
    {
        foreach (string forbidden in forbiddenSubstrings)
        {
            if (!string.IsNullOrEmpty(forbidden) &&
                candidate.Contains(forbidden, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static void FisherYatesShuffle(Span<char> buffer)
    {
        for (int i = buffer.Length - 1; i > 0; i--)
        {
            int j = RandomNumberGenerator.GetInt32(0, i + 1);
            (buffer[i], buffer[j]) = (buffer[j], buffer[i]);
        }
    }
}
