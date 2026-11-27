using System.Text.Json;

namespace MouseLock;

[Flags]
public enum Modifiers : uint { None = 0, Alt = 1, Control = 2, Shift = 4, Win = 8 }

public sealed record Shortcut(Modifiers Modifiers, Keys Key = Keys.None)
{
    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(Modifiers.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(Modifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(Modifiers.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(Modifiers.Win)) parts.Add("Win");
        if (Key != Keys.None) parts.Add(Key is >= Keys.D0 and <= Keys.D9 ? ((int)Key - (int)Keys.D0).ToString() : Key.ToString());
        return string.Join(" + ", parts);
    }

    public bool IsHeld(KeyState state) =>
        (state.Modifiers & Modifiers) == Modifiers && (Key == Keys.None || state.IsDown((int)Key));
}

public sealed record Settings(Shortcut Toggle, Shortcut Bypass)
{
    public static Settings Default => new(new(Modifiers.Control | Modifiers.Alt, Keys.L), new(Modifiers.Control));

    public string? Validate()
    {
        if (Toggle is null || Bypass is null) return "两组快捷键都不能为空。";
        var error = ValidateShortcut(Toggle, false) ?? ValidateShortcut(Bypass, true);
        if (error is not null) return error;
        if (Toggle == Bypass) return "锁定与临时跨屏不能使用同一快捷键。";
        if (Bypass.Key != Keys.None && Toggle.Key == Bypass.Key &&
            ((Toggle.Modifiers & Bypass.Modifiers) == Bypass.Modifiers ||
             (Toggle.Modifiers & Bypass.Modifiers) == Toggle.Modifiers))
            return "两组快捷键包含相同主键且互相重叠，请换一个主键。";
        return null;
    }

    public static string? ValidateShortcut(Shortcut s, bool bypass)
    {
        if ((s.Modifiers & ~(Modifiers.Control | Modifiers.Alt | Modifiers.Shift)) != 0)
            return "Win 组合键留给 Windows；请选择 Ctrl、Alt 或 Shift。";
        if (s.Key == Keys.None)
            return bypass && s.Modifiers != Modifiers.None ? null : "锁定快捷键需要一个字母、数字、F1–F11 或导航主键。";
        bool valid = s.Key is >= Keys.A and <= Keys.Z or >= Keys.D0 and <= Keys.D9 or >= Keys.F1 and <= Keys.F11
            or Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp
            or Keys.PageDown or Keys.Insert or Keys.Delete or Keys.Space;
        if (!valid) return "无效主键。支持字母、数字、F1–F11、空格和导航键；F12 等系统键不可用。";
        if (s.Modifiers == Modifiers.None && !(s.Key is >= Keys.F1 and <= Keys.F11))
            return "字母、数字、空格或导航键必须搭配 Ctrl 或 Alt。";
        if (s.Modifiers == Modifiers.Shift) return "请搭配 Ctrl 或 Alt，避免影响正常输入。";
        if (s.Modifiers.HasFlag(Modifiers.Control | Modifiers.Alt) && s.Key == Keys.Delete ||
            s.Modifiers.HasFlag(Modifiers.Alt) && s.Key == Keys.F4 ||
            s.Modifiers == Modifiers.Alt && s.Key == Keys.Space)
            return "这是系统保留组合，请选择其他快捷键。";
        return null;
    }
}

public sealed class KeyState
{
    private readonly bool[] down = new bool[256];
    public bool IsDown(int key) => key is >= 0 and < 256 && down[key];
    public void Set(int key, bool pressed) { if (key is >= 0 and < 256) down[key] = pressed; }
    public Modifiers Modifiers =>
        (IsDown(0xA2) || IsDown(0xA3) || IsDown(0x11) ? Modifiers.Control : 0) |
        (IsDown(0xA4) || IsDown(0xA5) || IsDown(0x12) ? Modifiers.Alt : 0) |
        (IsDown(0xA0) || IsDown(0xA1) || IsDown(0x10) ? Modifiers.Shift : 0) |
        (IsDown(0x5B) || IsDown(0x5C) ? Modifiers.Win : 0);
    public void Refresh()
    {
        // A hook runs before GetAsyncKeyState is updated. Only poll outside the hook.
        for (int i = 0; i < 256; i++) down[i] = (Native.GetAsyncKeyState(i) & 0x8000) != 0;
        down[0x10] = down[0x11] = down[0x12] = false;
    }
    public static bool IsModifier(int key) => key is 0x10 or 0x11 or 0x12 or >= 0xA0 and <= 0xA5 or 0x5B or 0x5C;
}

public sealed class SettingsStore(string path)
{
    public string Path { get; } = path;
    public Settings Load(out string? warning)
    {
        warning = null;
        if (!File.Exists(Path)) return Settings.Default;
        try
        {
            var value = JsonSerializer.Deserialize<Settings>(File.ReadAllText(Path));
            if (value is null || value.Validate() is { } error) throw new InvalidDataException(value?.Validate() ?? "配置为空");
            return value;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            warning = "配置无法读取，暂用默认快捷键。原文件保留；点击应用后才会覆盖。\n" + ex.Message;
            return Settings.Default;
        }
    }

    public void Save(Settings settings)
    {
        if (settings.Validate() is { } error) throw new InvalidDataException(error);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!);
        string temp = Path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, settings, new JsonSerializerOptions { WriteIndented = true });
                stream.Flush(true);
            }
            if (File.Exists(Path)) File.Replace(temp, Path, null);
            else File.Move(temp, Path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
