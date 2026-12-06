using passX.Core.Passwords;
using Xunit;

namespace passX.Tests.Passwords;

public class PasswordPolicyValidatorTests
{
    [Fact]
    public void Validate_DefaultPolicy_ReturnsNoErrors()
    {
        IReadOnlyList<string> errors = PasswordPolicyValidator.Validate(new PasswordPolicy());
        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_ValidPassphrasePolicy_ReturnsNoErrors()
    {
        var policy = new PasswordPolicy
        {
            UsePassphrase = true,
            PassphraseWordCount = 6,
            PassphraseSeparator = "-"
        };

        IReadOnlyList<string> errors = PasswordPolicyValidator.Validate(policy);
        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_MinLengthGreaterThanMaxLength_ReturnsError()
    {
        var policy = new PasswordPolicy { MinLength = 20, MaxLength = 12 };
        IReadOnlyList<string> errors = PasswordPolicyValidator.Validate(policy);
        Assert.NotEmpty(errors);
    }

    [Fact]
    public void Validate_SumOfMinimumCountsExceedsMaxLength_ReturnsError()
    {
        var policy = new PasswordPolicy
        {
            MinLength = 6,
            MaxLength = 8,
            MinUppercase = 3,
            MinLowercase = 3,
            MinDigits = 2,
            MinSymbols = 2
        };

        IReadOnlyList<string> errors = PasswordPolicyValidator.Validate(policy);
        Assert.NotEmpty(errors);
    }

    [Fact]
    public void Validate_DisabledPoolWithNonZeroMinimum_ReturnsError()
    {
        var policy = new PasswordPolicy
        {
            AllowUppercase = false,
            MinUppercase = 1
        };

        IReadOnlyList<string> errors = PasswordPolicyValidator.Validate(policy);
        Assert.NotEmpty(errors);
    }

    [Fact]
    public void Validate_EmptyAllowedSymbolsWithNonZeroMinSymbols_ReturnsError()
    {
        var policy = new PasswordPolicy
        {
            AllowSymbols = true,
            AllowedSymbols = "",
            MinSymbols = 1
        };

        IReadOnlyList<string> errors = PasswordPolicyValidator.Validate(policy);
        Assert.NotEmpty(errors);
    }

    [Fact]
    public void Validate_AllCharacterPoolsDisabled_ReturnsError()
    {
        var policy = new PasswordPolicy
        {
            AllowUppercase = false,
            AllowLowercase = false,
            AllowDigits = false,
            AllowSymbols = false,
            MinUppercase = 0,
            MinLowercase = 0,
            MinDigits = 0,
            MinSymbols = 0
        };

        IReadOnlyList<string> errors = PasswordPolicyValidator.Validate(policy);
        Assert.NotEmpty(errors);
    }

    [Fact]
    public void Validate_PassphraseWordCountTooSmall_ReturnsError()
    {
        var policy = new PasswordPolicy
        {
            UsePassphrase = true,
            PassphraseWordCount = 2
        };

        IReadOnlyList<string> errors = PasswordPolicyValidator.Validate(policy);
        Assert.NotEmpty(errors);
    }
}
