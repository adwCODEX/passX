namespace passX.Core.Passwords;

internal sealed record CharacterPools(
    string Uppercase,
    string Lowercase,
    string Digits,
    string Symbols,
    string Combined)
{
    public static CharacterPools FromPolicy(PasswordPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);

        string uppercase = policy.AllowUppercase
            ? FilterPool(PasswordPolicy.DefaultUppercase, policy.ExcludeAmbiguous)
            : string.Empty;

        string lowercase = policy.AllowLowercase
            ? FilterPool(PasswordPolicy.DefaultLowercase, policy.ExcludeAmbiguous)
            : string.Empty;

        string digits = policy.AllowDigits
            ? FilterPool(PasswordPolicy.DefaultDigits, policy.ExcludeAmbiguous)
            : string.Empty;

        string symbols = policy.AllowSymbols
            ? FilterPool(policy.AllowedSymbols ?? string.Empty, policy.ExcludeAmbiguous)
            : string.Empty;

        string combined = new string((uppercase + lowercase + digits + symbols).Distinct().ToArray());

        return new CharacterPools(uppercase, lowercase, digits, symbols, combined);
    }

    public int EnabledClassCount =>
        (Uppercase.Length > 0 ? 1 : 0) +
        (Lowercase.Length > 0 ? 1 : 0) +
        (Digits.Length > 0 ? 1 : 0) +
        (Symbols.Length > 0 ? 1 : 0);

    private static string FilterPool(string rawPool, bool excludeAmbiguous)
    {
        IEnumerable<char> chars = rawPool.Where(c => !char.IsControl(c));
        if (excludeAmbiguous)
        {
            chars = chars.Where(c => !PasswordPolicy.AmbiguousCharacters.Contains(c));
        }

        return new string(chars.Distinct().ToArray());
    }
}
