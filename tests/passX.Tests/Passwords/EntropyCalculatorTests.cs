using passX.Core.Passwords;
using Xunit;

namespace passX.Tests.Passwords;

public class EntropyCalculatorTests
{
    [Fact]
    public void WordList_Contains512UniqueAlphabeticWords()
    {
        Assert.Equal(512, WordList.Words.Count);
        Assert.Equal(512, WordList.Words.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(WordList.Words, word => Assert.True(word.Length >= 4 && word.All(char.IsLetter)));
    }

    [Fact]
    public void EstimateGeneratedEntropyBits_MatchesExpectedPoolLogFormula()
    {
        var policy = new PasswordPolicy
        {
            AllowUppercase = true,
            AllowLowercase = false,
            AllowDigits = false,
            AllowSymbols = false,
            ExcludeAmbiguous = false
        };

        double entropy = EntropyCalculator.EstimateGeneratedEntropyBits(policy, length: 10);
        Assert.Equal(Math.Round(10 * Math.Log2(26), 1), entropy);
    }

    [Fact]
    public void EstimateGeneratedEntropyBits_PassphraseMode_AccountsForWordsAndDigit()
    {
        var policyWithoutDigit = new PasswordPolicy
        {
            UsePassphrase = true,
            PassphraseWordCount = 6,
            IncludeDigitInPassphrase = false
        };

        var policyWithDigit = policyWithoutDigit with { IncludeDigitInPassphrase = true };

        Assert.Equal(54.0, EntropyCalculator.EstimateGeneratedEntropyBits(policyWithoutDigit, 0));
        Assert.Equal(Math.Round(54.0 + Math.Log2(10), 1), EntropyCalculator.EstimateGeneratedEntropyBits(policyWithDigit, 0));
    }

    [Theory]
    [InlineData(20.0, PasswordStrength.VeryWeak)]
    [InlineData(45.0, PasswordStrength.Weak)]
    [InlineData(65.0, PasswordStrength.Fair)]
    [InlineData(85.0, PasswordStrength.Strong)]
    [InlineData(110.0, PasswordStrength.VeryStrong)]
    public void ClassifyStrength_MapsThresholdsAccurately(double entropyBits, PasswordStrength expected)
    {
        Assert.Equal(expected, EntropyCalculator.ClassifyStrength(entropyBits));
    }

    [Fact]
    public void CollectWeakPolicyWarnings_WarnsForShortSingleClassLowEntropyPolicy()
    {
        var weakPolicy = new PasswordPolicy
        {
            MinLength = 8,
            MaxLength = 8,
            AllowUppercase = false,
            AllowLowercase = true,
            AllowDigits = false,
            AllowSymbols = false,
            MinUppercase = 0,
            MinLowercase = 1,
            MinDigits = 0,
            MinSymbols = 0
        };

        double entropy = EntropyCalculator.EstimateGeneratedEntropyBits(weakPolicy, 8);
        IReadOnlyList<string> warnings = EntropyCalculator.CollectWeakPolicyWarnings(weakPolicy, entropy);

        Assert.True(warnings.Count >= 3);
    }

    [Fact]
    public void EstimatePasswordEntropyBits_EmptyReturnsZero_AndStrongReturnsHigher()
    {
        Assert.Equal(0, EntropyCalculator.EstimatePasswordEntropyBits(""));
        double weak = EntropyCalculator.EstimatePasswordEntropyBits("aaaaaaaaaaaa");
        double strong = EntropyCalculator.EstimatePasswordEntropyBits("Tr0ub4dor&Horse!92");
        Assert.True(strong > weak);
    }
}
