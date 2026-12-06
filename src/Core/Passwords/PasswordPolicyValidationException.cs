namespace passX.Core.Passwords;

public sealed class PasswordPolicyValidationException : ArgumentException
{
    public PasswordPolicyValidationException(IReadOnlyList<string> errors)
        : base(string.Join(" ", errors))
    {
        Errors = errors;
    }

    public IReadOnlyList<string> Errors { get; }
}
