using System.Runtime.InteropServices;

namespace MouseLock;

internal sealed class MouseController : NativeWindow, IDisposable
{
    private readonly Native.HookProc hookProc;
    private nint hook;
    private readonly KeyState keys = new();
    private readonly LockEngine engine = new(new WindowsDesktop());
    private readonly HotkeyRegistry hotkeys;
    private readonly System.Windows.Forms.Timer timer;
    private long lastLayout;
    private bool disposed, recording, sessionSuspended, powerSuspended;
    public Settings Settings { get; private set; }
    public bool Enabled => engine.Enabled;
    public bool Bypassing => engine.Bypassing;
    public bool Suspended => engine.Suspended;
    public string? Device => engine.Target?.Device;
    public event Action? Changed;
    public event Action<string>? Failed;
    public event Action<int, bool, Modifiers>? RecordingInput;

    public MouseController(Settings settings)
    {
        Settings = settings;
        // A hidden top-level window receives display, power and session broadcasts.
        CreateHandle(new CreateParams { Caption = "MouseLock.MessageWindow", ExStyle = 0x80 });
        hotkeys = new(Handle);
        hookProc = KeyboardHook;
        timer = new() { Interval = 100 };
        try
        {
            keys.Refresh();
            hook = Native.SetWindowsHookEx(13, hookProc, Native.GetModuleHandle(null), 0);
            if (hook == 0) throw Native.Error("安装键盘监听失败");
            if (!Native.WTSRegisterSessionNotification(Handle, 0)) throw Native.Error("注册会话通知失败");
            timer.Tick += (_, _) => Guard(() =>
            {
                keys.Refresh();
                engine.UpdateBypass(Settings.Bypass.IsHeld(keys));
                if (Environment.TickCount64 - lastLayout > 1000)
                {
                    lastLayout = Environment.TickCount64;
                    engine.RefreshLayout();
                }
                engine.RepairClip();
            });
            timer.Start();
        }
        catch { Dispose(); throw; }
    }

    public void Apply(Settings settings, Action persist)
    {
        hotkeys.Apply(settings, persist);
        Settings = settings;
        keys.Refresh();
        Guard(() => engine.UpdateBypass(Settings.Bypass.IsHeld(keys)));
        Changed?.Invoke();
    }
    public void Toggle()
    {
        keys.Refresh();
        Guard(() => engine.Toggle(Settings.Bypass.IsHeld(keys)));
        Changed?.Invoke();
    }
    public void Unlock() { Guard(engine.Unlock); Changed?.Invoke(); }
    public void SetRecording(bool value)
    {
        recording = value;
        keys.Refresh();
        Guard(() => engine.Suspend(recording || sessionSuspended || powerSuspended, Settings.Bypass.IsHeld(keys)));
        Changed?.Invoke();
    }

    private nint KeyboardHook(int code, nint message, nint data)
    {
        if (code >= 0 && !disposed)
        {
            try
            {
                var input = Marshal.PtrToStructure<Native.KeyboardData>(data);
                bool down = message == 0x100 || message == 0x104;
                bool up = message == 0x101 || message == 0x105;
                if (down || up)
                {
                    // Track event state directly: GetAsyncKeyState is stale inside a low-level hook.
                    keys.Set((int)input.Key, down);
                    bool oldBypass = engine.Bypassing;
                    engine.UpdateBypass(Settings.Bypass.IsHeld(keys));
                    if (recording) RecordingInput?.Invoke((int)input.Key, down, keys.Modifiers);
                    if (oldBypass != engine.Bypassing) Changed?.Invoke();
                }
            }
            catch (Exception ex) { Fail(ex); }
        }
        // Never consume keyboard input; Ctrl remains usable by the foreground application.
        return Native.CallNextHookEx(hook, code, message, data);
    }

    protected override void WndProc(ref Message m)
    {
        if (!disposed)
        {
            switch (m.Msg)
            {
                case 0x312: // WM_HOTKEY
                    if (!recording && !sessionSuspended && !powerSuspended && hotkeys.IsToggle((int)m.WParam)) Toggle();
                    break;
                case 0x7E: // WM_DISPLAYCHANGE
                case 0x1A: // WM_SETTINGCHANGE
                case 0x2E0: // WM_DPICHANGED
                    lastLayout = 0; // Read fresh physical monitor bounds on the next tick.
                    break;
                case 0x2B1: // WM_WTSSESSION_CHANGE
                    if ((int)m.WParam is 2 or 4 or 6 or 7) SetSessionSuspended(true);
                    else if ((int)m.WParam is 1 or 3 or 8) SetSessionSuspended(false);
                    break;
                case 0x218: // WM_POWERBROADCAST
                    if ((int)m.WParam == 4) SetPowerSuspended(true);
                    else if ((int)m.WParam is 7 or 18) SetPowerSuspended(false);
                    break;
                case 0x11: // WM_QUERYENDSESSION
                    Unlock();
                    m.Result = 1;
                    return;
                case 0x16: // WM_ENDSESSION
                    if (m.WParam != 0) { Unlock(); Application.ExitThread(); }
                    break;
            }
        }
        base.WndProc(ref m);
    }

    private void SetSessionSuspended(bool value)
    {
        sessionSuspended = value;
        keys.Refresh();
        Guard(() => engine.Suspend(recording || value || powerSuspended, Settings.Bypass.IsHeld(keys)));
        Changed?.Invoke();
    }
    private void SetPowerSuspended(bool value)
    {
        powerSuspended = value;
        keys.Refresh();
        Guard(() => engine.Suspend(recording || sessionSuspended || value, Settings.Bypass.IsHeld(keys)));
        Changed?.Invoke();
    }
    private void Guard(Action action)
    {
        bool previous = engine.Bypassing;
        try { action(); }
        catch (Exception ex) { Fail(ex); }
        if (previous != engine.Bypassing) Changed?.Invoke();
    }
    private void Fail(Exception ex)
    {
        try { engine.Unlock(); } catch { Native.ClipCursor(0); }
        Failed?.Invoke(ex.Message + "\n已解除锁定。");
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        timer.Stop();
        timer.Dispose();
        try { engine.Dispose(); } finally
        {
            if (hook != 0) { Native.UnhookWindowsHookEx(hook); hook = 0; }
            hotkeys.Dispose();
            Native.WTSUnRegisterSessionNotification(Handle);
            DestroyHandle();
        }
    }
}
