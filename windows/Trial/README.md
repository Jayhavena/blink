# Blink Windows · 工作台候选版 0.4.0

适用 Windows 11 x64。先从托盘右键退出上一版，再把一个 ZIP 完整解压到**新目录**，运行 BlinkTrial.exe。两个便携版本功能相同，选一个即可。未签名，供本地试用。安装程序需在 Windows 上编译和实测后才能放行。

- Offline 自带 .NET 10 桌面运行时，可离线使用。
- Lite 适用于已装 x64 .NET 10 Desktop Runtime 的机器。运行 `dotnet --list-runtimes` 可查看是否有 Microsoft.WindowsDesktop.App 10.0.x。仅解压过旧版 Offline 不等于系统已安装运行时。缺少运行时可直接选 Offline。

## 先试这三个动作

1. **查一句，原地改。** 从速记点「我的记录」，或托盘右键进入。选中一条本机记录点「编辑」，途中能查看原文。收起或切到别条会暂存修改，回原条点「续改」。Ctrl + S 确认替换，保持原记录的时间和顺序。删除、放弃修改在「•••」里。
2. **在同一扇窗改设置。** 左下角「设置」可录入热键、切换跟随系统／浅色／深色、开关动画。点击「返回记录」回到当前筛选和编辑位置。新用户默认仅用托盘。Ctrl + Alt + B 受保护，录入不会直接启用。选「启用并试按」后分别去 Edge 和 IDEA 试一次，检查原应用命令。托盘可撤销。
3. **和 IDEA 分屏。** 用 Win + Z 选 Windows 支持的布局，或直接拖窄工作台。宽度不超过 640 个逻辑像素时，左上角菜单打开导航，最窄 330。搜 range，留在一条旧记录上。回 IDEA 用热键另记一句含 range 的内容。保存后原句留在原处，点下方新匹配提示再刷新。分屏由 Windows 管理，不自动置顶。

## 速记与找回

- 托盘左键速记。输入中文时 Enter 换行，完成选词后 Ctrl + Enter 保存。Esc、× 或 Alt + F4 收起留稿。下次普通呼出开空白，Alt + R 续最近一份，工作台「草稿」可选其他稿。
- 只在点「粘贴为摘录」或「替换」时读取剪贴板文字。普通 Ctrl + V 粘到正文。正文、摘录有一项就能保存。复制后由用户自行粘贴，内容受 Windows 剪贴板历史及同步设置影响。
- 速记中途查记录，先做草稿检查点，切回时点「回到速记」。关闭工作台不会退出 Blink。完全退出请用托盘菜单。
- Ctrl + F 搜索记录和摘录，空格分词，按日期筛选。复制正文与摘录分开。本机回收站可恢复，彻底删除需确认；账号同步记录目前只读。
- 托盘可模拟一次保存失败。确认文字还在，重试只增一条。若磁盘无法写入，先复制备份。原窗口已关闭或 Windows 拒绝切回时请手动返回。

## 数据与范围

沿用 %LOCALAPPDATA%\BlinkQuickTrial\ 试玩目录，保留上版的记录、修改稿、草稿和热键。desktop.json 只存外观与动画。无批量迁移，不访问 BlinkNative 正式记录。文件为本机明文，建议只用测试内容。备份时先退出程序再复制整个试玩目录，包含 .draft 文件。异常文件会跳过并提示。停止输入约半秒后暂存，组词时或暂存前强制结束可能丢失最后的改动。不同版本不要同时运行。

本版新增安装程序源码和可选账号正文同步：设置 → 跨设备同步。详细启用及范围见随包 SYNC.md。云同步记录在 Windows 暂只读，可「继续为新记录」；旧本机记录、草稿及摘录不会自动上传。安装器可建立开始菜单入口和默认勾选的桌面快捷方式，固定任务栏由用户在 Windows 中右键确认。本版仍未接入自动更新、复盘或悬浮球。图标沿用 Blink 闪电标志，导航图形取自 Lucide，许可见 Lucide-LICENSE.txt。

## 还需 Windows 11 真机验证

Linux 交叉构建不能验证窗口和焦点。Edge 和 IDEA 各做 5 次，覆盖空白、带摘录、断网、关动画、分屏。每次松键到首个拼音出现不超过 2 秒，首字完整，保存仅一条，下一键落回原处。另起两轮，在中文候选可见时分别按 Ctrl + Enter 和 Esc，均不得保存或收起。测试离线重启找回草稿、写入失败重试、切换主题和 125%／150% 缩放。核对任务栏与托盘图标。

可选 Windows 界面自检使用临时目录，不读取真实记录或剪贴板，不注册全局热键。解压后在 PowerShell 运行，退出码 0 表示控件流程通过。

```powershell
(Start-Process .\BlinkTrial.exe -ArgumentList '--check-local' -Wait -PassThru).ExitCode
```

仓库根目录使用 .NET 10 SDK 复现，Lite 版本把 --self-contained true 改为 false，输出到另一目录。

```text
dotnet run --project windows/Checks -c Release
dotnet publish windows/Trial -c Release -r win-x64 --self-contained true -p:DebugType=None -o out/Offline
npm run verify
```
