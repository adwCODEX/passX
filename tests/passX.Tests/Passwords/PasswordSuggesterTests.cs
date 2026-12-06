using passX.Core.Passwords;
using Xunit;

namespace passX.Tests.Passwords;

public class PasswordSuggesterTests
{
    [Fact]
    public void Suggest_DefaultPolicy_ReturnsSingleSuggestionWithMetrics()
    {
        IReadOnlyList<PasswordSuggestion> suggestions = PasswordSuggester.Suggest(new PasswordPolicy());

        PasswordSuggestion s = Assert.Single(suggestions);
        Assert.InRange(s.Password.Length, 16, 24);
        Assert.True(s.EntropyBits >= 80);
        Assert.True(s.Strength >= PasswordStrength.Strong);
        Assert.Empty(s.Warnings);
    }

    [Fact]
    public void Suggest_ExplicitCountFour_ReturnsFourDistinctSuggestions()
    {
        IReadOnlyList<PasswordSuggestion> suggestions = PasswordSuggester.Suggest(new PasswordPolicy(), count: 4);

        Assert.Equal(4, suggestions.Count);
        Assert.Equal(4, suggestions.Select(s => s.Password).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Suggest_RespectsMinimumCharacterCounts()
    {
        var policy = new PasswordPolicy
        {
            MinLength = 14,
            MaxLength = 14,
            MinUppercase = 3,
            MinLowercase = 4,
            MinDigits = 3,
            MinSymbols = 2,
            AllowedSymbols = "!@#$"
        };

        IReadOnlyList<PasswordSuggestion> suggestions = PasswordSuggester.Suggest(policy, count: 4);

        Assert.All(suggestions, s =>
        {
            Assert.Equal(14, s.Password.Length);
            Assert.True(s.Password.Count(char.IsUpper) >= 3);
            Assert.True(s.Password.Count(char.IsLower) >= 4);
            Assert.True(s.Password.Count(char.IsDigit) >= 3);
            Assert.True(s.Password.Count(c => "!@#$".Contains(c)) >= 2);
            Assert.All(s.Password, c =>
                Assert.True(char.IsLetterOrDigit(c) || "!@#$".Contains(c)));
        });
    }

    [Fact]
    public void Suggest_ExcludeAmbiguous_NeverContainsAmbiguousCharacters()
    {
        var policy = new PasswordPolicy
        {
            MinLength = 20,
            MaxLength = 20,
            ExcludeAmbiguous = true
        };

        IReadOnlyList<PasswordSuggestion> suggestions = PasswordSuggester.Suggest(policy, count: 4);

        Assert.All(suggestions, s =>
        {
            foreach (char ambiguous in PasswordPolicy.AmbiguousCharacters)
            {
                Assert.DoesNotContain(ambiguous, s.Password);
            }
        });
    }

    [Fact]
    public void Suggest_AvoidsForbiddenSubstringsCaseInsensitively()
    {
        var policy = new PasswordPolicy
        {
            MinLength = 10,
            MaxLength = 10,
            AllowUppercase = true,
            AllowLowercase = true,
            AllowDigits = false,
            AllowSymbols = false,
            MinUppercase = 1,
            MinLowercase = 1,
            MinDigits = 0,
            MinSymbols = 0,
            ForbiddenSubstrings = ["ab", "xy"]
        };

        IReadOnlyList<PasswordSuggestion> suggestions = PasswordSuggester.Suggest(policy, count: 4);

        Assert.All(suggestions, s =>
        {
            Assert.DoesNotContain("ab", s.Password, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("xy", s.Password, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void Suggest_PassphraseMode_GeneratesExpectedWordCountAndSeparator()
    {
        var policy = new PasswordPolicy
        {
            UsePassphrase = true,
            PassphraseWordCount = 5,
            PassphraseSeparator = "_",
            CapitalizePassphraseWords = true,
            IncludeDigitInPassphrase = true
        };

        IReadOnlyList<PasswordSuggestion> suggestions = PasswordSuggester.Suggest(policy, count: 4);

        Assert.Equal(4, suggestions.Count);
        Assert.Equal(4, suggestions.Select(s => s.Password).Distinct(StringComparer.Ordinal).Count());
        Assert.All(suggestions, s =>
        {
            string[] parts = s.Password.Split('_');
            Assert.Equal(5, parts.Length);
            Assert.All(parts, p => Assert.True(char.IsUpper(p[0])));
            Assert.Contains(s.Password, char.IsDigit);
        });
    }

    [Fact]
    public void Suggest_ContradictoryPolicy_ThrowsPasswordPolicyValidationException()
    {
        var policy = new PasswordPolicy
        {
            MinLength = 10,
            MaxLength = 5
        };

        var ex = Assert.Throws<PasswordPolicyValidationException>(() => PasswordSuggester.Suggest(policy));
        Assert.NotEmpty(ex.Errors);
    }

    [Fact]
    public void FisherYatesShuffle_PreservesCharactersAndPermutesPositions()
    {
        var firstSlotCounts = new Dictionary<char, int>
        {
            ['A'] = 0,
            ['B'] = 0,
            ['C'] = 0,
            ['D'] = 0
        };

        for (int i = 0; i < 400; i++)
        {
            char[] buffer = ['A', 'B', 'C', 'D'];
            PasswordSuggester.FisherYatesShuffle(buffer.AsSpan());

            Assert.Equal("ABCD", new string(buffer.Order().ToArray()));
            firstSlotCounts[buffer[0]]++;
        }

        Assert.All(firstSlotCounts.Values, count => Assert.True(count > 40));
    }
}
