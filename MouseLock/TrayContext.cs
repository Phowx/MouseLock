using System.Runtime.InteropServices;

namespace MouseLock;

internal sealed class TrayContext : ApplicationContext
{
    private readonly SettingsStore store;
    private readonly MouseController controller;
    private readonly Control dispatch = new();
    private readonly NotifyIcon tray;
    private readonly ToolStripMenuItem toggleItem, statusItem;
    private readonly Icon unlockedIcon = MakeIcon(Color.SlateGray, false), lockedIcon = MakeIcon(Color.SeaGreen, true), bypassIcon = MakeIcon(Color.DarkOrange, false);
    private SettingsForm? settingsForm;
    private bool updatePending, disposing;
    private string? startupWarning;

    public TrayContext(SettingsStore store)
    {
        this.store = store;
        Settings settings = store.Load(out startupWarning);
        dispatch.CreateControl();
        controller = new(settings);
        controller.Changed += QueueUpdate;
        controller.Failed += text => Post(() =>
        {
            tray!.ShowBalloonTip(5000, "MouseLock · 已释放鼠标", text, ToolTipIcon.Warning);
            UpdateTray();
        });
        controller.RecordingInput += (key, down, mods) =>
        {
            if (settingsForm is { IsRecording: true } target)
                Post(() => { if (!target.IsDisposed) target.ReceiveInput(key, down, mods); });
        };
        var menu = new ContextMenuStrip();
        statusItem = new("已解锁") { Enabled = false };
        toggleItem = new("锁定当前屏幕", null, (_, _) => controller.Toggle());
        menu.Items.Add(statusItem);
        menu.Items.Add(toggleItem);
        menu.Items.Add("立即解锁", null, (_, _) => controller.Unlock());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("快捷键设置…", null, (_, _) => ShowSettings());
        menu.Items.Add("退出", null, (_, _) => ExitThread());
        tray = new NotifyIcon { Icon = unlockedIcon, Text = "MouseLock · 已解锁", ContextMenuStrip = menu, Visible = true };
        tray.DoubleClick += (_, _) => ShowSettings();
        try { controller.Apply(settings, () => { }); }
        catch (Exception ex) { startupWarning = (startupWarning is null ? "" : startupWarning + "\n") + ex.Message; }
        UpdateTray();
        // First launch presents the shortcuts; later launches stay in the tray.
        if (!File.Exists(store.Path) || startupWarning is not null) Post(ShowSettings);
    }
    internal void ShowSettings()
    {
        if (settingsForm is { IsDisposed: false }) { settingsForm.Show(); settingsForm.Activate(); return; }
        settingsForm = new(controller, ApplySettings, startupWarning);
        startupWarning = null;
        settingsForm.Show();
    }
    private string? ApplySettings(Settings settings)
    {
        try { controller.Apply(settings, () => store.Save(settings)); return null; }
        catch (Exception ex) { return ex.Message; }
    }
    private void Post(Action action)
    {
        if (!disposing && !dispatch.IsDisposed) dispatch.BeginInvoke(action);
    }
    private void QueueUpdate()
    {
        if (updatePending || disposing) return;
        updatePending = true;
        Post(() => { updatePending = false; UpdateTray(); });
    }
    private void UpdateTray()
    {
        string state = !controller.Enabled ? "已解锁" : controller.Suspended ? "锁定暂停" : controller.Bypassing ? "临时跨屏" : "已锁定";
        tray.Text = $"MouseLock · {state}";
        tray.Icon = !controller.Enabled ? unlockedIcon : controller.Bypassing || controller.Suspended ? bypassIcon : lockedIcon;
        statusItem.Text = state + (controller.Device is null ? "" : " · " + controller.Device);
        toggleItem.Text = (controller.Enabled ? "解锁" : "锁定当前屏幕") + $"  ({controller.Settings.Toggle})";
    }
    protected override void ExitThreadCore() { Dispose(); base.ExitThreadCore(); }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !this.disposing)
        {
            this.disposing = true;
            settingsForm?.Dispose();
            controller.Dispose();
            tray.Visible = false;
            tray.ContextMenuStrip?.Dispose();
            tray.Dispose();
            dispatch.Dispose();
            unlockedIcon.Dispose(); lockedIcon.Dispose(); bypassIcon.Dispose();
        }
        base.Dispose(disposing);
    }
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DestroyIcon(nint icon);
    private static Icon MakeIcon(Color color, bool locked)
    {
        using var bitmap = new Bitmap(32, 32);
        using (var graphics = Graphics.FromImage(bitmap))
        using (var pen = new Pen(color, 3.6f))
        using (var brush = new SolidBrush(color))
        {
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            graphics.DrawArc(pen, locked ? 9 : 15, 4, 14, 18, 180, 180);
            graphics.FillRoundedRectangle(brush, new Rectangle(5, 14, 23, 16), new Size(4, 4));
            graphics.FillEllipse(Brushes.White, 14, 19, 5, 5);
        }
        nint handle = bitmap.GetHicon();
        try { using var borrowed = Icon.FromHandle(handle); return (Icon)borrowed.Clone(); }
        finally { DestroyIcon(handle); }
    }
}
