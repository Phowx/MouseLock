# MouseLock

Windows 11 x64 系统托盘鼠标锁屏工具，C# / .NET 10 / WinForms。无需管理员权限，无第三方运行库、网络服务或遥测代码。

## 运行

从 [GitHub Releases](https://github.com/Phowx/MouseLock/releases/latest) 下载 Windows x64 版。

双击 `MouseLock.exe`，无需安装 .NET。首次启动打开设置，鼠标保持解锁；关闭设置后继续在托盘运行。右键托盘图标可锁定、立即解锁、打开设置或退出，双击图标打开设置。

- **Ctrl + Alt + L**：锁定鼠标当前所在显示器，再按一次解锁。
- **按住 Ctrl**：临时跨屏，左右 Ctrl 均可。**松开后锁定鼠标当前所在的显示器**，不会跳回原屏。仅在锁定开启时有效。
- 设置中的“录制…”或“编辑…”可修改两组快捷键；录制完成 / 编辑保存后立即检查、应用并保存。仅修饰键的跨屏快捷键需按下后松开完成录制。Esc 或失去焦点取消。录制期间临时释放鼠标。
- 配置：`%LOCALAPPDATA%\MouseLock\settings.json`。启动时不自动锁定。可用 `MouseLock.exe --settings "D:\Tools\MouseLock\settings.json"` 指定其他配置位置。

支持 Ctrl、Alt、Shift，主键支持字母、顶排数字、F1–F11、空格和导航键。锁定快捷键必须有主键；跨屏可仅用修饰键。Win 组合键、F12、Alt+F4、Alt+Space、Ctrl+Alt+Delete、裸字母及 Shift+字母等组合会被拒绝。相同或存在歧义的两组主键组合会被拒绝；默认 Ctrl 与 Ctrl+Alt+L 的修饰键重叠是有意支持的。

Windows `RegisterHotKey` 检查已注册的全局快捷键占用；带主键的跨屏组合也会预先注册。**无法检测所有软件内部、钩子或游戏快捷键冲突**；Ctrl 等仅修饰键的跨屏键不会被全局独占，也不会拦截正常 Ctrl 操作。跨屏组合允许额外键同时按下，任一必需键松开即结束跨屏。更换设置时先预留新组合，再写盘，最后撤销旧组合；冲突或保存失败时旧配置继续有效。

## 构建

Windows x64 安装 **.NET 10 SDK**（非仅运行库），进入此源码目录：

```powershell
.\build.ps1
```

脚本编译、运行纯逻辑测试并发布 `publish\MouseLock.exe`。也可直接发布：

```powershell
dotnet publish .\MouseLock\MouseLock.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o .\publish --configfile .\NuGet.Config
```

仅需分发生成的 EXE；原生运行库在运行时由 .NET 自动解包到临时缓存，因此单文件不代表运行时不落盘。未启用裁剪，保留 WinForms 兼容性。首次构建需下载微软运行库包；运行不需要联网。发布版未做代码签名。

## 测试

```powershell
.\test.ps1          # 纯逻辑 / 设置测试
.\test.ps1 -Native  # 交互式 Windows 桌面测试
```

`-Native` 会短暂发送测试快捷键、移动并限制鼠标，完成后释放并恢复原位置；测试期间请不要操作键鼠，先退出其他 MouseLock 实例。它验证实际 RegisterHotKey 冲突、失败回滚、真实键盘钩子、ClipCursor、双 Ctrl、跨屏、设置录制 / 冲突提示、立即应用和销毁释放。已有其他应用限制鼠标或修饰键已被按住时跳过原生测试。报告默认写入源码目录的 `test-results.txt`。本次结果另见交付包的 `TESTING.md` 与 `test-results.txt`。

## 实现与边界

- 隐藏的顶层窗口处理全局快捷键、显示、会话、睡眠及关机消息；低级键盘钩子按事件状态处理按下 / 松开，在回调中直接释放或恢复 ClipCursor。100ms 状态校验作为漏事件恢复措施，正常松开路径无需等待轮询。
- 使用真实显示器完整物理边界（含任务栏），支持负坐标、上下 / 左右排列及 PerMonitorV2 DPI。布局广播触发下一次检查，另每秒读取最新显示器信息；原显示器移除后选择鼠标最近显示器。跨屏过程中刷新布局不会提前锁定。
- 会话锁定 / 断开、睡眠、录制时暂停限制，恢复后重新检查边界与按键；系统安全桌面、某些高权限窗口或独占游戏可能影响钩子 / ClipCursor。普通用户模式下实际适用情况仍需现场验证。
- 托盘退出、设置页“退出程序”、关机、可处理异常与进程退出路径都会释放鼠标，并卸载钩子 / 注销快捷键。强制终止、系统崩溃或断电无法执行托管清理；程序不承诺在这类情况下运行 finally。请从托盘正常退出。
- 鼠标限制是系统共享资源，其他限制鼠标的软件可能互相覆盖；锁定开启时本工具定期恢复自己的限制。
- 本版不添加开机启动项。需要时可自行将 EXE 快捷方式放入 Windows 启动文件夹。

Win32 与发布选项参考：[ClipCursor](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-clipcursor)、[RegisterHotKey](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey)、[LowLevelKeyboardProc](https://learn.microsoft.com/en-us/windows/win32/winmsg/lowlevelkeyboardproc)、[.NET single-file deployment](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/overview)。
