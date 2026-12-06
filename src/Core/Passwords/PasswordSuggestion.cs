namespace passX.Core.Passwords;

public sealed record PasswordSuggestion(
    string Password,
    double EntropyBits,
    PasswordStrength Strength,
    IReadOnlyList<string> Warnings);
