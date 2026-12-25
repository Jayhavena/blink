# Blink Windows 安装与任务栏入口

面向 Windows 11 x64，基于原生 WPF 工作台（Trial），不是旧版 Windows v2 或 Web 网页。安装与旧便携版使用同一个本机试玩数据目录，**不需要复制、迁移或删除你的记录**。

## 安装和固定

1. 如果 Blink 正在后台运行，先从托盘右键「退出」，保存重要草稿。不要同时启动不同版本。
2. 双击 `Blink-<版本>-Setup-win-x64.exe`。安装程序将应用自包含运行时安装到当前用户的 `%LOCALAPPDATA%\Programs\Blink`，不需要管理员权限，也不需要预装 .NET。
3. 安装始终创建开始菜单入口 Blink；创建桌面快捷方式默认勾选，可在安装时取消。完成页可打开 Blink，安装后提示如何固定任务栏。
4. 打开 Blink 后，**右键任务栏 Blink 图标 → 固定到任务栏**；也可以在开始菜单搜索 Blink 后右键固定。Windows 11 自己控制固定权限；若没有该选项，请检查系统策略。不使用任务栏注册表修改、Shell 固定动词或强制重排。
5. 从固定图标、开始菜单、桌面或托盘打开同一个 Blink。没有固定时，托盘和可自定义热键仍可使用。安装不会自动开启登录启动或后台同步。

应用在打开第一个窗口前使用明确的 Windows AppUserModelID，开始菜单及桌面快捷方式使用相同 ID，支持同一应用组和跨版本固定目标。实际任务栏外观和可固定性仍需 Windows 真机验收。

## 升级、卸载和数据

- 从托盘退出旧版，运行新版安装包，安装目录、快捷方式标识和安装产品 ID 保持不变。
- 构建使用自包含运行时；不能把另一个版本的 DLL 或 Lite 包复制到已安装目录。
- 安装程序检测运行中的新版本互斥标记及旧版唤醒事件，阻止安装或卸载；不会强制结束用户正在写作的程序。安装过程不要再次手动启动旧版。
- Windows 设置「应用 → 已安装的应用 → Blink → 卸载」。卸载只清除由安装程序负责的文件、快捷方式和卸载登记，不删除 `%LOCALAPPDATA%\BlinkQuickTrial` 记录目录，也不修改便携版文件。升级时以前的桌面快捷方式选择会保留。
- 任务栏固定由 Windows 管理，卸载后若仍有无效固定图标，可在任务栏右键取消固定。再次安装会恢复相同目标路径；若曾固定一个已移动的便携版，请先取消旧固定，再从已安装版固定。
- 备份时先退出 Blink，复制整个 `%LOCALAPPDATA%\BlinkQuickTrial`（包括 .draft）。旧版和安装版不要同时运行。明文试玩目录仍建议使用测试内容。
- 便携 Offline/Lite 交付方式仍可用，不由安装器删除。

## 构建

在 Windows 11 x64 安装 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) 和官方 [Inno Setup 6.3 或更高版本](https://jrsoftware.org/inno-setup/downloads)（遵守其许可）。仓库根目录执行：

```powershell
powershell -NoProfile -File .\windows\Installer\build.ps1
# 如果编译器未自动找到：
powershell -NoProfile -File .\windows\Installer\build.ps1 -Iscc 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'
```

脚本使用 Trial.csproj 的实际版本号，运行本地检查，生成新的 self-contained win-x64 payload，再生成 Offline ZIP 和 Setup.exe，最后打印 SHA-256。使用 `-OutputDirectory` 可指定一个尚不存在的输出目录；默认位于系统临时目录。构建不访问真实用户数据、不签名、不部署。可额外传入 `-PublicCloudDefaults` 指向仅有 Project、PublicKey 的公开客户端配置 JSON；安装后设置页预填，用户仍需主动登录启用。禁止填写服务端密钥。构建失败时不要分发半成品。

Linux 只能交叉构建、运行 .NET 本地逻辑检查和检查安装定义/Windows PE 发布文件：

```bash
dotnet run --project windows/Checks -c Release
dotnet publish windows/Trial -c Release -r win-x64 --self-contained true -p:DebugType=None -o /tmp/blink-setup-payload
python3 windows/Installer/check-installer.py --payload /tmp/blink-setup-payload
```

## 放行前 Windows 真机清单

| 场景 | 必须观察到 |
| --- | --- |
| 新用户、普通账户、无 .NET Desktop Runtime | 安装完成，无 UAC 提权要求；开始菜单存在；桌面选项默认勾选，取消时不创建新快捷方式 |
| 启动入口 | 桌面、开始菜单、托盘或固定图标均能打开同一个驻留实例；任务栏图标是 Blink 闪电而不是通用图标 |
| 用户固定与升级 | 同意 Windows 的固定操作，退出进程后固定仍在；运行新版 Setup 后点击同一固定图标打开已安装版 |
| 旧便携版运行 | 安装界面拒绝继续，提示从托盘退出；原草稿不被清理 |
| 新安装版运行 | 升级/卸载无法在写作中强制关闭；从托盘安全退出后重试即可 |
| 草稿与卸载 | 安装前保存和停放两条测试数据；升级后两条都在；卸载后本机数据目录保持；重装能找回 |
| 真机 UI | 中文候选、全局热键、分屏、保存返回焦点按 Trial README 的验收流程执行 |

本文件的测试清单不是 Windows 实测结果。Linux 不运行 Windows Explorer/任务栏、WPF 窗口、Inno Setup 安装器，正式安装包先由 Windows 编译并完成以上验收，再考虑发布或签名。

相关官方规范：
- [Microsoft AppUserModelID](https://learn.microsoft.com/windows/win32/shell/appids)
- [Windows 任务栏固定](https://support.microsoft.com/en-us/windows/experience/personalization/customize-the-taskbar-in-windows)
- [Inno Setup 快捷方式定义](https://jrsoftware.org/inno-setup/documentation/topic_iconssection.htm)
- [Inno Setup 运行实例保护](https://jrsoftware.org/inno-setup/documentation/topic_setup_appmutex.htm)
