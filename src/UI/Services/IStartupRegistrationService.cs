namespace passX.Services;

public interface IStartupRegistrationService
{
    bool IsSupported { get; }
    bool IsEnabled();
    void SetEnabled(bool enabled);
}

public sealed class NullStartupRegistrationService : IStartupRegistrationService
{
    public bool IsSupported => false;
    public bool IsEnabled() => false;
    public void SetEnabled(bool enabled) { }
}
