using System.ComponentModel;

namespace MouseLock;

internal sealed class HotkeyRegistry(nint window) : IDisposable
{
    private Dictionary<Shortcut, int> registrations = [];
    private int nextId = 100;
    public Settings? Current { get; private set; }
    public bool IsToggle(int id) => Current is not null && registrations.TryGetValue(Current.Toggle, out int active) && active == id;

    public void Apply(Settings settings, Action persist)
    {
        if (settings.Validate() is { } error) throw new InvalidDataException(error);
        var wanted = new HashSet<Shortcut> { settings.Toggle };
        if (settings.Bypass.Key != Keys.None) wanted.Add(settings.Bypass);
        var added = new Dictionary<Shortcut, int>();
        try
        {
            foreach (var shortcut in wanted)
            {
                if (registrations.ContainsKey(shortcut)) continue;
                int id = nextId++;
                if (id > 0xBFFF) throw new InvalidOperationException("快捷键修改次数达到上限，请重启应用。旧设置继续有效。");
                if (!Native.RegisterHotKey(window, id, (uint)shortcut.Modifiers | 0x4000, (uint)shortcut.Key))
                {
                    var cause = Native.Error("注册快捷键失败");
                    string detail = cause.NativeErrorCode == 1409 ? "已被其他程序占用或被系统保留，请换一个组合。" : "无法注册：" + cause.Message;
                    throw new Win32Exception(cause.NativeErrorCode, $"{shortcut}：{detail}（Windows {cause.NativeErrorCode}）。旧设置继续有效。");
                }
                added.Add(shortcut, id);
            }
            // Keep previous registrations until both reservation and disk save succeed.
            persist();
        }
        catch
        {
            foreach (int id in added.Values) Native.UnregisterHotKey(window, id);
            throw;
        }
        foreach (var pair in registrations.Where(x => !wanted.Contains(x.Key))) Native.UnregisterHotKey(window, pair.Value);
        registrations = registrations.Where(x => wanted.Contains(x.Key)).Concat(added).ToDictionary();
        Current = settings;
    }

    public void Dispose()
    {
        foreach (int id in registrations.Values) Native.UnregisterHotKey(window, id);
        registrations.Clear();
    }
}
