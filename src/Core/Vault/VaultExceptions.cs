namespace passX.Core.Vault;

public sealed class VaultFormatException : FormatException
{
    public VaultFormatException(string message) : base(message) { }
    public VaultFormatException(string message, Exception innerException) : base(message, innerException) { }
}

public sealed class VaultAuthenticationException : Exception
{
    public VaultAuthenticationException(string message) : base(message) { }
    public VaultAuthenticationException(string message, Exception innerException) : base(message, innerException) { }
}

public sealed class VaultLockedException : ObjectDisposedException
{
    public VaultLockedException() : base(nameof(VaultSession), "Vault is locked. Unlock the vault before accessing entries.") { }
}
