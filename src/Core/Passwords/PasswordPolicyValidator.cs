namespace passX.Core.Passwords;

public static class PasswordPolicyValidator
{
    public static IReadOnlyList<string> Validate(PasswordPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);

        List<string> errors = [];

        if (policy.UsePassphrase)
        {
            if (policy.PassphraseWordCount is < 3 or > 20)
            {
                errors.Add("Passphrase word count must be between 3 and 20.");
            }

            if (policy.PassphraseSeparator is null)
            {
                errors.Add("Passphrase separator cannot be null.");
            }

            return errors;
        }

        if (policy.MinLength < 1)
        {
            errors.Add("Minimum length must be at least 1.");
        }

        if (policy.MaxLength < 1)
        {
            errors.Add("Maximum length must be at least 1.");
        }

        if (policy.MinLength > policy.MaxLength)
        {
            errors.Add("Minimum length cannot exceed maximum length.");
        }

        CharacterPools pools = CharacterPools.FromPolicy(policy);

        (string Label, bool Allowed, int MinCount, int PoolLength)[] rules =
        [
            ("Uppercase", policy.AllowUppercase, policy.MinUppercase, pools.Uppercase.Length),
            ("Lowercase", policy.AllowLowercase, policy.MinLowercase, pools.Lowercase.Length),
            ("Digit", policy.AllowDigits, policy.MinDigits, pools.Digits.Length),
            ("Symbol", policy.AllowSymbols, policy.MinSymbols, pools.Symbols.Length)
        ];

        foreach ((string label, bool allowed, int minCount, int poolLength) in rules)
        {
            if (minCount < 0)
            {
                errors.Add($"{label} minimum count cannot be negative.");
                continue;
            }

            if (!allowed && minCount > 0)
            {
                errors.Add($"{label} minimum count cannot be greater than 0 when {label.ToLowerInvariant()} characters are disabled.");
            }
            else if (allowed && minCount > 0 && poolLength == 0)
            {
                errors.Add($"No usable {label.ToLowerInvariant()} characters are available to satisfy the minimum count.");
            }
        }

        if (pools.Combined.Length == 0)
        {
            errors.Add("At least one character class with usable characters must be enabled.");
        }

        int requiredSum = policy.MinUppercase + policy.MinLowercase + policy.MinDigits + policy.MinSymbols;
        if (requiredSum > policy.MaxLength)
        {
            errors.Add($"Sum of minimum character counts ({requiredSum}) exceeds maximum length ({policy.MaxLength}).");
        }

        return errors;
    }

    public static void ThrowIfInvalid(PasswordPolicy policy)
    {
        IReadOnlyList<string> errors = Validate(policy);
        if (errors.Count > 0)
        {
            throw new PasswordPolicyValidationException(errors);
        }
    }
}
