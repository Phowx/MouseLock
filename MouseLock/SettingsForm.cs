namespace MouseLock;

internal sealed class SettingsForm : Form
{
    private readonly MouseController controller;
    private readonly Func<Settings, string?> apply;
    private readonly TextBox toggle = new(), bypass = new();
    private readonly Label message = new();
    private readonly Button recordToggle = new() { Text = "录制…" }, recordBypass = new() { Text = "录制…" };
    private bool? recordingBypass;
    private Modifiers peakModifiers;
    internal bool IsRecording => recordingBypass.HasValue;
    internal string StatusMessage => message.Text;

    public SettingsForm(MouseController controller, Func<Settings, string?> apply, string? warning = null)
    {
        SuspendLayout();
        this.controller = controller;
        this.apply = apply;
        Text = "MouseLock · 快捷键设置";
        Font = new Font("Microsoft YaHei UI", 10);
        ClientSize = new Size(620, 420);
        MinimumSize = new Size(640, 460);
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        Icon = SystemIcons.Application;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(22), ColumnCount = 4, RowCount = 9 };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new(SizeType.Absolute, 95));
        layout.ColumnStyles.Add(new(SizeType.Absolute, 85));
        layout.ColumnStyles.Add(new(SizeType.Absolute, 4));
        Controls.Add(layout);
        AddWide(layout, new Label { Text = "鼠标显示器锁定", Font = new Font(Font, FontStyle.Bold), AutoSize = true }, 0);
        AddWide(layout, new Label { Text = "锁定 / 解锁（全局快捷键）", AutoSize = true, Margin = new Padding(0, 14, 0, 7) }, 1);
        ConfigureField(toggle, "锁定 / 解锁快捷键");
        ConfigureField(bypass, "临时跨屏快捷键");
        layout.Controls.Add(toggle, 0, 2);
        layout.Controls.Add(recordToggle, 1, 2);
        recordToggle.AutoSize = recordBypass.AutoSize = true;
        recordToggle.Dock = recordBypass.Dock = DockStyle.Fill;
        var editToggle = new Button { Text = "编辑…", AutoSize = true };
        layout.Controls.Add(editToggle, 2, 2);
        AddWide(layout, new Label { Text = "临时跨屏（按住有效）", AutoSize = true, Margin = new Padding(0, 16, 0, 7) }, 3);
        layout.Controls.Add(bypass, 0, 4);
        layout.Controls.Add(recordBypass, 1, 4);
        var editBypass = new Button { Text = "编辑…", AutoSize = true };
        layout.Controls.Add(editBypass, 2, 4);
        AddWide(layout, new Label
        {
            Text = "按住临时跨屏键可跨屏；松开后锁定鼠标当前所在屏幕。\n录制后或编辑保存后立即生效并保存。录制时暂时释放鼠标。\n默认为 Ctrl，支持左右键；按住时可同时使用其他按键。",
            AutoSize = true, Margin = new Padding(0, 15, 0, 10), MaximumSize = new Size(570, 0)
        }, 5);
        message.AutoSize = true;
        message.MaximumSize = new Size(565, 0);
        message.AccessibleName = "设置状态";
        AddWide(layout, message, 6);
        layout.RowStyles.Clear();
        for (int i = 0; i < 7; i++) layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        var footer = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        var close = new Button { Text = "关闭", AutoSize = true };
        var exit = new Button { Text = "退出程序", AutoSize = true };
        var defaults = new Button { Text = "恢复默认", AutoSize = true };
        footer.Controls.Add(close);
        footer.Controls.Add(exit);
        footer.Controls.Add(defaults);
        AddWide(layout, footer, 8);
        close.Click += (_, _) => Close();
        exit.Click += (_, _) => { StopRecording(); Application.ExitThread(); };
        defaults.Click += (_, _) => { StopRecording(); Save(Settings.Default); };
        recordToggle.Click += (_, _) => StartRecording(false);
        recordBypass.Click += (_, _) => StartRecording(true);
        editToggle.Click += (_, _) => Edit(false);
        editBypass.Click += (_, _) => Edit(true);
        Deactivate += (_, _) => StopRecording();
        FormClosing += (_, _) => StopRecording();
        RefreshFields();
        ShowStatus(warning ?? "设置仅保存在此电脑。首次运行保持解锁。", warning is not null);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ResumeLayout(true);
    }

    private static void AddWide(TableLayoutPanel layout, Control control, int row)
    { layout.Controls.Add(control, 0, row); layout.SetColumnSpan(control, 3); }
    private static void ConfigureField(TextBox box, string name)
    { box.ReadOnly = true; box.Dock = DockStyle.Fill; box.AccessibleName = name; box.TabStop = false; }
    private void RefreshFields()
    { toggle.Text = controller.Settings.Toggle.ToString(); bypass.Text = controller.Settings.Bypass.ToString(); }
    internal void StartRecording(bool forBypass)
    {
        if (recordingBypass == forBypass) { StopRecording(); return; }
        StopRecording();
        recordingBypass = forBypass;
        peakModifiers = Modifiers.None;
        controller.SetRecording(true);
        (forBypass ? recordBypass : recordToggle).Text = "取消录制";
        ShowStatus(forBypass ? "请按组合键，或按住修饰键后松开。Esc 取消。" : "请按完整组合键。Esc 取消。", false);
    }
    internal void StopRecording()
    {
        if (!IsRecording) return;
        recordingBypass = null;
        controller.SetRecording(false);
        recordToggle.Text = recordBypass.Text = "录制…";
        RefreshFields();
    }
    internal void ReceiveInput(int key, bool down, Modifiers modifiers)
    {
        if (recordingBypass is not { } forBypass || !ContainsFocus) return;
        if (key == (int)Keys.Escape && down) { StopRecording(); ShowStatus("已取消录制。", false); return; }
        if (KeyState.IsModifier(key))
        {
            peakModifiers |= modifiers;
            if (!down && modifiers == Modifiers.None && peakModifiers != Modifiers.None)
                FinishRecording(forBypass, new(peakModifiers));
            return;
        }
        if (down) FinishRecording(forBypass, new(modifiers, (Keys)key));
    }
    private void FinishRecording(bool forBypass, Shortcut shortcut)
    {
        StopRecording();
        var settings = controller.Settings;
        Save(forBypass ? settings with { Bypass = shortcut } : settings with { Toggle = shortcut });
    }
    private void Edit(bool forBypass)
    {
        StopRecording();
        using var editor = new ShortcutEditor(forBypass ? controller.Settings.Bypass : controller.Settings.Toggle, forBypass);
        if (editor.ShowDialog(this) != DialogResult.OK || editor.Result is null) return;
        var settings = controller.Settings;
        Save(forBypass ? settings with { Bypass = editor.Result } : settings with { Toggle = editor.Result });
    }
    private void Save(Settings settings)
    {
        string? error = apply(settings);
        RefreshFields();
        ShowStatus(error ?? "已应用并保存。无需重启。", error is not null);
    }
    private void ShowStatus(string text, bool error)
    { message.Text = text; message.ForeColor = error ? Color.Firebrick : Color.FromArgb(45, 95, 65); }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) => IsRecording || base.ProcessCmdKey(ref msg, keyData);
}

internal sealed class ShortcutEditor : Form
{
    public Shortcut? Result { get; private set; }
    public ShortcutEditor(Shortcut current, bool bypass)
    {
        SuspendLayout();
        Text = bypass ? "编辑临时跨屏快捷键" : "编辑锁定 / 解锁快捷键";
        Font = new Font("Microsoft YaHei UI", 10);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = false;
        ClientSize = new Size(440, 225);
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), FlowDirection = FlowDirection.TopDown, WrapContents = false };
        Controls.Add(panel);
        var mods = new FlowLayoutPanel { AutoSize = true };
        var ctrl = new CheckBox { Text = "Ctrl", AutoSize = true, Checked = current.Modifiers.HasFlag(Modifiers.Control) };
        var alt = new CheckBox { Text = "Alt", AutoSize = true, Checked = current.Modifiers.HasFlag(Modifiers.Alt) };
        var shift = new CheckBox { Text = "Shift", AutoSize = true, Checked = current.Modifiers.HasFlag(Modifiers.Shift) };
        mods.Controls.AddRange([ctrl, alt, shift]);
        panel.Controls.Add(mods);
        var key = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 390, AccessibleName = "主键" };
        var choices = new List<Keys>();
        if (bypass) choices.Add(Keys.None);
        choices.AddRange(Enumerable.Range((int)Keys.A, 26).Select(x => (Keys)x));
        choices.AddRange(Enumerable.Range((int)Keys.D0, 10).Select(x => (Keys)x));
        choices.AddRange(Enumerable.Range((int)Keys.F1, 11).Select(x => (Keys)x));
        choices.AddRange([Keys.Space, Keys.Left, Keys.Right, Keys.Up, Keys.Down, Keys.Home, Keys.End, Keys.PageUp, Keys.PageDown, Keys.Insert, Keys.Delete]);
        foreach (var choice in choices) key.Items.Add(choice == Keys.None ? "无主键（仅按住修饰键）" : new Shortcut(Modifiers.None, choice).ToString());
        key.SelectedIndex = Math.Max(0, choices.IndexOf(current.Key));
        panel.Controls.Add(key);
        var error = new Label { AutoSize = true, MaximumSize = new Size(390, 0), ForeColor = Color.Firebrick };
        panel.Controls.Add(error);
        var save = new Button { Text = "保存并应用", AutoSize = true };
        panel.Controls.Add(save);
        AcceptButton = save;
        save.Click += (_, _) =>
        {
            var value = new Shortcut((ctrl.Checked ? Modifiers.Control : 0) | (alt.Checked ? Modifiers.Alt : 0) |
                (shift.Checked ? Modifiers.Shift : 0), choices[key.SelectedIndex]);
            if (Settings.ValidateShortcut(value, bypass) is { } problem) { error.Text = problem; return; }
            Result = value;
            DialogResult = DialogResult.OK;
        };
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ResumeLayout(true);
    }
}
