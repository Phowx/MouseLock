using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace MouseLock;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (args.Length == 2 && args[0] == "--diagnostics")
        {
            File.WriteAllText(args[1], JsonSerializer.Serialize(new
            {
                Version = "1.0.0", Runtime = RuntimeInformation.FrameworkDescription,
                Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
                OS = RuntimeInformation.OSDescription,
                Monitors = Native.Monitors().Select(m => new { m.Device, Bounds = m.Bounds.ToString() }),
                SettingsPath = DefaultSettingsPath
            }, new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }
        string settingsPath = args.Length == 2 && args[0] == "--settings" ? Path.GetFullPath(args[1]) : DefaultSettingsPath;
        using var mutex = new Mutex(true, @"Local\MouseLock.Utility.9D9035D4", out bool firstInstance);
        if (!firstInstance)
        {
            MessageBox.Show("MouseLock 已在运行。请从系统托盘打开设置。", "MouseLock", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Native.ClipCursor(0);
        AppDomain.CurrentDomain.UnhandledException += (_, _) => Native.ClipCursor(0);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Exception? uiFailure = null;
        Application.ThreadException += (_, e) =>
        {
            Native.ClipCursor(0);
            uiFailure = e.Exception;
            Application.ExitThread();
        };
        try
        {
            using (var context = new TrayContext(new(settingsPath))) Application.Run(context);
            // Dispose the controller and stop its repair timer before opening an error dialog.
            if (uiFailure is not null)
            {
                MessageBox.Show(uiFailure.Message + "\n鼠标已释放，程序已退出。", "MouseLock", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
            return 0;
        }
        catch (Exception ex)
        {
            Native.ClipCursor(0);
            MessageBox.Show(ex.Message, "MouseLock 启动失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
        finally { Native.ClipCursor(0); }
    }

    internal static string DefaultSettingsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MouseLock", "settings.json");
}
