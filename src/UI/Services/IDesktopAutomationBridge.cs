using System;
using System.Threading.Tasks;
using passX.Core.Passwords;

namespace passX.Services;

public sealed record DesktopTargetContext(
    string AppName,
    string WindowTitle,
    bool IsPasswordFieldDetected,
    CapturedPasswordSignals Signals,
    nint WindowHandle,
    string? AutomationWarning = null);

public interface IDesktopAutomationBridge
{
    Task<bool> TryTypeCredentialsAsync(nint targetWindowHandle, string? username, string password);
}
