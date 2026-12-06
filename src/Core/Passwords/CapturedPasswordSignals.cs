namespace passX.Core.Passwords;

public sealed record CapturedPasswordSignals
{
    public int? HtmlMinLength { get; init; }
    public int? HtmlMaxLength { get; init; }
    public string? HtmlPattern { get; init; }
    public string? PasswordRulesAttribute { get; init; }
    public string? HelperText { get; init; }
    public string? SourceHint { get; init; }
}
