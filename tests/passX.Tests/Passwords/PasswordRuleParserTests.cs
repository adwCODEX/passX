using passX.Core.Passwords;
using Xunit;

namespace passX.Tests.Passwords;

public class PasswordRuleParserTests
{
    [Fact]
    public void Parse_EmptySignals_ReturnsManualRequiredWithValidDefaultPolicy()
    {
        ParsedPasswordRuleResult result = PasswordRuleParser.Parse(new CapturedPasswordSignals());

        Assert.Equal(RuleConfidence.ManualRequired, result.Confidence);
        Assert.Empty(PasswordPolicyValidator.Validate(result.Policy));
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public void Parse_PasswordRulesAttribute_ExtractsLengthsRequiredClassesAndCustomSymbols()
    {
        var signals = new CapturedPasswordSignals
        {
            PasswordRulesAttribute = "minlength: 12; maxlength: 20; required: upper, lower, digit; required: [-!@#$%];"
        };

        ParsedPasswordRuleResult result = PasswordRuleParser.Parse(signals);

        Assert.Equal(RuleConfidence.AutoDetected, result.Confidence);
        Assert.Equal(12, result.Policy.MinLength);
        Assert.Equal(20, result.Policy.MaxLength);
        Assert.True(result.Policy.MinUppercase >= 1);
        Assert.True(result.Policy.MinLowercase >= 1);
        Assert.True(result.Policy.MinDigits >= 1);
        Assert.True(result.Policy.MinSymbols >= 1);
        Assert.Equal("-!@#$%", result.Policy.AllowedSymbols);
        Assert.Empty(PasswordPolicyValidator.Validate(result.Policy));
    }

    [Fact]
    public void Parse_NaturalLanguageHelperText_ExtractsRangeCountsAndCustomSymbols()
    {
        var signals = new CapturedPasswordSignals
        {
            HelperText = "Password must be 10-18 characters and include 2 uppercase letters, 1 number, and 1 special character (!@#?)."
        };

        ParsedPasswordRuleResult result = PasswordRuleParser.Parse(signals);

        Assert.Equal(RuleConfidence.AutoDetected, result.Confidence);
        Assert.Equal(10, result.Policy.MinLength);
        Assert.Equal(18, result.Policy.MaxLength);
        Assert.Equal(2, result.Policy.MinUppercase);
        Assert.Equal(1, result.Policy.MinDigits);
        Assert.Equal(1, result.Policy.MinSymbols);
        Assert.Equal("!@#?", result.Policy.AllowedSymbols);
        Assert.Empty(PasswordPolicyValidator.Validate(result.Policy));
    }

    [Fact]
    public void Parse_HelperTextForbiddingSymbols_DisablesSymbolPool()
    {
        var signals = new CapturedPasswordSignals
        {
            HelperText = "At least 12 characters, include uppercase and a number, no special characters."
        };

        ParsedPasswordRuleResult result = PasswordRuleParser.Parse(signals);

        Assert.False(result.Policy.AllowSymbols);
        Assert.Equal(0, result.Policy.MinSymbols);
        Assert.Empty(PasswordPolicyValidator.Validate(result.Policy));
    }

    [Fact]
    public void Parse_HtmlMinLengthOnly_ReturnsPartialConfidence()
    {
        var signals = new CapturedPasswordSignals
        {
            HtmlMinLength = 10
        };

        ParsedPasswordRuleResult result = PasswordRuleParser.Parse(signals);

        Assert.Equal(RuleConfidence.Partial, result.Confidence);
        Assert.Equal(10, result.Policy.MinLength);
        Assert.True(result.Policy.MaxLength >= 10);
        Assert.Empty(PasswordPolicyValidator.Validate(result.Policy));
    }

    [Fact]
    public void Parse_ContradictoryMinAndMaxLength_ReconcilesSafelyAndFlagsManualRequired()
    {
        var signals = new CapturedPasswordSignals
        {
            HtmlMinLength = 18,
            HtmlMaxLength = 8
        };

        ParsedPasswordRuleResult result = PasswordRuleParser.Parse(signals);

        Assert.Equal(RuleConfidence.ManualRequired, result.Confidence);
        Assert.True(result.Policy.MinLength <= result.Policy.MaxLength);
        Assert.Empty(PasswordPolicyValidator.Validate(result.Policy));
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public void Parse_UnrecognizedHtmlPattern_DowngradesToPartialAndWarns()
    {
        var signals = new CapturedPasswordSignals
        {
            HtmlMinLength = 12,
            HtmlPattern = @"^(?!.*password)[A-Za-z0-9]{12,}$"
        };

        ParsedPasswordRuleResult result = PasswordRuleParser.Parse(signals);

        Assert.True(result.Confidence <= RuleConfidence.Partial);
        Assert.NotEmpty(result.Warnings);
        Assert.Empty(PasswordPolicyValidator.Validate(result.Policy));
    }

    [Fact]
    public void Parse_ParsedPolicy_IntegratesWithPasswordSuggester()
    {
        var signals = new CapturedPasswordSignals
        {
            PasswordRulesAttribute = "minlength: 14; maxlength: 18; required: upper, lower, digit, special;"
        };

        ParsedPasswordRuleResult parsed = PasswordRuleParser.Parse(signals);
        IReadOnlyList<PasswordSuggestion> suggestions = PasswordSuggester.Suggest(parsed.Policy);

        PasswordSuggestion suggestion = Assert.Single(suggestions);
        Assert.InRange(suggestion.Password.Length, 14, 18);
    }

    [Fact]
    public void Parse_OversizedHelperText_TruncatesSafelyWithoutHanging()
    {
        string hugeInput = new string('a', PasswordRuleParser.MaxCapturedInputLength + 500) + " at least 12 characters";
        var signals = new CapturedPasswordSignals { HelperText = hugeInput };

        ParsedPasswordRuleResult result = PasswordRuleParser.Parse(signals);

        Assert.Contains(result.Warnings, w => w.Contains("truncated", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(PasswordPolicyValidator.Validate(result.Policy));
    }
}
