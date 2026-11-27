using System.Diagnostics;
using System.Runtime.InteropServices;
using MouseLock;
using Shortcut = MouseLock.Shortcut;

internal static class Tests
{
    private static int passed, failed, skipped;
    private static readonly List<string> lines = [];
    private static string scratch = "";
    [STAThread]
    private static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        scratch = Path.Combine(Path.GetTempPath(), "MouseLock.Tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        Log($"MouseLock verification · {DateTimeOffset.Now:O}");
        Log($"{RuntimeInformation.OSDescription}; {RuntimeInformation.FrameworkDescription}; {RuntimeInformation.ProcessArchitecture}");
        try
        {
            UnitTests();
            if (args.Contains("--native")) NativeTests();
            else Skip("Native input/ClipCursor/GUI tests (use --native on an interactive Windows desktop)");
        }
        catch (Exception ex) { failed++; Log("FAIL test harness: " + ex); }
        finally
        {
            Log($"RESULT: {passed} passed; {failed} failed; {skipped} skipped");
            int report = Array.IndexOf(args, "--report");
            if (report >= 0 && report + 1 < args.Length) File.WriteAllLines(args[report + 1], lines);
            Directory.Delete(scratch, true);
        }
        return failed == 0 ? 0 : 1;
    }
    private static void UnitTests()
    {
        Test("Default Ctrl+Alt+L / held Ctrl is valid", () => Check(Settings.Default.Validate() is null));
        Test("Reject duplicate and overlapping keyed shortcuts", () =>
        {
            Check(new Settings(new(Modifiers.Control, Keys.K), new(Modifiers.Control, Keys.K)).Validate() is not null);
            Check(new Settings(new(Modifiers.Control | Modifiers.Alt, Keys.K), new(Modifiers.Control, Keys.K)).Validate() is not null);
            Check(new Settings(new(Modifiers.Control, Keys.K), new(Modifiers.Control | Modifiers.Shift, Keys.K)).Validate() is not null);
        });
        Test("Reject empty, modifier-only toggle, bare letters, Shift-only letters and invalid key codes", () =>
        {
            foreach (var shortcut in new Shortcut[] { new(0), new(Modifiers.Control), new(0, Keys.L), new(Modifiers.Shift, Keys.L), new(Modifiers.Control, (Keys)99999) })
                Check(Settings.ValidateShortcut(shortcut, false) is not null);
            Check(Settings.ValidateShortcut(new(0), true) is not null);
        });
        Test("Reject OS-reserved Win, F12, Alt+F4, Alt+Space, Ctrl+Alt+Delete", () =>
        {
            foreach (var shortcut in new Shortcut[] { new(Modifiers.Win, Keys.L), new(Modifiers.Control, Keys.F12), new(Modifiers.Alt, Keys.F4), new(Modifiers.Alt, Keys.Space), new(Modifiers.Control | Modifiers.Alt, Keys.Delete) })
                Check(Settings.ValidateShortcut(shortcut, false) is not null);
        });
        Test("Allow modifier-only bypass and function key toggle", () =>
        {
            Check(new Settings(new(0, Keys.F8), new(Modifiers.Control | Modifiers.Shift)).Validate() is null);
            Check(new Settings(new(Modifiers.Alt, Keys.K), new(Modifiers.Control, Keys.J)).Validate() is null);
        });
        Test("Either Ctrl side; releasing one side while other is held keeps bypass", () =>
        {
            var state = new KeyState();
            var ctrl = new Shortcut(Modifiers.Control);
            state.Set(0xA2, true); Check(ctrl.IsHeld(state));
            state.Set(0xA3, true); state.Set(0xA2, false); Check(ctrl.IsHeld(state));
            state.Set(0xA3, false); Check(!ctrl.IsHeld(state));
        });
        Test("Keyed bypass allows extra keys and ends on release of any required component", () =>
        {
            var state = new KeyState(); var chord = new Shortcut(Modifiers.Control, Keys.J);
            state.Set(0xA2, true); Check(!chord.IsHeld(state));
            state.Set((int)Keys.J, true); Check(chord.IsHeld(state));
            state.Set(0xA4, true); state.Set((int)Keys.K, true); Check(chord.IsHeld(state));
            state.Set(0xA2, false); Check(!chord.IsHeld(state));
        });
        Test("Atomic settings round-trip, update, malformed/null/invalid settings fallback", () =>
        {
            var store = new SettingsStore(Path.Combine(scratch, "settings.json"));
            Check(store.Load(out var warning) == Settings.Default && warning is null);
            store.Save(Settings.Default); Check(store.Load(out warning) == Settings.Default && warning is null);
            var changed = new Settings(new(Modifiers.Alt, Keys.F9), new(Modifiers.Shift));
            store.Save(changed); Check(store.Load(out warning) == changed && warning is null);
            foreach (string invalid in new[] { "{broken", "null", "{}", "{\"Toggle\":null,\"Bypass\":null}", "{\"Toggle\":{\"Modifiers\":2,\"Key\":0},\"Bypass\":{\"Modifiers\":2}}" })
            {
                File.WriteAllText(store.Path, invalid);
                Check(store.Load(out warning) == Settings.Default && warning is not null);
                Check(File.ReadAllText(store.Path) == invalid);
            }
            Check(!Directory.EnumerateFiles(scratch, "*.tmp").Any());
        });
        Test("Negative coordinates and full monitor bounds are preserved", () =>
        {
            var desktop = new FakeDesktop(); using var engine = new LockEngine(desktop);
            engine.Toggle(false); Check(desktop.ClipBounds!.Value.Equals(desktop.Left.Bounds));
            Check(desktop.ClipBounds.Value.Left == -1920 && desktop.ClipBounds.Value.Top == -200);
            engine.Toggle(false); Check(!engine.Enabled && desktop.ClipBounds is null);
        });
        Test("Bypass releases immediately and relocks destination monitor without snap-back", () =>
        {
            var desktop = new FakeDesktop(); using var engine = new LockEngine(desktop);
            engine.Toggle(false); engine.UpdateBypass(true); Check(desktop.ClipBounds is null && engine.Enabled);
            desktop.CursorMonitor = desktop.Right;
            engine.UpdateBypass(false); Check(desktop.ClipBounds!.Value.Equals(desktop.Right.Bounds));
            engine.Unlock(); Check(desktop.ClipBounds is null);
        });
        Test("Toggle while bypass held stays free until release", () =>
        {
            var desktop = new FakeDesktop(); using var engine = new LockEngine(desktop);
            engine.Toggle(true); Check(engine.Enabled && engine.Bypassing && desktop.ClipBounds is null);
            engine.UpdateBypass(false); Check(desktop.ClipBounds is not null);
        });
        Test("Layout resizing updates same device; removed display falls back to cursor monitor", () =>
        {
            var desktop = new FakeDesktop(); using var engine = new LockEngine(desktop);
            engine.Toggle(false);
            var resized = desktop.Left with { Bounds = new(-2560, -700, 0, 740) };
            desktop.Displays = [resized, desktop.Right]; engine.RefreshLayout();
            Check(desktop.ClipBounds!.Value.Equals(resized.Bounds));
            desktop.CursorMonitor = desktop.Right; desktop.Displays = [desktop.Right]; engine.RefreshLayout();
            Check(engine.Target == desktop.Right && desktop.ClipBounds!.Value.Equals(desktop.Right.Bounds));
        });
        Test("Layout refresh during bypass does not reclip early", () =>
        {
            var desktop = new FakeDesktop(); using var engine = new LockEngine(desktop);
            engine.Toggle(false); engine.UpdateBypass(true); engine.RefreshLayout(); Check(desktop.ClipBounds is null);
        });
        Test("Session/recording suspension releases and resumes lock; disposal releases", () =>
        {
            var desktop = new FakeDesktop(); var engine = new LockEngine(desktop);
            engine.Toggle(false); engine.Suspend(true, false); Check(desktop.ClipBounds is null);
            engine.Suspend(false, false); Check(desktop.ClipBounds is not null);
            engine.Dispose(); Check(desktop.ClipBounds is null && !engine.Enabled);
        });
        Test("Repair unexpected clipping reset while locked", () =>
        {
            var desktop = new FakeDesktop(); using var engine = new LockEngine(desktop);
            engine.Toggle(false); desktop.ClipBounds = null; engine.RepairClip(); Check(desktop.ClipBounds is not null);
        });
    }

    private static void NativeTests()
    {
        var monitors = Native.Monitors();
        Log("Actual monitor bounds: " + string.Join("; ", monitors.Select(x => x.Device + " " + x.Bounds)));
        Native.GetClipCursor(out var originalClip);
        Native.GetCursorPos(out var originalPosition);
        var virtualBounds = new Native.Rect(Native.GetSystemMetrics(76), Native.GetSystemMetrics(77),
            Native.GetSystemMetrics(76) + Native.GetSystemMetrics(78), Native.GetSystemMetrics(77) + Native.GetSystemMetrics(79));
        if (!originalClip.Equals(virtualBounds)) { Skip("Native tests: another application has already clipped the cursor"); return; }
        if (new[] { 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C }.Any(x => (Native.GetAsyncKeyState(x) & 0x8000) != 0))
        { Skip("Native tests: a modifier is already physically held"); return; }
        using var focus = new Form { Text = "MouseLock verification", Size = new(520, 150), StartPosition = FormStartPosition.CenterScreen };
        focus.Show(); focus.Activate(); Pump(150);
        using var controller = new MouseController(Settings.Default);
        controller.Apply(Settings.Default, () => { });
        var errors = new List<string>(); controller.Failed += errors.Add;
        try
        {
            Test("Windows RegisterHotKey conflict is detected and previous registration survives", () =>
            {
                using var other = new NativeTestWindow();
                Check(Native.RegisterHotKey(other.Handle, 41, 1 | 2 | 4 | 0x4000, (uint)Keys.F7), "Conflict setup could not reserve Ctrl+Alt+Shift+F7: " + Marshal.GetLastWin32Error());
                try
                {
                    var changed = new Settings(new(Modifiers.Control | Modifiers.Alt | Modifiers.Shift, Keys.F7), new(Modifiers.Control));
                    ExpectFailure(() => controller.Apply(changed, () => { }));
                    Check(controller.Settings == Settings.Default);
                }
                finally { Native.UnregisterHotKey(other.Handle, 41); }
            });
            Test("Failed settings save rolls back newly reserved hotkeys", () =>
            {
                var changed = new Settings(new(Modifiers.Control | Modifiers.Shift, Keys.F9), new(Modifiers.Control));
                ExpectFailure(() => controller.Apply(changed, () => throw new IOException("Simulated disk error")));
                Check(controller.Settings == Settings.Default);
                using var other = new NativeTestWindow();
                Check(Native.RegisterHotKey(other.Handle, 42, 2 | 4 | 0x4000, (uint)Keys.F9));
                Native.UnregisterHotKey(other.Handle, 42);
            });
            Test("Global Ctrl+Alt+L toggles; keyboard repeat does not toggle twice", () =>
            {
                controller.Unlock();
                Chord(0xA2, 0xA4, (int)Keys.L);
                Check(controller.Enabled); CheckClip(Native.AtCursor().Bounds);
                Down(0xA2); Down(0xA4); Down((int)Keys.L); Down((int)Keys.L); Pump(30);
                Check(!controller.Enabled);
                Up((int)Keys.L); Up(0xA4); Up(0xA2); Pump(30);
            });
            Test("Native ClipCursor confines cursor to monitor bounds", () =>
            {
                controller.Unlock(); controller.Toggle(); Pump(30);
                var bounds = Native.AtCursor().Bounds;
                Native.SetCursorPos(bounds.Right + 100, bounds.Top + 10);
                Native.GetCursorPos(out var p);
                Check(p.X >= bounds.Left && p.X < bounds.Right); CheckClip(bounds);
            });
            Test("Low-level Ctrl transitions release and restore ClipCursor before fallback timer", () =>
            {
                Down(0xA2); Pump(5); Check(controller.Bypassing); CheckClip(virtualBounds);
                Up(0xA2); Pump(5); Check(!controller.Bypassing); CheckClip(Native.AtCursor().Bounds);
            });
            Test("Right Ctrl and simultaneous left/right Ctrl work", () =>
            {
                Down(0xA3); Pump(10); Check(controller.Bypassing);
                Down(0xA2); Up(0xA3); Pump(10); Check(controller.Bypassing);
                Up(0xA2); Pump(10); Check(!controller.Bypassing);
            });
            if (monitors.Count > 1)
                Test("Real cross-monitor movement while Ctrl held; release locks destination", () =>
                {
                    var source = Native.AtCursor(); var destination = monitors.First(x => x.Device != source.Device);
                    Down(0xA2); Pump(10);
                    Native.SetCursorPos((destination.Bounds.Left + destination.Bounds.Right) / 2, (destination.Bounds.Top + destination.Bounds.Bottom) / 2);
                    Check(Native.AtCursor().Device == destination.Device);
                    Up(0xA2); Pump(10); CheckClip(destination.Bounds);
                    Native.SetCursorPos((source.Bounds.Left + source.Bounds.Right) / 2, (source.Bounds.Top + source.Bounds.Bottom) / 2);
                    Check(Native.AtCursor().Device == destination.Device);
                });
            else Skip("Real cross-monitor movement: only one monitor is exposed");
            Test("Shortcut changes apply immediately; keyed bypass works and persists", () =>
            {
                var store = new SettingsStore(Path.Combine(scratch, "native-settings.json"));
                var changed = new Settings(new(Modifiers.Control | Modifiers.Shift, Keys.F8), new(Modifiers.Alt, Keys.J));
                controller.Apply(changed, () => store.Save(changed));
                Check(store.Load(out _) == changed);
                Down(0xA4); Down((int)Keys.J); Pump(10); Check(controller.Bypassing); CheckClip(virtualBounds);
                Up((int)Keys.J); Up(0xA4); Pump(10); Check(!controller.Bypassing);
                Chord(0xA2, 0xA4, (int)Keys.L); Check(controller.Enabled);
                Chord(0xA2, 0xA0, (int)Keys.F8); Check(!controller.Enabled);
                controller.Apply(Settings.Default, () => { });
            });
            Test("GUI records toggle chord and modifier-only bypass, applies and saves", () =>
            {
                controller.Unlock();
                var store = new SettingsStore(Path.Combine(scratch, "gui-settings.json"));
                using var form = new SettingsForm(controller, value =>
                {
                    try { controller.Apply(value, () => store.Save(value)); return null; }
                    catch (Exception ex) { return ex.Message; }
                });
                controller.RecordingInput += Forward;
                void Forward(int key, bool down, Modifiers mods)
                { if (!form.IsDisposed && form.IsRecording) form.BeginInvoke(() => form.ReceiveInput(key, down, mods)); }
                try
                {
                    form.Show(); form.Activate(); Pump(100); Check(form.ContainsFocus);
                    form.StartRecording(false); Chord(0xA2, 0xA0, (int)Keys.K);
                    Check(controller.Settings.Toggle == new Shortcut(Modifiers.Control | Modifiers.Shift, Keys.K));
                    form.StartRecording(true); Chord(0xA2, 0xA0, (int)Keys.K);
                    Check(controller.Settings.Bypass == Settings.Default.Bypass);
                    Check(form.StatusMessage.Contains("同一快捷键"));
                    form.StartRecording(true); Down(0xA0); Up(0xA0); Pump(30);
                    Check(controller.Settings.Bypass == new Shortcut(Modifiers.Shift));
                    Check(store.Load(out _) == controller.Settings);
                    form.StartRecording(false); Down((int)Keys.Escape); Up((int)Keys.Escape); Pump(30);
                    Check(!form.IsRecording);
                    form.Close();
                }
                finally { controller.RecordingInput -= Forward; controller.Apply(Settings.Default, () => { }); }
            });
            Test("Session and power suspension messages stay independent during resume", () =>
            {
                controller.Unlock(); controller.Toggle();
                SendMessage(controller.Handle, 0x2B1, 7, 0); // Session lock notification only; does not lock Windows.
                Check(controller.Suspended); CheckClip(virtualBounds);
                SendMessage(controller.Handle, 0x218, 4, 0); // Suspend notification only.
                SendMessage(controller.Handle, 0x218, 18, 0); // Automatic resume while session remains locked.
                Check(controller.Suspended); CheckClip(virtualBounds);
                SendMessage(controller.Handle, 0x2B1, 8, 0);
                Check(!controller.Suspended); CheckClip(Native.AtCursor().Bounds);
            });
            Test("Controller disposal while locked releases native clipping", () =>
            {
                controller.Unlock(); controller.Toggle(); Pump(10); controller.Dispose(); CheckClip(virtualBounds);
            });
            Test("No controller errors during native tests", () => Check(errors.Count == 0, string.Join("; ", errors)));
            Skip("Physical monitor unplug/rearrange, mixed-DPI hardware, sleep/resume, UAC/secure desktop and elevated/fullscreen apps require manual hardware tests");
        }
        finally
        {
            foreach (int key in new[] { (int)Keys.L, (int)Keys.K, (int)Keys.J, (int)Keys.F8, 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5 }) Up(key);
            controller.Dispose(); Native.ClipCursor(0); Native.SetCursorPos(originalPosition.X, originalPosition.Y);
            focus.Close(); Pump(30);
        }
    }
    private static void CheckClip(Native.Rect expected) { Check(Native.GetClipCursor(out var actual)); Check(actual.Equals(expected), $"Expected clip {expected}, got {actual}"); }
    private static void Chord(params int[] keys) { foreach (int key in keys) Down(key); Pump(20); foreach (int key in keys.Reverse()) Up(key); Pump(30); }
    private static void Pump(int milliseconds)
    { var watch = Stopwatch.StartNew(); do { Application.DoEvents(); Thread.Sleep(1); } while (watch.ElapsedMilliseconds < milliseconds); }
    private static void Test(string name, Action action)
    {
        try { action(); passed++; Log("PASS " + name); }
        catch (Exception ex) { failed++; Log("FAIL " + name + ": " + ex.Message); }
    }
    private static void Check(bool condition, string message = "Assertion failed") { if (!condition) throw new Exception(message); }
    private static void ExpectFailure(Action action) { bool threw = false; try { action(); } catch { threw = true; } Check(threw, "Expected failure"); }
    private static void Skip(string message) { skipped++; Log("SKIP " + message); }
    private static void Log(string text) { lines.Add(text); Console.WriteLine(text); }

    [StructLayout(LayoutKind.Sequential)] private struct Input { public uint Type; public InputUnion Data; }
    [StructLayout(LayoutKind.Explicit)] private struct InputUnion { [FieldOffset(0)] public KeyboardInput Keyboard; [FieldOffset(0)] public MouseInput Mouse; }
    [StructLayout(LayoutKind.Sequential)] private struct KeyboardInput { public ushort Key, Scan; public uint Flags, Time; public nuint Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct MouseInput { public int X, Y; public uint Data, Flags, Time; public nuint Extra; }
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);
    private static void Down(int key) => Send(key, false);
    private static void Up(int key) => Send(key, true);
    private static void Send(int key, bool up)
    {
        uint flags = (up ? 2u : 0) | (key is 0xA3 or 0xA5 ? 1u : 0);
        var input = new Input { Type = 1, Data = new InputUnion { Keyboard = new KeyboardInput { Key = (ushort)key, Flags = flags } } };
        Check(SendInput(1, [input], Marshal.SizeOf<Input>()) == 1, "SendInput failed: " + Marshal.GetLastWin32Error());
        Application.DoEvents();
    }
    private sealed class NativeTestWindow : NativeWindow, IDisposable
    {
        public NativeTestWindow() => CreateHandle(new CreateParams { Caption = "MouseLock.Tests.NativeWindow" });
        public void Dispose() => DestroyHandle();
    }
    private sealed class FakeDesktop : IDesktop
    {
        public Native.Monitor Left { get; } = new("LEFT", new(-1920, -200, 0, 880));
        public Native.Monitor Right { get; } = new("RIGHT", new(0, 0, 2560, 1440));
        public Native.Monitor CursorMonitor;
        public IReadOnlyList<Native.Monitor> Displays;
        public Native.Rect? ClipBounds;
        public FakeDesktop() { CursorMonitor = Left; Displays = [Left, Right]; }
        public Native.Monitor AtCursor() => CursorMonitor;
        public IReadOnlyList<Native.Monitor> Monitors() => Displays;
        public void Clip(Native.Rect bounds) => ClipBounds = bounds;
        public void Release() => ClipBounds = null;
        public bool IsClippedTo(Native.Rect bounds) => ClipBounds?.Equals(bounds) == true;
    }
}
