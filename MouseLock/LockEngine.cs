namespace MouseLock;

internal interface IDesktop
{
    Native.Monitor AtCursor();
    IReadOnlyList<Native.Monitor> Monitors();
    void Clip(Native.Rect bounds);
    void Release();
    bool IsClippedTo(Native.Rect bounds);
}

internal sealed class WindowsDesktop : IDesktop
{
    public Native.Monitor AtCursor() => Native.AtCursor();
    public IReadOnlyList<Native.Monitor> Monitors() => Native.Monitors();
    public void Clip(Native.Rect bounds) { if (!Native.ClipCursor(ref bounds)) throw Native.Error("限制鼠标失败"); }
    public void Release() { if (!Native.ClipCursor(0)) throw Native.Error("释放鼠标失败"); }
    public bool IsClippedTo(Native.Rect bounds) => Native.GetClipCursor(out var rect) && rect.Equals(bounds);
}

internal sealed class LockEngine(IDesktop desktop) : IDisposable
{
    public bool Enabled { get; private set; }
    public bool Bypassing { get; private set; }
    public bool Suspended { get; private set; }
    public Native.Monitor? Target { get; private set; }
    private bool ownsClip;

    public void Toggle(bool bypassHeld)
    {
        if (Enabled) { Unlock(); return; }
        Target = desktop.AtCursor();
        Enabled = true;
        Bypassing = bypassHeld;
        if (!Bypassing && !Suspended) Apply();
    }

    public void UpdateBypass(bool held)
    {
        if (!Enabled || Suspended || Bypassing == held) return;
        Bypassing = held;
        if (held) ReleaseOwned();
        else { Target = desktop.AtCursor(); Apply(); }
    }

    public void Suspend(bool value, bool bypassHeld)
    {
        if (Suspended == value) return;
        Suspended = value;
        if (value) ReleaseOwned();
        else if (Enabled)
        {
            Bypassing = bypassHeld;
            RefreshLayout();
        }
    }

    public void RefreshLayout()
    {
        if (!Enabled || Suspended) return;
        var monitors = desktop.Monitors();
        Target = monitors.FirstOrDefault(x => x.Device == Target?.Device) ?? desktop.AtCursor();
        if (!Bypassing) Apply();
    }

    public void RepairClip()
    {
        if (Enabled && !Bypassing && !Suspended && Target is not null && !desktop.IsClippedTo(Target.Bounds)) Apply();
    }

    private void Apply()
    {
        if (Target is null) return;
        // Mark ownership before the API call so an exception also takes the release path.
        ownsClip = true;
        desktop.Clip(Target.Bounds);
    }
    private void ReleaseOwned()
    {
        if (!ownsClip) return;
        desktop.Release();
        ownsClip = false;
    }
    public void Unlock()
    {
        Enabled = false;
        Bypassing = false;
        Target = null;
        ReleaseOwned();
    }
    public void Dispose() => Unlock();
}
