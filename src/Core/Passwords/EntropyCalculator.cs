namespace passX.Core.Passwords;

public static class EntropyCalculator
{
    public static double EstimateGeneratedEntropyBits(PasswordPolicy policy, int length)
    {
        ArgumentNullException.ThrowIfNull(policy);

        if (policy.UsePassphrase)
        {
            if (policy.PassphraseWordCount <= 0)
            {
                return 0;
            }

            double bits = policy.PassphraseWordCount * Math.Log2(WordList.Words.Count);
            if (policy.IncludeDigitInPassphrase)
            {
                bits += Math.Log2(10);
            }

            return Math.Round(bits, 1);
        }

        if (length <= 0)
        {
            return 0;
        }

        CharacterPools pools = CharacterPools.FromPolicy(policy);
        if (pools.Combined.Length <= 1)
        {
            return 0;
        }

        return Math.Round(length * Math.Log2(pools.Combined.Length), 1);
    }

    public static double EstimatePasswordEntropyBits(string? password)
    {
        if (string.IsNullOrEmpty(password))
        {
            return 0;
        }

        bool hasUpper = false;
        bool hasLower = false;
        bool hasDigit = false;
        bool hasSymbol = false;

        foreach (char c in password)
        {
            if (char.IsUpper(c)) hasUpper = true;
            else if (char.IsLower(c)) hasLower = true;
            else if (char.IsDigit(c)) hasDigit = true;
            else hasSymbol = true;
        }

        int poolSize = 0;
        if (hasUpper) poolSize += 26;
        if (hasLower) poolSize += 26;
        if (hasDigit) poolSize += 10;
        if (hasSymbol) poolSize += PasswordPolicy.DefaultSymbols.Length;

        if (poolSize <= 1)
        {
            return 0;
        }

        int uniqueCount = password.Distinct().Count();
        double effectiveLength = Math.Min(password.Length, uniqueCount * 1.5);
        return Math.Round(effectiveLength * Math.Log2(poolSize), 1);
    }

    public static PasswordStrength ClassifyStrength(double entropyBits) => entropyBits switch
    {
        < 36 => PasswordStrength.VeryWeak,
        < 60 => PasswordStrength.Weak,
        < 80 => PasswordStrength.Fair,
        < 100 => PasswordStrength.Strong,
        _ => PasswordStrength.VeryStrong
    };

    public static IReadOnlyList<string> CollectWeakPolicyWarnings(PasswordPolicy policy, double entropyBits)
    {
        ArgumentNullException.ThrowIfNull(policy);

        List<string> warnings = [];

        if (policy.UsePassphrase)
        {
            if (policy.PassphraseWordCount < 5)
            {
                warnings.Add("Passphrases with fewer than 5 words have lower resistance to offline cracking.");
            }
        }
        else
        {
            if (policy.MinLength < 12)
            {
                warnings.Add("Minimum length below 12 characters reduces brute-force resistance.");
            }

            CharacterPools pools = CharacterPools.FromPolicy(policy);
            if (pools.EnabledClassCount == 1)
            {
                warnings.Add("Only one character class is enabled; enable multiple classes for stronger passwords.");
            }
        }

        if (entropyBits < 60)
        {
            warnings.Add("Estimated entropy is below 60 bits; consider increasing length or pool diversity.");
        }

        return warnings;
    }
}
