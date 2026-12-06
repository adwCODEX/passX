using System.Text.RegularExpressions;

namespace passX.Core.Passwords;

public static partial class PasswordRuleParser
{
    public const int MaxCapturedInputLength = 4096;

    internal sealed class RuleDraft
    {
        public int? MinLength { get; set; }
        public int? MaxLength { get; set; }
        public bool? AllowUppercase { get; set; }
        public bool? AllowLowercase { get; set; }
        public bool? AllowDigits { get; set; }
        public bool? AllowSymbols { get; set; }
        public int? MinUppercase { get; set; }
        public int? MinLowercase { get; set; }
        public int? MinDigits { get; set; }
        public int? MinSymbols { get; set; }
        public string? AllowedSymbols { get; set; }
        public bool ExcludeAmbiguous { get; set; }
        public bool HasStructuredAttribute { get; set; }
        public bool HasUnparsedPattern { get; set; }
        public List<string> DetectedRules { get; } = [];
        public List<string> Warnings { get; } = [];

        public bool HasAnySignal =>
            MinLength.HasValue ||
            MaxLength.HasValue ||
            AllowUppercase.HasValue ||
            AllowLowercase.HasValue ||
            AllowDigits.HasValue ||
            AllowSymbols.HasValue ||
            MinUppercase.HasValue ||
            MinLowercase.HasValue ||
            MinDigits.HasValue ||
            MinSymbols.HasValue ||
            !string.IsNullOrEmpty(AllowedSymbols) ||
            ExcludeAmbiguous;
    }

    public static ParsedPasswordRuleResult Parse(CapturedPasswordSignals signals)
    {
        ArgumentNullException.ThrowIfNull(signals);

        var draft = new RuleDraft();

        ApplyHtmlLengthAttributes(signals, draft);

        if (!string.IsNullOrWhiteSpace(signals.PasswordRulesAttribute))
        {
            string boundedRules = Truncate(signals.PasswordRulesAttribute, draft, "passwordrules");
            ParsePasswordRulesAttribute(boundedRules, draft);
        }

        if (!string.IsNullOrWhiteSpace(signals.HelperText))
        {
            string boundedText = Truncate(signals.HelperText, draft, "helper text");
            ParseHelperText(boundedText, draft);
        }

        if (!string.IsNullOrWhiteSpace(signals.HtmlPattern))
        {
            string boundedPattern = Truncate(signals.HtmlPattern, draft, "HTML pattern");
            InspectHtmlPattern(boundedPattern, draft);
        }

        return DetermineConfidenceAndReconcile(draft);
    }

    private static string Truncate(string input, RuleDraft draft, string label)
    {
        if (input.Length <= MaxCapturedInputLength)
        {
            return input;
        }

        draft.Warnings.Add($"Captured {label} exceeded {MaxCapturedInputLength} characters and was truncated.");
        return input[..MaxCapturedInputLength];
    }

    private static void ApplyHtmlLengthAttributes(CapturedPasswordSignals signals, RuleDraft draft)
    {
        if (signals.HtmlMinLength is int minLen and > 0)
        {
            draft.MinLength = Math.Clamp(minLen, 1, 128);
            draft.HasStructuredAttribute = true;
            draft.DetectedRules.Add($"HTML minlength: {draft.MinLength}");
        }

        if (signals.HtmlMaxLength is int maxLen and > 0)
        {
            draft.MaxLength = Math.Clamp(maxLen, 1, 128);
            draft.HasStructuredAttribute = true;
            draft.DetectedRules.Add($"HTML maxlength: {draft.MaxLength}");
        }
    }

    internal static void ParsePasswordRulesAttribute(string passwordRules, RuleDraft draft)
    {
        string[] directives = passwordRules.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (string directive in directives)
        {
            int colonIndex = directive.IndexOf(':');
            if (colonIndex <= 0 || colonIndex >= directive.Length - 1)
            {
                continue;
            }

            string key = directive[..colonIndex].Trim().ToLowerInvariant();
            string value = directive[(colonIndex + 1)..].Trim();

            switch (key)
            {
                case "minlength":
                    if (int.TryParse(value, out int minLen) && minLen > 0)
                    {
                        draft.MinLength = Math.Clamp(Math.Max(draft.MinLength ?? 0, minLen), 1, 128);
                        draft.HasStructuredAttribute = true;
                        draft.DetectedRules.Add($"passwordrules minlength: {draft.MinLength}");
                    }
                    break;

                case "maxlength":
                    if (int.TryParse(value, out int maxLen) && maxLen > 0)
                    {
                        int bounded = draft.MaxLength.HasValue ? Math.Min(draft.MaxLength.Value, maxLen) : maxLen;
                        draft.MaxLength = Math.Clamp(bounded, 1, 128);
                        draft.HasStructuredAttribute = true;
                        draft.DetectedRules.Add($"passwordrules maxlength: {draft.MaxLength}");
                    }
                    break;

                case "required":
                    ApplyPasswordRuleTokens(value, isRequired: true, draft);
                    draft.HasStructuredAttribute = true;
                    draft.DetectedRules.Add($"passwordrules required: {value}");
                    break;

                case "allowed":
                    if (value.Contains("ascii-printable", StringComparison.OrdinalIgnoreCase))
                    {
                        draft.AllowUppercase ??= true;
                        draft.AllowLowercase ??= true;
                        draft.AllowDigits ??= true;
                        draft.AllowSymbols ??= true;
                    }
                    else
                    {
                        ApplyPasswordRuleTokens(value, isRequired: false, draft);
                    }

                    draft.HasStructuredAttribute = true;
                    draft.DetectedRules.Add($"passwordrules allowed: {value}");
                    break;
            }
        }
    }

    private static void ApplyPasswordRuleTokens(string value, bool isRequired, RuleDraft draft)
    {
        IEnumerable<string> tokens = value.StartsWith('[') && value.EndsWith(']') && value.Length > 2
            ? [value]
            : value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (string rawToken in tokens)
        {
            string token = rawToken.Trim();
            if (token.StartsWith('[') && token.EndsWith(']') && token.Length > 2)
            {
                string customSymbols = new string(token[1..^1]
                    .Where(c => !char.IsControl(c))
                    .Distinct()
                    .ToArray());

                if (!string.IsNullOrEmpty(customSymbols))
                {
                    draft.AllowSymbols = true;
                    draft.AllowedSymbols = customSymbols;
                    if (isRequired)
                    {
                        draft.MinSymbols = Math.Max(draft.MinSymbols ?? 0, 1);
                    }
                }

                continue;
            }

            switch (token.ToLowerInvariant())
            {
                case "upper":
                    draft.AllowUppercase = true;
                    if (isRequired) draft.MinUppercase = Math.Max(draft.MinUppercase ?? 0, 1);
                    break;

                case "lower":
                    draft.AllowLowercase = true;
                    if (isRequired) draft.MinLowercase = Math.Max(draft.MinLowercase ?? 0, 1);
                    break;

                case "digit":
                    draft.AllowDigits = true;
                    if (isRequired) draft.MinDigits = Math.Max(draft.MinDigits ?? 0, 1);
                    break;

                case "special":
                    draft.AllowSymbols = true;
                    if (isRequired) draft.MinSymbols = Math.Max(draft.MinSymbols ?? 0, 1);
                    break;
            }
        }
    }

    private static void ParseHelperText(string helperText, RuleDraft draft)
    {
        Match rangeMatch = RangeLengthRegex().Match(helperText);
        if (rangeMatch.Success &&
            int.TryParse(rangeMatch.Groups[1].Value, out int rangeMin) &&
            int.TryParse(rangeMatch.Groups[2].Value, out int rangeMax))
        {
            draft.MinLength = Math.Clamp(Math.Max(draft.MinLength ?? 0, rangeMin), 1, 128);
            draft.MaxLength = Math.Clamp(draft.MaxLength.HasValue ? Math.Min(draft.MaxLength.Value, rangeMax) : rangeMax, 1, 128);
            draft.DetectedRules.Add($"Text length range: {rangeMin}–{rangeMax}");
        }
        else
        {
            Match minMatch = MinLengthRegex().Match(helperText);
            string minRaw = minMatch.Groups[1].Success ? minMatch.Groups[1].Value : minMatch.Groups[2].Value;
            if (minMatch.Success && int.TryParse(minRaw, out int minLen) && minLen > 0)
            {
                draft.MinLength = Math.Clamp(Math.Max(draft.MinLength ?? 0, minLen), 1, 128);
                draft.DetectedRules.Add($"Text min length: {minLen}");
            }

            Match maxMatch = MaxLengthRegex().Match(helperText);
            if (maxMatch.Success && int.TryParse(maxMatch.Groups[1].Value, out int maxLen) && maxLen > 0)
            {
                draft.MaxLength = Math.Clamp(draft.MaxLength.HasValue ? Math.Min(draft.MaxLength.Value, maxLen) : maxLen, 1, 128);
                draft.DetectedRules.Add($"Text max length: {maxLen}");
            }
        }

        ApplyClassMatch(UppercaseRequirementRegex().Match(helperText), "uppercase",
            count =>
            {
                draft.AllowUppercase = true;
                draft.MinUppercase = Math.Max(draft.MinUppercase ?? 0, count);
            }, draft);

        ApplyClassMatch(LowercaseRequirementRegex().Match(helperText), "lowercase",
            count =>
            {
                draft.AllowLowercase = true;
                draft.MinLowercase = Math.Max(draft.MinLowercase ?? 0, count);
            }, draft);

        ApplyClassMatch(DigitRequirementRegex().Match(helperText), "digit",
            count =>
            {
                draft.AllowDigits = true;
                draft.MinDigits = Math.Max(draft.MinDigits ?? 0, count);
            }, draft);

        if (NoSymbolsRegex().IsMatch(helperText))
        {
            draft.AllowSymbols = false;
            draft.MinSymbols = 0;
            draft.DetectedRules.Add("Text forbids symbols");
        }
        else
        {
            ApplyClassMatch(SymbolRequirementRegex().Match(helperText), "symbol",
                count =>
                {
                    draft.AllowSymbols = true;
                    draft.MinSymbols = Math.Max(draft.MinSymbols ?? 0, count);
                }, draft);

            Match symbolListMatch = SymbolListInParensRegex().Match(helperText);
            if (symbolListMatch.Success)
            {
                string symbols = new string(symbolListMatch.Groups[1].Value
                    .Where(c => !char.IsWhiteSpace(c))
                    .Distinct()
                    .ToArray());

                if (!string.IsNullOrEmpty(symbols))
                {
                    draft.AllowSymbols = true;
                    draft.AllowedSymbols = symbols;
                    draft.DetectedRules.Add($"Text allowed symbols: {symbols}");
                }
            }
        }

        if (helperText.Contains("ambiguous", StringComparison.OrdinalIgnoreCase))
        {
            draft.ExcludeAmbiguous = true;
            draft.DetectedRules.Add("Exclude ambiguous characters");
        }
    }

    private static void ApplyClassMatch(Match match, string label, Action<int> apply, RuleDraft draft)
    {
        if (!match.Success)
        {
            return;
        }

        int count = match.Groups[1].Success && int.TryParse(match.Groups[1].Value, out int parsed) && parsed > 0
            ? Math.Clamp(parsed, 1, 32)
            : 1;

        apply(count);
        draft.DetectedRules.Add($"Text requires >= {count} {label}");
    }

    private static void InspectHtmlPattern(string pattern, RuleDraft draft)
    {
        bool interpretedSomething = false;

        Match lenMatch = PatternLengthRegex().Match(pattern);
        if (lenMatch.Success && int.TryParse(lenMatch.Groups[1].Value, out int pMin) && pMin > 0)
        {
            draft.MinLength = Math.Clamp(Math.Max(draft.MinLength ?? 0, pMin), 1, 128);
            if (lenMatch.Groups[2].Success && int.TryParse(lenMatch.Groups[2].Value, out int pMax) && pMax > 0)
            {
                draft.MaxLength = Math.Clamp(draft.MaxLength.HasValue ? Math.Min(draft.MaxLength.Value, pMax) : pMax, 1, 128);
            }

            draft.DetectedRules.Add($"Pattern length quantifier: {{{pMin},{lenMatch.Groups[2].Value}}}");
            interpretedSomething = true;
        }

        if (pattern.Contains("A-Z", StringComparison.Ordinal))
        {
            draft.AllowUppercase = true;
            draft.MinUppercase ??= 1;
            interpretedSomething = true;
        }

        if (pattern.Contains("a-z", StringComparison.Ordinal))
        {
            draft.AllowLowercase = true;
            draft.MinLowercase ??= 1;
            interpretedSomething = true;
        }

        if (pattern.Contains("0-9", StringComparison.Ordinal) || pattern.Contains(@"\d", StringComparison.Ordinal))
        {
            draft.AllowDigits = true;
            draft.MinDigits ??= 1;
            interpretedSomething = true;
        }

        draft.HasUnparsedPattern = true;
        draft.Warnings.Add(interpretedSomething
            ? "HTML pattern attribute was partially interpreted; verify generated password or adjust rules manually."
            : "HTML pattern attribute could not be automatically interpreted; use manual fallback if needed.");
    }

    internal static ParsedPasswordRuleResult DetermineConfidenceAndReconcile(RuleDraft draft)
    {
        if (!draft.HasAnySignal)
        {
            draft.Warnings.Add("No password rules were detected; using default strong policy (manual override available).");
            return new ParsedPasswordRuleResult(
                new PasswordPolicy(),
                RuleConfidence.ManualRequired,
                draft.DetectedRules,
                draft.Warnings);
        }

        bool hadConflict = false;
        bool hasLengthSignal = draft.MinLength.HasValue || draft.MaxLength.HasValue;
        bool hasClassSignal =
            draft.AllowUppercase.HasValue ||
            draft.AllowLowercase.HasValue ||
            draft.AllowDigits.HasValue ||
            draft.AllowSymbols.HasValue ||
            draft.MinUppercase.HasValue ||
            draft.MinLowercase.HasValue ||
            draft.MinDigits.HasValue ||
            draft.MinSymbols.HasValue;

        int minLength = draft.MinLength ?? 16;
        int maxLength = draft.MaxLength ?? Math.Max(minLength, 24);

        if (minLength > maxLength)
        {
            hadConflict = true;
            draft.Warnings.Add($"Captured minimum length ({minLength}) exceeded maximum length ({maxLength}); clamped to {maxLength}.");
            minLength = maxLength;
        }

        bool allowUpper = draft.AllowUppercase ?? true;
        bool allowLower = draft.AllowLowercase ?? true;
        bool allowDigits = draft.AllowDigits ?? true;
        bool allowSymbols = draft.AllowSymbols ?? true;
        string allowedSymbols = string.IsNullOrEmpty(draft.AllowedSymbols)
            ? PasswordPolicy.DefaultSymbols
            : draft.AllowedSymbols;

        int minUpper = allowUpper ? (draft.MinUppercase ?? 1) : 0;
        int minLower = allowLower ? (draft.MinLowercase ?? 1) : 0;
        int minDigits = allowDigits ? (draft.MinDigits ?? 1) : 0;
        int minSymbols = allowSymbols ? (draft.MinSymbols ?? 1) : 0;

        int requiredSum = minUpper + minLower + minDigits + minSymbols;
        if (requiredSum > maxLength)
        {
            hadConflict = true;
            draft.Warnings.Add(
                $"Required character class minimums ({requiredSum}) exceeded maximum length ({maxLength}); adjusted minimums to fit.");

            while (minUpper + minLower + minDigits + minSymbols > maxLength)
            {
                if (minUpper >= minLower && minUpper >= minDigits && minUpper >= minSymbols && minUpper > 0) minUpper--;
                else if (minLower >= minDigits && minLower >= minSymbols && minLower > 0) minLower--;
                else if (minDigits >= minSymbols && minDigits > 0) minDigits--;
                else if (minSymbols > 0) minSymbols--;
                else break;
            }
        }

        var policy = new PasswordPolicy
        {
            MinLength = minLength,
            MaxLength = maxLength,
            AllowUppercase = allowUpper,
            AllowLowercase = allowLower,
            AllowDigits = allowDigits,
            AllowSymbols = allowSymbols,
            MinUppercase = minUpper,
            MinLowercase = minLower,
            MinDigits = minDigits,
            MinSymbols = minSymbols,
            AllowedSymbols = allowedSymbols,
            ExcludeAmbiguous = draft.ExcludeAmbiguous
        };

        IReadOnlyList<string> validationErrors = PasswordPolicyValidator.Validate(policy);
        if (validationErrors.Count > 0)
        {
            hadConflict = true;
            draft.Warnings.AddRange(validationErrors);
            policy = new PasswordPolicy();
        }

        RuleConfidence confidence = hadConflict
            ? RuleConfidence.ManualRequired
            : (draft.HasUnparsedPattern || !(hasLengthSignal && hasClassSignal))
                ? RuleConfidence.Partial
                : RuleConfidence.AutoDetected;

        return new ParsedPasswordRuleResult(policy, confidence, draft.DetectedRules, draft.Warnings);
    }

    [GeneratedRegex(@"\b(?:between\s+)?(\d{1,3})\s*(?:-|to|and)\s*(\d{1,3})\s*(?:chars?|characters?)\b", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex RangeLengthRegex();

    [GeneratedRegex(@"(?:\b(?:at\s+least|min(?:imum)?(?:\s+of)?)\s*(\d{1,3})\s*(?:chars?|characters?)|(\d{1,3})\+\s*(?:chars?|characters?))", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex MinLengthRegex();

    [GeneratedRegex(@"\b(?:at\s+most|max(?:imum)?(?:\s+of)?|no\s+more\s+than|up\s+to)\s*(\d{1,3})\s*(?:chars?|characters?)\b", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex MaxLengthRegex();

    [GeneratedRegex(@"(?:(\d{1,2})\s*(?:\+\s*)?)?(?:upper\s*case|uppercase|capital\s+letters?)", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex UppercaseRequirementRegex();

    [GeneratedRegex(@"(?:(\d{1,2})\s*(?:\+\s*)?)?(?:lower\s*case|lowercase)", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex LowercaseRequirementRegex();

    [GeneratedRegex(@"(?:(\d{1,2})\s*(?:\+\s*)?)?(?:digits?|numbers?|numeric\s+characters?)", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex DigitRequirementRegex();

    [GeneratedRegex(@"(?:(\d{1,2})\s*(?:\+\s*)?)?(?:symbols?|special\s+characters?|punctuation)", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex SymbolRequirementRegex();

    [GeneratedRegex(@"\b(?:no|without)\s+(?:symbols?|special\s+characters?)", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex NoSymbolsRegex();

    [GeneratedRegex(@"(?:special\s+characters?|symbols?)[^()\r\n]{0,20}\(([^()\r\n]{1,40})\)", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex SymbolListInParensRegex();

    [GeneratedRegex(@"\{(\d{1,3}),(\d{0,3})\}", RegexOptions.NonBacktracking)]
    private static partial Regex PatternLengthRegex();
}
