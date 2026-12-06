namespace passX.Core.Passwords;

public sealed record ParsedPasswordRuleResult(
    PasswordPolicy Policy,
    RuleConfidence Confidence,
    IReadOnlyList<string> DetectedRules,
    IReadOnlyList<string> Warnings);
