using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace passX.Desktop.Automation;

internal sealed class GlobalHotkeyListener : IDisposable
{
    private const int HotkeyId = 0x5058;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModNoRepeat = 0x4000;
    private const uint VkP = 0x50;
    private const uint WmHotkey = 0x0312;
    private const uint WmQuit = 0x0012;

    private readonly Thread _thread;
    private uint _threadId;
    private volatile bool _disposed;

    public GlobalHotkeyListener()
    {
        _thread = new Thread(MessageLoop)
        {
            IsBackground = true,
            Name = "passX-GlobalHotkey"
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    public bool IsRegistered { get; private set; }
    public event Action? HotkeyPressed;

    private void MessageLoop()
    {
        _threadId = GetCurrentThreadId();
        IsRegistered = RegisterHotKey(IntPtr.Zero, HotkeyId, ModControl | ModShift | ModNoRepeat, VkP);
        if (!IsRegistered)
        {
            return;
        }

        try
        {
            while (!_disposed && GetMessage(out NativeMsg msg, IntPtr.Zero, 0, 0) > 0)
            {
                if (msg.message == WmHotkey && msg.wParam == (IntPtr)HotkeyId)
                {
                    HotkeyPressed?.Invoke();
                }
            }
        }
        finally
        {
            UnregisterHotKey(IntPtr.Zero, HotkeyId);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_threadId != 0)
        {
            PostThreadMessage(_threadId, WmQuit, IntPtr.Zero, IntPtr.Zero);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMsg
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int ptX;
        public int ptY;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll", EntryPoint = "GetMessageW", SetLastError = true)]
    private static extern int GetMessage(out NativeMsg lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
