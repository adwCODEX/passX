namespace passX.Core.Passwords;

public sealed record PasswordPolicy
{
    public const string DefaultUppercase = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    public const string DefaultLowercase = "abcdefghijklmnopqrstuvwxyz";
    public const string DefaultDigits = "0123456789";
    public const string DefaultSymbols = "!@#$%^&*()-_=+[]{};:,.<>?/";
    public const string AmbiguousCharacters = "0Ool1I";

    public int MinLength { get; init; } = 16;
    public int MaxLength { get; init; } = 24;

    public bool AllowUppercase { get; init; } = true;
    public bool AllowLowercase { get; init; } = true;
    public bool AllowDigits { get; init; } = true;
    public bool AllowSymbols { get; init; } = true;

    public int MinUppercase { get; init; } = 1;
    public int MinLowercase { get; init; } = 1;
    public int MinDigits { get; init; } = 1;
    public int MinSymbols { get; init; } = 1;

    public string AllowedSymbols { get; init; } = DefaultSymbols;
    public bool ExcludeAmbiguous { get; init; } = false;
    public IReadOnlyList<string> ForbiddenSubstrings { get; init; } = [];

    public bool UsePassphrase { get; init; } = false;
    public int PassphraseWordCount { get; init; } = 6;
    public string PassphraseSeparator { get; init; } = "-";
    public bool CapitalizePassphraseWords { get; init; } = true;
    public bool IncludeDigitInPassphrase { get; init; } = true;
}
