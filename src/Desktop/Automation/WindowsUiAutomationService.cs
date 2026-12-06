using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;
using passX.Core.Passwords;
using passX.Services;

namespace passX.Desktop.Automation;

internal sealed class WindowsUiAutomationService : IDesktopAutomationBridge, IDisposable
{
    private readonly AutomationFocusChangedEventHandler _focusHandler;
    private readonly object _gate = new();
    private DateTimeOffset _lastAutoTriggerUtc = DateTimeOffset.MinValue;
    private bool _disposed;

    public WindowsUiAutomationService()
    {
        _focusHandler = OnAutomationFocusChanged;
        try
        {
            System.Windows.Automation.Automation.AddAutomationFocusChangedEventHandler(_focusHandler);
        }
        catch
        {
        }
    }

    public bool AutoPopupOnPasswordFocus { get; set; }
    public event Action<DesktopTargetContext>? PasswordFieldFocused;

    public DesktopTargetContext CaptureForegroundContext()
    {
        nint hwnd = GetForegroundWindow();
        string windowTitle = GetWindowTitle(hwnd);
        string appName = GetProcessName(hwnd, out int pid);

        if (pid == Environment.ProcessId)
        {
            return new DesktopTargetContext(
                "passX",
                windowTitle,
                IsPasswordFieldDetected: false,
                new CapturedPasswordSignals(),
                WindowHandle: 0,
                AutomationWarning: "Focus another app's password box before pressing Ctrl+Shift+P, or use Manual Rules / Entry below.");
        }

        try
        {
            AutomationElement? focused = AutomationElement.FocusedElement;
            if (focused is null)
            {
                return FallbackContext(appName, windowTitle, hwnd, "No UIA focused control exposed by this app.");
            }

            bool isPassword = focused.Current.IsPassword;
            string helperText = CollectNearbyRuleText(focused);

            var signals = new CapturedPasswordSignals
            {
                HelperText = string.IsNullOrWhiteSpace(helperText) ? null : helperText,
                SourceHint = appName
            };

            return new DesktopTargetContext(
                appName,
                windowTitle,
                isPassword,
                signals,
                hwnd,
                isPassword ? null : "Focused control did not report IsPassword=true; manual fallback ready.");
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or UnauthorizedAccessException or COMException or InvalidOperationException)
        {
            return FallbackContext(appName, windowTitle, hwnd, $"App blocked UI Automation ({ex.GetType().Name}); manual fallback ready.");
        }
    }

    public async Task<bool> TryTypeCredentialsAsync(nint targetWindowHandle, string? username, string password)
    {
        if (targetWindowHandle == 0 || string.IsNullOrEmpty(password))
        {
            return false;
        }

        if (!SetForegroundWindow(targetWindowHandle))
        {
            return false;
        }

        await Task.Delay(140).ConfigureAwait(false);

        List<INPUT> inputs = [];
        if (!string.IsNullOrEmpty(username))
        {
            AppendUnicodeText(inputs, username);
            AppendVirtualKey(inputs, VkTab);
        }

        AppendUnicodeText(inputs, password);

        if (inputs.Count == 0)
        {
            return false;
        }

        INPUT[] buffer = inputs.ToArray();
        uint sent = SendInput((uint)buffer.Length, buffer, Marshal.SizeOf<INPUT>());
        return sent == buffer.Length;
    }

    private void OnAutomationFocusChanged(object sender, AutomationFocusChangedEventArgs e)
    {
        if (_disposed || !AutoPopupOnPasswordFocus)
        {
            return;
        }

        try
        {
            if (sender is not AutomationElement element)
            {
                return;
            }

            if (element.Current.ProcessId == Environment.ProcessId || !element.Current.IsPassword)
            {
                return;
            }

            DateTimeOffset now = DateTimeOffset.UtcNow;
            lock (_gate)
            {
                if (now - _lastAutoTriggerUtc < TimeSpan.FromSeconds(4))
                {
                    return;
                }

                _lastAutoTriggerUtc = now;
            }

            DesktopTargetContext context = CaptureForegroundContext();
            if (context.IsPasswordFieldDetected)
            {
                PasswordFieldFocused?.Invoke(context);
            }
        }
        catch
        {
        }
    }

    private static DesktopTargetContext FallbackContext(string appName, string windowTitle, nint hwnd, string warning) =>
        new(appName, windowTitle, IsPasswordFieldDetected: false, new CapturedPasswordSignals { SourceHint = appName }, hwnd, warning);

    private static string CollectNearbyRuleText(AutomationElement focused)
    {
        List<string> parts = [];
        AddIfUseful(parts, focused.Current.HelpText);
        AddIfUseful(parts, focused.Current.Name);

        try
        {
            AutomationElement? parent = TreeWalker.ControlViewWalker.GetParent(focused);
            if (parent is not null)
            {
                AutomationElement? child = TreeWalker.ControlViewWalker.GetFirstChild(parent);
                int inspected = 0;
                while (child is not null && inspected < 15)
                {
                    inspected++;
                    if (child.Current.ControlType == ControlType.Text)
                    {
                        AddIfUseful(parts, child.Current.Name);
                    }

                    child = TreeWalker.ControlViewWalker.GetNextSibling(child);
                }
            }
        }
        catch
        {
        }

        return string.Join(" | ", parts);
    }

    private static void AddIfUseful(List<string> parts, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        string cleaned = text.Trim();
        if (cleaned.Length is >= 4 and <= 400 &&
            !parts.Exists(p => string.Equals(p, cleaned, StringComparison.OrdinalIgnoreCase)))
        {
            parts.Add(cleaned);
        }
    }

    private static string GetWindowTitle(nint hwnd)
    {
        if (hwnd == 0) return string.Empty;
        int len = GetWindowTextLength(hwnd);
        if (len <= 0) return string.Empty;

        var sb = new StringBuilder(len + 1);
        _ = GetWindowText(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static string GetProcessName(nint hwnd, out int pid)
    {
        pid = 0;
        if (hwnd == 0) return string.Empty;
        _ = GetWindowThreadProcessId(hwnd, out uint rawPid);
        pid = (int)rawPid;
        if (pid <= 0) return string.Empty;

        try
        {
            using Process proc = Process.GetProcessById(pid);
            return proc.ProcessName;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static void AppendUnicodeText(List<INPUT> inputs, string text)
    {
        foreach (char c in text)
        {
            inputs.Add(new INPUT
            {
                type = InputKeyboard,
                U = new InputUnion { ki = new KEYBDINPUT { wScan = c, dwFlags = KeyEventfUnicode } }
            });
            inputs.Add(new INPUT
            {
                type = InputKeyboard,
                U = new InputUnion { ki = new KEYBDINPUT { wScan = c, dwFlags = KeyEventfUnicode | KeyEventfKeyUp } }
            });
        }
    }

    private static void AppendVirtualKey(List<INPUT> inputs, ushort vk)
    {
        inputs.Add(new INPUT
        {
            type = InputKeyboard,
            U = new InputUnion { ki = new KEYBDINPUT { wVk = vk } }
        });
        inputs.Add(new INPUT
        {
            type = InputKeyboard,
            U = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = KeyEventfKeyUp } }
        });
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            System.Windows.Automation.Automation.RemoveAutomationFocusChangedEventHandler(_focusHandler);
        }
        catch
        {
        }
    }

    private const uint InputKeyboard = 1;
    private const uint KeyEventfKeyUp = 0x0002;
    private const uint KeyEventfUnicode = 0x0004;
    private const ushort VkTab = 0x09;

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(nint hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLength(nint hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public nint dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public nint dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }
}
